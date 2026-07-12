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
using System.ComponentModel.Composition;
using System.Text;
using dnSpy.Agent.Models;

namespace dnSpy.Agent {
	[Export(typeof(AgentPromptBuilder))]
	sealed class AgentPromptBuilder {
		readonly AgentRedactionService redactionService;

		[ImportingConstructor]
		AgentPromptBuilder(AgentRedactionService redactionService) => this.redactionService = redactionService;

		public string BuildPrompt(AgentRequest request) {
			var settings = request.Settings;
			var builder = new StringBuilder();
			builder.AppendLine("You are helping analyze a dnSpy .NET debugging session.");
			builder.AppendLine("Do not suggest changing debugger state unless the user explicitly asks for an action.");
			builder.AppendLine("Separate observations from inferences. Keep recommendations concrete.");
			builder.AppendLine();
			builder.AppendLine("User request:");
			builder.AppendLine(request.UserMessage);
			if (request.DebugContext is not null) {
				builder.AppendLine();
				builder.AppendLine("Debug context:");
				AppendSnapshot(builder, request.DebugContext, settings);
			}
			return redactionService.Truncate(builder.ToString(), settings.MaxContextCharacters);
		}

		public string BuildSnapshotPreview(DebugContextSnapshot snapshot, AgentSettingsSnapshot settings) {
			var builder = new StringBuilder();
			AppendSnapshot(builder, snapshot, settings);
			return redactionService.Truncate(builder.ToString(), Math.Min(settings.MaxContextCharacters, 12000));
		}

		void AppendSnapshot(StringBuilder builder, DebugContextSnapshot snapshot, AgentSettingsSnapshot settings) {
			builder.AppendLine("Created: " + snapshot.CreatedAt.ToLocalTime().ToString("u"));
			builder.AppendLine("Session: " + snapshot.Session.State + ", processes=" + snapshot.Session.ProcessCount + ", runtimes=" + snapshot.Session.RuntimeCount);

			if (snapshot.CurrentProcess is not null) {
				var process = snapshot.CurrentProcess;
				builder.AppendLine("Current process: " + process.Name + " (" + process.Id + "), state=" + process.State + ", bitness=" + process.Bitness + ", file=" + process.Filename);
			}
			else
				builder.AppendLine("Current process: <none>");

			if (snapshot.CurrentRuntime is not null) {
				var runtime = snapshot.CurrentRuntime;
				builder.AppendLine("Current runtime: " + runtime.Name + ", modules=" + runtime.ModuleCount + ", threads=" + runtime.ThreadCount + ", appDomains=" + runtime.AppDomainCount);
			}

			if (snapshot.CurrentThread is not null) {
				var thread = snapshot.CurrentThread;
				builder.AppendLine("Current thread: id=" + thread.Id + ", managedId=" + (thread.ManagedId?.ToString() ?? "<none>") + ", kind=" + thread.Kind + ", name=" + thread.Name + ", state=" + thread.State);
			}

			if (snapshot.BreakReason is not null) {
				var reason = snapshot.BreakReason;
				builder.AppendLine("Break reason: " + reason.Kind + " - " + reason.Details);
				if (!string.IsNullOrEmpty(reason.ExceptionId))
					builder.AppendLine("Exception: " + reason.ExceptionId + ", unhandled=" + reason.IsUnhandled + ", hresult=" + reason.HResult + ", message=" + reason.ExceptionMessage);
				if (reason.BreakpointId is not null)
					builder.AppendLine("Breakpoint hit: id=" + reason.BreakpointId + ", module=" + reason.ModuleName + ", address=" + reason.Address);
			}

			if (settings.IncludeCallStack) {
				builder.AppendLine("Call stack (" + snapshot.StackFrames.Count + (snapshot.FramesTruncated ? ", truncated" : string.Empty) + "):");
				foreach (var frame in snapshot.StackFrames) {
					builder.Append("  #");
					builder.Append(frame.Index);
					builder.Append(frame.IsActive ? " * " : "   ");
					builder.Append(frame.ModuleName);
					builder.Append(" token=0x");
					builder.Append(frame.FunctionToken.ToString("X8"));
					builder.Append(" offset=0x");
					builder.Append(frame.FunctionOffset.ToString("X"));
					builder.Append(" loc=");
					builder.AppendLine(frame.LocationType);
				}
			}

			if (settings.IncludeBreakpoints) {
				builder.AppendLine("Breakpoints (" + snapshot.Breakpoints.Count + "):");
				foreach (var bp in snapshot.Breakpoints) {
					builder.Append("  #");
					builder.Append(bp.Id);
					builder.Append(bp.IsEnabled ? " enabled" : " disabled");
					if (bp.IsHidden)
						builder.Append(" hidden");
					if (bp.IsTemporary)
						builder.Append(" temporary");
					if (bp.IsOneShot)
						builder.Append(" one-shot");
					builder.Append(" bound=");
					builder.Append(bp.BoundCount);
					if (!string.IsNullOrEmpty(bp.BoundMessage)) {
						builder.Append(" message=");
						builder.Append(redactionService.Truncate(bp.BoundMessage, 240));
					}
					builder.AppendLine();
				}
			}

			if (settings.IncludeModules) {
				builder.AppendLine("Modules (" + snapshot.Modules.Count + "):");
				foreach (var module in snapshot.Modules)
					builder.AppendLine("  " + module.Order + ": " + module.Name + " file=" + module.Filename + " dynamic=" + module.IsDynamic + " inMemory=" + module.IsInMemory + " optimized=" + module.IsOptimized);
			}

			if (settings.IncludeVariables) {
				builder.AppendLine("Variables (" + snapshot.Variables.Count + "):");
				foreach (var variable in snapshot.Variables) {
					builder.Append("  ");
					builder.Append(variable.Kind);
					builder.Append(" ");
					builder.Append(variable.Name);
					if (!string.IsNullOrEmpty(variable.Type)) {
						builder.Append(": ");
						builder.Append(variable.Type);
					}
					if (variable.HasError) {
						builder.Append(" error=");
						builder.Append(redactionService.Truncate(variable.Error, 240));
					}
					else {
						builder.Append(" = ");
						builder.Append(redactionService.Truncate(variable.Value, 240));
					}
					if (variable.HasChildren)
						builder.Append(" children=true");
					if (variable.CausesSideEffects)
						builder.Append(" sideEffects=true");
					builder.AppendLine();
				}
			}

			foreach (var warning in snapshot.Warnings)
				builder.AppendLine("Warning: " + warning);
		}
	}
}
