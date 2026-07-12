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
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using dnSpy.Agent.Models;
using dnSpy.Agent.Properties;
using dnSpy.Contracts.MVVM;

namespace dnSpy.Agent {
	sealed class AgentViewModel : ViewModelBase {
		public string Header => dnSpy_Agent_Resources.Window_Agent_Header;
		public string Status => status;
		string status = dnSpy_Agent_Resources.Status_NotDebugging;

		public string CurrentSummary {
			get => currentSummary;
			private set {
				if (currentSummary != value) {
					currentSummary = value;
					OnPropertyChanged();
				}
			}
		}
		string currentSummary = dnSpy_Agent_Resources.Text_NoDebugContextCaptured;

		public string SnapshotPreview {
			get => snapshotPreview;
			private set {
				if (snapshotPreview != value) {
					snapshotPreview = value;
					OnPropertyChanged();
				}
			}
		}
		string snapshotPreview = dnSpy_Agent_Resources.Text_NoSnapshot;

		public string InputText {
			get => inputText;
			set {
				value = value ?? string.Empty;
				if (inputText != value) {
					inputText = value;
					OnPropertyChanged();
					CommandManager.InvalidateRequerySuggested();
				}
			}
		}
		string inputText = string.Empty;

		public bool AttachContext {
			get => attachContext;
			set {
				if (attachContext != value) {
					attachContext = value;
					OnPropertyChanged();
				}
			}
		}
		bool attachContext;

		public bool IsBusy {
			get => isBusy;
			private set {
				if (isBusy != value) {
					isBusy = value;
					OnPropertyChanged();
					OnPropertyChanged(nameof(CanSend));
					OnPropertyChanged(nameof(CanEvaluateExpression));
					CommandManager.InvalidateRequerySuggested();
				}
			}
		}
		bool isBusy;

		public bool CanSend => !IsBusy && (!string.IsNullOrWhiteSpace(InputText) || AttachContext);
		public string ExpressionText {
			get => expressionText;
			set {
				value = value ?? string.Empty;
				if (expressionText != value) {
					expressionText = value;
					OnPropertyChanged();
					OnPropertyChanged(nameof(CanEvaluateExpression));
					CommandManager.InvalidateRequerySuggested();
				}
			}
		}
		string expressionText = string.Empty;

		public bool CanEvaluateExpression => !IsBusy && !string.IsNullOrWhiteSpace(ExpressionText);
		public object Messages => messages;
		readonly ObservableCollection<AgentMessage> messages;
		public object PendingActions => pendingActions;
		readonly ObservableCollection<DebugActionPlan> pendingActions;

		public bool IsDebugInfoVisible {
			get => isDebugInfoVisible;
			set {
				if (isDebugInfoVisible != value) {
					isDebugInfoVisible = value;
					OnPropertyChanged();
					CommandManager.InvalidateRequerySuggested();
				}
			}
		}
		bool isDebugInfoVisible;

		public ICommand SendCommand { get; }
		public ICommand CancelCommand { get; }
		public ICommand RefreshContextCommand { get; }
		public ICommand ClearCommand { get; }
		public ICommand EvaluateExpressionCommand { get; }
		public ICommand ConfirmActionCommand { get; }
		public ICommand DismissActionCommand { get; }
		public ICommand HideDebugInfoCommand { get; }

		public bool IsOpen {
			get => isOpen;
			set {
				if (isOpen != value) {
					isOpen = value;
					OnPropertyChanged();
				}
			}
		}
		bool isOpen;

		public bool IsVisible {
			get => isVisible;
			set {
				if (isVisible != value) {
					isVisible = value;
					OnPropertyChanged();
				}
			}
		}
		bool isVisible;

		readonly AgentDebugContextService debugContextService;
		readonly AgentDebugActionsService debugActionsService;
		readonly AgentPromptBuilder promptBuilder;
		readonly IAgentClient agentClient;
		readonly AgentSettings agentSettings;
		CancellationTokenSource? requestCancellationTokenSource;
		DebugContextSnapshot? currentSnapshot;

		public AgentViewModel(AgentDebugContextService debugContextService, AgentDebugActionsService debugActionsService, AgentPromptBuilder promptBuilder, IAgentClient agentClient, AgentSettings agentSettings) {
			this.debugContextService = debugContextService ?? throw new ArgumentNullException(nameof(debugContextService));
			this.debugActionsService = debugActionsService ?? throw new ArgumentNullException(nameof(debugActionsService));
			this.promptBuilder = promptBuilder ?? throw new ArgumentNullException(nameof(promptBuilder));
			this.agentClient = agentClient ?? throw new ArgumentNullException(nameof(agentClient));
			this.agentSettings = agentSettings ?? throw new ArgumentNullException(nameof(agentSettings));
			attachContext = agentSettings.AttachContextByDefault;
			messages = new ObservableCollection<AgentMessage>();
			pendingActions = new ObservableCollection<DebugActionPlan>();
			SendCommand = new RelayCommand(a => Send(), a => CanSend);
			CancelCommand = new RelayCommand(a => Cancel(), a => IsBusy);
			RefreshContextCommand = new RelayCommand(a => RefreshContext(), a => !IsBusy);
			ClearCommand = new RelayCommand(a => messages.Clear(), a => messages.Count != 0);
			EvaluateExpressionCommand = new RelayCommand(a => EvaluateExpression(), a => CanEvaluateExpression);
			ConfirmActionCommand = new RelayCommand(a => ConfirmAction(a as DebugActionPlan), a => !IsBusy && a is DebugActionPlan action && pendingActions.Contains(action));
			DismissActionCommand = new RelayCommand(a => DismissAction(a as DebugActionPlan), a => !IsBusy && a is DebugActionPlan action && pendingActions.Contains(action));
			HideDebugInfoCommand = new RelayCommand(a => IsDebugInfoVisible = false, a => IsDebugInfoVisible);
		}

		public void OnShow() {
			IsOpen = true;
			debugContextService.ContextChanged += DebugContextService_ContextChanged;
			debugContextService.Start();
			if (messages.Count == 0)
				messages.Add(new AgentMessage("System", dnSpy_Agent_Resources.Message_AgentWindowOpened));
			RefreshContext();
		}

		public void OnClose() {
			Cancel();
			debugContextService.ContextChanged -= DebugContextService_ContextChanged;
			debugContextService.Stop();
			IsOpen = false;
		}

		public void OnVisible() {
			IsVisible = true;
			RefreshContext();
		}

		public void OnHidden() => IsVisible = false;

		void DebugContextService_ContextChanged(object? sender, EventArgs e) {
			ClearPendingActions(dnSpy_Agent_Resources.Message_PendingActionsClearedContextChanged);
			if (IsOpen && IsVisible)
				RefreshContext();
		}

		async void RefreshContext() {
			try {
				var settings = agentSettings.CreateSnapshot();
				var snapshot = await debugContextService.CaptureAsync(CancellationToken.None, settings.IncludeVariables);
				currentSnapshot = snapshot;
				status = snapshot.Session.State;
				OnPropertyChanged(nameof(Status));
				CurrentSummary = CreateSummary(snapshot);
				SnapshotPreview = promptBuilder.BuildSnapshotPreview(snapshot, settings);
			}
			catch (Exception ex) {
				status = dnSpy_Agent_Resources.Status_ContextUnavailable;
				OnPropertyChanged(nameof(Status));
				CurrentSummary = ex.Message;
				SnapshotPreview = dnSpy_Agent_Resources.Text_CouldNotCaptureDebugContext;
			}
		}

		async void Send() {
			if (!CanSend)
				return;

			var userText = string.IsNullOrWhiteSpace(InputText) ? dnSpy_Agent_Resources.Prompt_AnalyzeCurrentDebugContext : InputText.Trim();
			InputText = string.Empty;
			messages.Add(new AgentMessage("User", userText));
			requestCancellationTokenSource = new CancellationTokenSource();
			IsBusy = true;
			try {
				var settings = agentSettings.CreateSnapshot();
				DebugContextSnapshot? snapshot = null;
				if (AttachContext) {
					snapshot = await debugContextService.CaptureAsync(requestCancellationTokenSource.Token, settings.IncludeVariables);
					currentSnapshot = snapshot;
					CurrentSummary = CreateSummary(snapshot);
					SnapshotPreview = promptBuilder.BuildSnapshotPreview(snapshot, settings);
				}
				var response = await agentClient.SendAsync(new AgentRequest(userText, snapshot, settings), null, requestCancellationTokenSource.Token);
				foreach (var warning in response.Warnings)
					messages.Add(new AgentMessage("Warning", warning));
				messages.Add(new AgentMessage("Agent", response.Text));
				AddSuggestedActions(response.SuggestedActions, settings);
			}
			catch (OperationCanceledException) {
				messages.Add(new AgentMessage("System", dnSpy_Agent_Resources.Message_AgentRequestCanceled));
			}
			catch (Exception ex) {
				messages.Add(new AgentMessage("Error", ex.Message));
			}
			finally {
				requestCancellationTokenSource?.Dispose();
				requestCancellationTokenSource = null;
				IsBusy = false;
			}
		}

		void Cancel() => requestCancellationTokenSource?.Cancel();

		void AddSuggestedActions(IEnumerable<DebugActionPlan> suggestedActions, AgentSettingsSnapshot settings) {
			var sawAction = false;
			var addedCount = 0;
			foreach (var action in suggestedActions) {
				sawAction = true;
				if (!settings.AllowSuggestedDebugActions)
					continue;
				if (!IsSupportedAction(action)) {
					messages.Add(new AgentMessage("Warning", string.Format(dnSpy_Agent_Resources.Message_SuggestedActionIgnoredUnsupported_Format, action.Kind)));
					continue;
				}
				pendingActions.Add(settings.RequireConfirmationForAllActions && !action.RequiresConfirmation ? RequireConfirmation(action) : action);
				addedCount++;
			}
			if (sawAction && !settings.AllowSuggestedDebugActions)
				messages.Add(new AgentMessage("Warning", dnSpy_Agent_Resources.Message_SuggestedActionsDisabled));
			if (addedCount != 0)
				messages.Add(new AgentMessage("Action", string.Format(dnSpy_Agent_Resources.Message_ActionConfirmationRequired_Format, addedCount)));
			CommandManager.InvalidateRequerySuggested();
		}

		static DebugActionPlan RequireConfirmation(DebugActionPlan action) =>
			new DebugActionPlan(action.Kind, action.Title, action.Reason, action.Impact, requiresConfirmation: true, parameters: action.Parameters);

		static bool IsSupportedAction(DebugActionPlan action) {
			switch (action.Kind) {
			case AgentDebugActionKind.ContinueAll:
			case AgentDebugActionKind.BreakAll:
			case AgentDebugActionKind.StopDebugging:
			case AgentDebugActionKind.StepInto:
			case AgentDebugActionKind.StepOver:
			case AgentDebugActionKind.StepOut:
			case AgentDebugActionKind.StepIntoCurrentProcess:
			case AgentDebugActionKind.StepOverCurrentProcess:
			case AgentDebugActionKind.StepOutCurrentProcess:
			case AgentDebugActionKind.AddTemporaryBreakpoint:
				return true;

			case AgentDebugActionKind.EnableBreakpoint:
			case AgentDebugActionKind.DisableBreakpoint:
				return action.Parameters.ContainsKey("id") || action.Parameters.ContainsKey("breakpointId") || action.Parameters.ContainsKey("breakpoint");

			case AgentDebugActionKind.EvaluateExpression:
				return action.Parameters.ContainsKey("expression");

			default:
				return false;
			}
		}

		async void ConfirmAction(DebugActionPlan? action) {
			if (action is null || !pendingActions.Contains(action) || IsBusy)
				return;
			var settings = agentSettings.CreateSnapshot();
			if (!settings.AllowDebugActionExecution) {
				messages.Add(new AgentMessage("Error", dnSpy_Agent_Resources.Error_DebugActionExecutionDisabled));
				return;
			}

			requestCancellationTokenSource = new CancellationTokenSource();
			IsBusy = true;
			try {
				messages.Add(new AgentMessage("Action", string.Format(dnSpy_Agent_Resources.Message_ExecutingAction_Format, action.Title)));
				var result = action.Kind == AgentDebugActionKind.EvaluateExpression ?
					await ExecuteSuggestedExpression(action, settings, requestCancellationTokenSource.Token) :
					await debugActionsService.ExecuteAsync(action, requestCancellationTokenSource.Token);
				messages.Add(new AgentMessage(result.Success ? "Result" : "Error", result.Message));
				pendingActions.Remove(action);
				RefreshContext();
			}
			catch (OperationCanceledException) {
				messages.Add(new AgentMessage("System", dnSpy_Agent_Resources.Message_DebugActionCanceled));
			}
			finally {
				requestCancellationTokenSource?.Dispose();
				requestCancellationTokenSource = null;
				IsBusy = false;
				CommandManager.InvalidateRequerySuggested();
			}
		}

		Task<AgentActionResult> ExecuteSuggestedExpression(DebugActionPlan action, AgentSettingsSnapshot settings, CancellationToken cancellationToken) {
			if (!settings.AllowNoSideEffectExpressionEvaluation)
				return Task.FromResult(AgentActionResult.CreateFailure(dnSpy_Agent_Resources.Error_NoSideEffectExpressionEvaluationDisabled));
			if (!action.Parameters.TryGetValue("expression", out var expression) || string.IsNullOrWhiteSpace(expression))
				return Task.FromResult(AgentActionResult.CreateFailure(dnSpy_Agent_Resources.Error_SuggestedExpressionMissing));
			var options = new SafeEvalOptions(allowSideEffects: false, allowFuncEval: settings.AllowFunctionEvaluation, maxValueLength: settings.MaxContextCharacters / 8);
			return debugActionsService.EvaluateExpressionAsync(expression, options, cancellationToken);
		}

		void DismissAction(DebugActionPlan? action) {
			if (action is null)
				return;
			pendingActions.Remove(action);
			CommandManager.InvalidateRequerySuggested();
		}

		void ClearPendingActions(string message) {
			if (pendingActions.Count == 0)
				return;
			pendingActions.Clear();
			messages.Add(new AgentMessage("System", message));
			CommandManager.InvalidateRequerySuggested();
		}

		async void EvaluateExpression() {
			if (!CanEvaluateExpression)
				return;
			var settings = agentSettings.CreateSnapshot();
			if (!settings.AllowNoSideEffectExpressionEvaluation) {
				messages.Add(new AgentMessage("Error", dnSpy_Agent_Resources.Error_NoSideEffectExpressionEvaluationDisabled));
				return;
			}

			var expression = ExpressionText.Trim();
			requestCancellationTokenSource = new CancellationTokenSource();
			IsBusy = true;
			try {
				messages.Add(new AgentMessage("Expression", expression));
				var options = new SafeEvalOptions(allowSideEffects: false, allowFuncEval: settings.AllowFunctionEvaluation, maxValueLength: settings.MaxContextCharacters / 8);
				var result = await debugActionsService.EvaluateExpressionAsync(expression, options, requestCancellationTokenSource.Token);
				messages.Add(new AgentMessage(result.Success ? "Result" : "Error", result.Message));
				if (result.Success)
					ExpressionText = string.Empty;
			}
			catch (OperationCanceledException) {
				messages.Add(new AgentMessage("System", dnSpy_Agent_Resources.Message_ExpressionEvaluationCanceled));
			}
			finally {
				requestCancellationTokenSource?.Dispose();
				requestCancellationTokenSource = null;
				IsBusy = false;
			}
		}

		static string CreateSummary(DebugContextSnapshot snapshot) {
			if (snapshot.CurrentProcess is null)
				return snapshot.Session.State + ". No current process.";
			var thread = snapshot.CurrentThread is null ? "no current thread" : "thread " + snapshot.CurrentThread.Id;
			var reason = snapshot.BreakReason is null ? string.Empty : "; " + snapshot.BreakReason.Kind;
			return snapshot.Session.State + ": " + snapshot.CurrentProcess.Name + " (" + snapshot.CurrentProcess.Id + "), " + thread + reason;
		}
	}
}

