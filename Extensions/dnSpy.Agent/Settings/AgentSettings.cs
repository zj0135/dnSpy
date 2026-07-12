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
using System.ComponentModel;
using System.ComponentModel.Composition;
using dnSpy.Contracts.MVVM;
using dnSpy.Contracts.Settings;

namespace dnSpy.Agent {
	class AgentSettings : ViewModelBase {
		public bool EnableAgent {
			get => enableAgent;
			set {
				if (enableAgent != value) {
					enableAgent = value;
					OnPropertyChanged();
				}
			}
		}
		bool enableAgent = true;

		public string Endpoint {
			get => endpoint;
			set {
				value = value ?? string.Empty;
				if (endpoint != value) {
					endpoint = value;
					OnPropertyChanged();
				}
			}
		}
		string endpoint = string.Empty;

		public string ApiKey {
			get => apiKey;
			set {
				value = value ?? string.Empty;
				if (apiKey != value) {
					apiKey = value;
					OnPropertyChanged();
				}
			}
		}
		string apiKey = string.Empty;

		public string ModelName {
			get => modelName;
			set {
				value = value ?? string.Empty;
				if (modelName != value) {
					modelName = value;
					OnPropertyChanged();
				}
			}
		}
		string modelName = "gpt-4.1";

		public int RequestTimeoutSeconds {
			get => requestTimeoutSeconds;
			set {
				value = Math.Max(1, value);
				if (requestTimeoutSeconds != value) {
					requestTimeoutSeconds = value;
					OnPropertyChanged();
				}
			}
		}
		int requestTimeoutSeconds = 60;

		public int MaxContextCharacters {
			get => maxContextCharacters;
			set {
				value = Math.Max(1000, value);
				if (maxContextCharacters != value) {
					maxContextCharacters = value;
					OnPropertyChanged();
				}
			}
		}
		int maxContextCharacters = 24000;

		public bool AttachContextByDefault {
			get => attachContextByDefault;
			set {
				if (attachContextByDefault != value) {
					attachContextByDefault = value;
					OnPropertyChanged();
				}
			}
		}
		bool attachContextByDefault = true;

		public bool IncludeCallStack {
			get => includeCallStack;
			set {
				if (includeCallStack != value) {
					includeCallStack = value;
					OnPropertyChanged();
				}
			}
		}
		bool includeCallStack = true;

		public bool IncludeBreakpoints {
			get => includeBreakpoints;
			set {
				if (includeBreakpoints != value) {
					includeBreakpoints = value;
					OnPropertyChanged();
				}
			}
		}
		bool includeBreakpoints = true;

		public bool IncludeModules {
			get => includeModules;
			set {
				if (includeModules != value) {
					includeModules = value;
					OnPropertyChanged();
				}
			}
		}
		bool includeModules = false;

		public bool IncludeVariables {
			get => includeVariables;
			set {
				if (includeVariables != value) {
					includeVariables = value;
					OnPropertyChanged();
				}
			}
		}
		bool includeVariables = false;

		public bool AllowNoSideEffectExpressionEvaluation {
			get => allowNoSideEffectExpressionEvaluation;
			set {
				if (allowNoSideEffectExpressionEvaluation != value) {
					allowNoSideEffectExpressionEvaluation = value;
					OnPropertyChanged();
				}
			}
		}
		bool allowNoSideEffectExpressionEvaluation = true;

		public bool AllowFunctionEvaluation {
			get => allowFunctionEvaluation;
			set {
				if (allowFunctionEvaluation != value) {
					allowFunctionEvaluation = value;
					OnPropertyChanged();
				}
			}
		}
		bool allowFunctionEvaluation = false;

		public bool AllowSuggestedDebugActions {
			get => allowSuggestedDebugActions;
			set {
				if (allowSuggestedDebugActions != value) {
					allowSuggestedDebugActions = value;
					OnPropertyChanged();
				}
			}
		}
		bool allowSuggestedDebugActions = true;

		public bool AllowDebugActionExecution {
			get => allowDebugActionExecution;
			set {
				if (allowDebugActionExecution != value) {
					allowDebugActionExecution = value;
					OnPropertyChanged();
				}
			}
		}
		bool allowDebugActionExecution = true;

		public bool RequireConfirmationForAllActions {
			get => requireConfirmationForAllActions;
			set {
				if (requireConfirmationForAllActions != value) {
					requireConfirmationForAllActions = value;
					OnPropertyChanged();
				}
			}
		}
		bool requireConfirmationForAllActions = true;

		public AgentSettingsSnapshot CreateSnapshot() =>
			new AgentSettingsSnapshot(EnableAgent, Endpoint, ApiKey, ModelName, RequestTimeoutSeconds, MaxContextCharacters, AttachContextByDefault, IncludeCallStack, IncludeBreakpoints, IncludeModules, IncludeVariables, AllowNoSideEffectExpressionEvaluation, AllowFunctionEvaluation, AllowSuggestedDebugActions, AllowDebugActionExecution, RequireConfirmationForAllActions);

		public AgentSettings Clone() => CopyTo(new AgentSettings());

		public AgentSettings CopyTo(AgentSettings other) {
			if (other is null)
				throw new ArgumentNullException(nameof(other));
			other.EnableAgent = EnableAgent;
			other.Endpoint = Endpoint;
			other.ApiKey = ApiKey;
			other.ModelName = ModelName;
			other.RequestTimeoutSeconds = RequestTimeoutSeconds;
			other.MaxContextCharacters = MaxContextCharacters;
			other.AttachContextByDefault = AttachContextByDefault;
			other.IncludeCallStack = IncludeCallStack;
			other.IncludeBreakpoints = IncludeBreakpoints;
			other.IncludeModules = IncludeModules;
			other.IncludeVariables = IncludeVariables;
			other.AllowNoSideEffectExpressionEvaluation = AllowNoSideEffectExpressionEvaluation;
			other.AllowFunctionEvaluation = AllowFunctionEvaluation;
			other.AllowSuggestedDebugActions = AllowSuggestedDebugActions;
			other.AllowDebugActionExecution = AllowDebugActionExecution;
			other.RequireConfirmationForAllActions = RequireConfirmationForAllActions;
			return other;
		}
	}

	sealed class AgentSettingsSnapshot {
		public bool EnableAgent { get; }
		public string Endpoint { get; }
		public string ApiKey { get; }
		public string ModelName { get; }
		public int RequestTimeoutSeconds { get; }
		public int MaxContextCharacters { get; }
		public bool AttachContextByDefault { get; }
		public bool IncludeCallStack { get; }
		public bool IncludeBreakpoints { get; }
		public bool IncludeModules { get; }
		public bool IncludeVariables { get; }
		public bool AllowNoSideEffectExpressionEvaluation { get; }
		public bool AllowFunctionEvaluation { get; }
		public bool AllowSuggestedDebugActions { get; }
		public bool AllowDebugActionExecution { get; }
		public bool RequireConfirmationForAllActions { get; }

		public AgentSettingsSnapshot(bool enableAgent, string endpoint, string apiKey, string modelName, int requestTimeoutSeconds, int maxContextCharacters, bool attachContextByDefault, bool includeCallStack, bool includeBreakpoints, bool includeModules, bool includeVariables, bool allowNoSideEffectExpressionEvaluation, bool allowFunctionEvaluation, bool allowSuggestedDebugActions, bool allowDebugActionExecution, bool requireConfirmationForAllActions) {
			EnableAgent = enableAgent;
			Endpoint = endpoint ?? string.Empty;
			ApiKey = apiKey ?? string.Empty;
			ModelName = modelName ?? string.Empty;
			RequestTimeoutSeconds = requestTimeoutSeconds;
			MaxContextCharacters = maxContextCharacters;
			AttachContextByDefault = attachContextByDefault;
			IncludeCallStack = includeCallStack;
			IncludeBreakpoints = includeBreakpoints;
			IncludeModules = includeModules;
			IncludeVariables = includeVariables;
			AllowNoSideEffectExpressionEvaluation = allowNoSideEffectExpressionEvaluation;
			AllowFunctionEvaluation = allowFunctionEvaluation;
			AllowSuggestedDebugActions = allowSuggestedDebugActions;
			AllowDebugActionExecution = allowDebugActionExecution;
			RequireConfirmationForAllActions = requireConfirmationForAllActions;
		}
	}

	[Export(typeof(AgentSettings))]
	sealed class AgentSettingsImpl : AgentSettings {
		static readonly Guid SETTINGS_GUID = new Guid("5C43777E-B100-4A91-8776-07B3943273E5");

		readonly ISettingsService settingsService;

		[ImportingConstructor]
		AgentSettingsImpl(ISettingsService settingsService) {
			this.settingsService = settingsService;

			var sect = settingsService.GetOrCreateSection(SETTINGS_GUID);
			EnableAgent = sect.Attribute<bool?>(nameof(EnableAgent)) ?? EnableAgent;
			Endpoint = sect.Attribute<string>(nameof(Endpoint)) ?? Endpoint;
			ApiKey = sect.Attribute<string>(nameof(ApiKey)) ?? ApiKey;
			ModelName = sect.Attribute<string>(nameof(ModelName)) ?? ModelName;
			RequestTimeoutSeconds = sect.Attribute<int?>(nameof(RequestTimeoutSeconds)) ?? RequestTimeoutSeconds;
			MaxContextCharacters = sect.Attribute<int?>(nameof(MaxContextCharacters)) ?? MaxContextCharacters;
			AttachContextByDefault = sect.Attribute<bool?>(nameof(AttachContextByDefault)) ?? AttachContextByDefault;
			IncludeCallStack = sect.Attribute<bool?>(nameof(IncludeCallStack)) ?? IncludeCallStack;
			IncludeBreakpoints = sect.Attribute<bool?>(nameof(IncludeBreakpoints)) ?? IncludeBreakpoints;
			IncludeModules = sect.Attribute<bool?>(nameof(IncludeModules)) ?? IncludeModules;
			IncludeVariables = sect.Attribute<bool?>(nameof(IncludeVariables)) ?? IncludeVariables;
			AllowNoSideEffectExpressionEvaluation = sect.Attribute<bool?>(nameof(AllowNoSideEffectExpressionEvaluation)) ?? AllowNoSideEffectExpressionEvaluation;
			AllowFunctionEvaluation = sect.Attribute<bool?>(nameof(AllowFunctionEvaluation)) ?? AllowFunctionEvaluation;
			AllowSuggestedDebugActions = sect.Attribute<bool?>(nameof(AllowSuggestedDebugActions)) ?? AllowSuggestedDebugActions;
			AllowDebugActionExecution = sect.Attribute<bool?>(nameof(AllowDebugActionExecution)) ?? AllowDebugActionExecution;
			RequireConfirmationForAllActions = sect.Attribute<bool?>(nameof(RequireConfirmationForAllActions)) ?? RequireConfirmationForAllActions;
			PropertyChanged += AgentSettingsImpl_PropertyChanged;
		}

		void AgentSettingsImpl_PropertyChanged(object? sender, PropertyChangedEventArgs e) => Save();

		void Save() {
			var sect = settingsService.RecreateSection(SETTINGS_GUID);
			sect.Attribute(nameof(EnableAgent), EnableAgent);
			sect.Attribute(nameof(Endpoint), Endpoint);
			sect.Attribute(nameof(ApiKey), ApiKey);
			sect.Attribute(nameof(ModelName), ModelName);
			sect.Attribute(nameof(RequestTimeoutSeconds), RequestTimeoutSeconds);
			sect.Attribute(nameof(MaxContextCharacters), MaxContextCharacters);
			sect.Attribute(nameof(AttachContextByDefault), AttachContextByDefault);
			sect.Attribute(nameof(IncludeCallStack), IncludeCallStack);
			sect.Attribute(nameof(IncludeBreakpoints), IncludeBreakpoints);
			sect.Attribute(nameof(IncludeModules), IncludeModules);
			sect.Attribute(nameof(IncludeVariables), IncludeVariables);
			sect.Attribute(nameof(AllowNoSideEffectExpressionEvaluation), AllowNoSideEffectExpressionEvaluation);
			sect.Attribute(nameof(AllowFunctionEvaluation), AllowFunctionEvaluation);
			sect.Attribute(nameof(AllowSuggestedDebugActions), AllowSuggestedDebugActions);
			sect.Attribute(nameof(AllowDebugActionExecution), AllowDebugActionExecution);
			sect.Attribute(nameof(RequireConfirmationForAllActions), RequireConfirmationForAllActions);
		}
	}
}
