/*
    Copyright (C) 2014-2020 de4dot@gmail.com

    This file is part of dnSpy

    dnSpy is free software: you can redistribute it and/or modify
    it under the terms of the GNU General Public License as published by
    the Free Software Foundation, either version 3 of the License, or
    (at your option) any later version.

    dnSpy is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with dnSpy.  If not, see <http://www.gnu.org/licenses/>.
*/

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel.Composition;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using dnSpy.Agent.Models;
using dnSpy.Agent.Properties;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace dnSpy.Agent {
	interface IAgentClient {
		Task<AgentResponse> SendAsync(AgentRequest request, IProgress<AgentToken>? progress, CancellationToken cancellationToken);
	}

	sealed class AgentRequest {
		public string UserMessage { get; }
		public DebugContextSnapshot? DebugContext { get; }
		public AgentSettingsSnapshot Settings { get; }

		public AgentRequest(string userMessage, DebugContextSnapshot? debugContext, AgentSettingsSnapshot settings) {
			UserMessage = userMessage ?? string.Empty;
			DebugContext = debugContext;
			Settings = settings ?? throw new ArgumentNullException(nameof(settings));
		}
	}

	sealed class AgentResponse {
		public string Text { get; }
		public ReadOnlyCollection<DebugActionPlan> SuggestedActions { get; }
		public ReadOnlyCollection<string> Warnings { get; }

		public AgentResponse(string text, IList<DebugActionPlan> suggestedActions, IList<string> warnings) {
			Text = text ?? string.Empty;
			SuggestedActions = new ReadOnlyCollection<DebugActionPlan>(suggestedActions ?? throw new ArgumentNullException(nameof(suggestedActions)));
			Warnings = new ReadOnlyCollection<string>(warnings ?? throw new ArgumentNullException(nameof(warnings)));
		}

		public static AgentResponse Warning(string text, string warning) =>
			new AgentResponse(text, new List<DebugActionPlan>(), new List<string> { warning });
	}

	sealed class AgentToken {
		public string Text { get; }

		public AgentToken(string text) => Text = text ?? string.Empty;
	}

	[Export(typeof(IAgentClient))]
	sealed class AgentClient : IAgentClient {
		readonly AgentPromptBuilder promptBuilder;

		[ImportingConstructor]
		AgentClient(AgentPromptBuilder promptBuilder) => this.promptBuilder = promptBuilder;

		public async Task<AgentResponse> SendAsync(AgentRequest request, IProgress<AgentToken>? progress, CancellationToken cancellationToken) {
			var settings = request.Settings;
			if (!settings.EnableAgent)
				return AgentResponse.Warning(dnSpy_Agent_Resources.Client_AgentDisabledText, dnSpy_Agent_Resources.Client_AgentDisabledWarning);
			if (string.IsNullOrWhiteSpace(settings.Endpoint))
				return AgentResponse.Warning(dnSpy_Agent_Resources.Client_MissingEndpointText, dnSpy_Agent_Resources.Client_MissingEndpointWarning);

			var prompt = promptBuilder.BuildPrompt(request);
			var payload = CreatePayload(settings, prompt);
			using (var httpClient = new HttpClient(new HttpClientHandler { UseProxy = true, UseDefaultCredentials = true })) {
				httpClient.Timeout = TimeSpan.FromSeconds(Math.Max(1, settings.RequestTimeoutSeconds));
				using (var httpRequest = new HttpRequestMessage(HttpMethod.Post, settings.Endpoint)) {
					httpRequest.Content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json");
					if (!string.IsNullOrWhiteSpace(settings.ApiKey))
						httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);

					using (var response = await httpClient.SendAsync(httpRequest, cancellationToken).ConfigureAwait(false)) {
						var responseText = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
						cancellationToken.ThrowIfCancellationRequested();
						if (!response.IsSuccessStatusCode)
							throw new InvalidOperationException(string.Format(dnSpy_Agent_Resources.Client_EndpointReturned_Format, (int)response.StatusCode, response.ReasonPhrase, Truncate(responseText, 1000)));
						var text = ExtractResponseText(responseText);
						var agentResponse = ParseAgentResponse(text);
						progress?.Report(new AgentToken(agentResponse.Text));
						return agentResponse;
					}
				}
			}
		}

		static JObject CreatePayload(AgentSettingsSnapshot settings, string prompt) {
			var systemPrompt = new StringBuilder();
			systemPrompt.AppendLine("You are a debugging assistant embedded in dnSpy. Be concise, factual, and avoid unsafe automated actions.");
			systemPrompt.AppendLine("Never execute debugger actions yourself. If the user explicitly asks for a debugger action and action suggestions are allowed, you may return JSON with this shape:");
			systemPrompt.AppendLine("{\"text\":\"short explanation\",\"suggestedActions\":[{\"kind\":\"StepOver\",\"title\":\"Step over\",\"reason\":\"why\",\"impact\":\"what changes\",\"requiresConfirmation\":true,\"parameters\":{}}]}");
			systemPrompt.AppendLine("Allowed action kinds are ContinueAll, BreakAll, StopDebugging, StepInto, StepOver, StepOut, StepIntoCurrentProcess, StepOverCurrentProcess, StepOutCurrentProcess, AddTemporaryBreakpoint, EnableBreakpoint, DisableBreakpoint, EvaluateExpression.");
			systemPrompt.AppendLine("Action suggestions allowed: " + settings.AllowSuggestedDebugActions + ". Action execution always requires the dnSpy UI confirmation flow.");
			var messages = new JArray {
				new JObject {
					["role"] = "system",
					["content"] = systemPrompt.ToString(),
				},
				new JObject {
					["role"] = "user",
					["content"] = prompt,
				},
			};
			return new JObject {
				["model"] = string.IsNullOrWhiteSpace(settings.ModelName) ? "gpt-4.1" : settings.ModelName,
				["stream"] = false,
				["messages"] = messages,
			};
		}

		static AgentResponse ParseAgentResponse(string text) {
			var actions = new List<DebugActionPlan>();
			var displayText = text ?? string.Empty;
			try {
				var root = JObject.Parse(displayText);
				var parsedText = root["text"] ?? root["message"] ?? root["response"] ?? root["content"];
				if (parsedText is not null && parsedText.Type == JTokenType.String)
					displayText = parsedText.Value<string>() ?? string.Empty;
				var suggestedActions = root["suggestedActions"] ?? root["actions"];
				if (suggestedActions is JArray actionArray)
					actions.AddRange(ParseActions(actionArray));
			}
			catch {
			}
			return new AgentResponse(displayText, actions, new List<string>());
		}

		static IEnumerable<DebugActionPlan> ParseActions(JArray actionArray) {
			foreach (var token in actionArray) {
				if (!(token is JObject obj))
					continue;
				var kindText = obj.Value<string>("kind") ?? obj.Value<string>("action") ?? string.Empty;
				if (!TryParseActionKind(kindText, out var kind))
					continue;
				var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				if (obj["parameters"] is JObject parametersObj) {
					foreach (var property in parametersObj.Properties())
						parameters[property.Name] = property.Value.Type == JTokenType.String ? property.Value.Value<string>() ?? string.Empty : property.Value.ToString(Formatting.None);
				}
				yield return new DebugActionPlan(
					kind,
					obj.Value<string>("title") ?? kind.ToString(),
					obj.Value<string>("reason") ?? string.Empty,
					obj.Value<string>("impact") ?? string.Empty,
					obj.Value<bool?>("requiresConfirmation") ?? true,
					parameters);
			}
		}

		static bool TryParseActionKind(string text, out AgentDebugActionKind kind) {
			if (Enum.TryParse(text, ignoreCase: true, out kind))
				return true;
			switch (NormalizeKind(text)) {
			case "continue":
			case "run":
			case "continueall":
			case "runall":
				kind = AgentDebugActionKind.ContinueAll;
				return true;
			case "break":
			case "pause":
			case "breakall":
			case "pauseall":
				kind = AgentDebugActionKind.BreakAll;
				return true;
			case "stop":
			case "stopdebugging":
				kind = AgentDebugActionKind.StopDebugging;
				return true;
			case "stepinto":
				kind = AgentDebugActionKind.StepInto;
				return true;
			case "stepover":
				kind = AgentDebugActionKind.StepOver;
				return true;
			case "stepout":
				kind = AgentDebugActionKind.StepOut;
				return true;
			case "stepintocurrentprocess":
				kind = AgentDebugActionKind.StepIntoCurrentProcess;
				return true;
			case "stepovercurrentprocess":
				kind = AgentDebugActionKind.StepOverCurrentProcess;
				return true;
			case "stepoutcurrentprocess":
				kind = AgentDebugActionKind.StepOutCurrentProcess;
				return true;
			case "temporarybreakpoint":
			case "addtemporarybreakpoint":
				kind = AgentDebugActionKind.AddTemporaryBreakpoint;
				return true;
			case "evaluate":
			case "evaluateexpression":
				kind = AgentDebugActionKind.EvaluateExpression;
				return true;
			default:
				kind = default;
				return false;
			}
		}

		static string NormalizeKind(string text) {
			if (string.IsNullOrWhiteSpace(text))
				return string.Empty;
			var builder = new StringBuilder(text.Length);
			foreach (var ch in text) {
				if (char.IsLetterOrDigit(ch))
					builder.Append(char.ToLowerInvariant(ch));
			}
			return builder.ToString();
		}

		static string ExtractResponseText(string responseText) {
			try {
				var root = JObject.Parse(responseText);
				var messageContent = root.SelectToken("choices[0].message.content");
				if (messageContent is not null && messageContent.Type == JTokenType.String)
					return messageContent.Value<string>() ?? string.Empty;
				var text = root.SelectToken("choices[0].text");
				if (text is not null && text.Type == JTokenType.String)
					return text.Value<string>() ?? string.Empty;
				foreach (var name in new[] { "response", "text", "content", "message" }) {
					var token = root[name];
					if (token is not null && token.Type == JTokenType.String)
						return token.Value<string>() ?? string.Empty;
				}
			}
			catch {
			}
			return Truncate(responseText, 8000);
		}

		static string Truncate(string text, int maxLength) {
			if (text.Length <= maxLength)
				return text;
			return text.Substring(0, maxLength) + "...";
		}
	}
}
