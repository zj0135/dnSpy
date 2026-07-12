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
using System.ComponentModel.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using dnSpy.Agent.Models;
using dnSpy.Agent.Properties;
using dnSpy.Contracts.Debugger;
using dnSpy.Contracts.Debugger.Breakpoints.Code;
using dnSpy.Contracts.Debugger.CallStack;
using dnSpy.Contracts.Debugger.Evaluation;
using dnSpy.Contracts.Debugger.Steppers;

namespace dnSpy.Agent {
	[Export(typeof(AgentDebugActionsService))]
	sealed class AgentDebugActionsService {
		readonly Lazy<DbgManager> dbgManager;
		readonly Lazy<DbgCallStackService> dbgCallStackService;
		readonly Lazy<DbgCodeBreakpointsService> dbgCodeBreakpointsService;
		readonly Lazy<DbgLanguageService> dbgLanguageService;
		readonly AgentRedactionService redactionService;

		[ImportingConstructor]
		AgentDebugActionsService(Lazy<DbgManager> dbgManager, Lazy<DbgCallStackService> dbgCallStackService, Lazy<DbgCodeBreakpointsService> dbgCodeBreakpointsService, Lazy<DbgLanguageService> dbgLanguageService, AgentRedactionService redactionService) {
			this.dbgManager = dbgManager;
			this.dbgCallStackService = dbgCallStackService;
			this.dbgCodeBreakpointsService = dbgCodeBreakpointsService;
			this.dbgLanguageService = dbgLanguageService;
			this.redactionService = redactionService;
		}

		public Task<AgentActionResult> ExecuteAsync(DebugActionPlan plan, CancellationToken cancellationToken) =>
			InvokeAsync(() => Execute_DbgThread(plan), cancellationToken);

		public Task<AgentActionResult> EvaluateExpressionAsync(string expression, SafeEvalOptions options, CancellationToken cancellationToken) =>
			InvokeAsync(() => EvaluateExpression_DbgThread(expression, options, cancellationToken), cancellationToken);

		async Task<AgentActionResult> InvokeAsync(Func<AgentActionResult> callback, CancellationToken cancellationToken) {
			var tcs = new TaskCompletionSource<AgentActionResult>();
			using (cancellationToken.Register(() => tcs.TrySetCanceled())) {
				dbgManager.Value.Dispatcher.BeginInvoke(() => {
					if (cancellationToken.IsCancellationRequested) {
						tcs.TrySetCanceled();
						return;
					}
					try {
						tcs.TrySetResult(callback());
					}
					catch (Exception ex) {
						tcs.TrySetResult(AgentActionResult.CreateFailure(ex.Message));
					}
				});
				return await tcs.Task.ConfigureAwait(false);
			}
		}

		AgentActionResult Execute_DbgThread(DebugActionPlan plan) {
			if (plan is null)
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_NoActionPlan);
			switch (plan.Kind) {
			case AgentDebugActionKind.ContinueAll:
				return Continue_DbgThread();

			case AgentDebugActionKind.BreakAll:
				return BreakAll_DbgThread();

			case AgentDebugActionKind.StopDebugging:
				return StopDebugging_DbgThread();

			case AgentDebugActionKind.StepInto:
				return Step_DbgThread(DbgStepKind.StepInto);

			case AgentDebugActionKind.StepOver:
				return Step_DbgThread(DbgStepKind.StepOver);

			case AgentDebugActionKind.StepOut:
				return Step_DbgThread(DbgStepKind.StepOut);

			case AgentDebugActionKind.StepIntoCurrentProcess:
				return Step_DbgThread(DbgStepKind.StepIntoProcess);

			case AgentDebugActionKind.StepOverCurrentProcess:
				return Step_DbgThread(DbgStepKind.StepOverProcess);

			case AgentDebugActionKind.StepOutCurrentProcess:
				return Step_DbgThread(DbgStepKind.StepOutProcess);

			case AgentDebugActionKind.AddTemporaryBreakpoint:
				return AddTemporaryBreakpointAtActiveFrame_DbgThread();

			case AgentDebugActionKind.EnableBreakpoint:
				return SetBreakpointEnabled_DbgThread(plan, isEnabled: true);

			case AgentDebugActionKind.DisableBreakpoint:
				return SetBreakpointEnabled_DbgThread(plan, isEnabled: false);

			default:
				return AgentActionResult.CreateFailure(string.Format(dnSpy_Agent_Resources.ActionError_UnsupportedActionKind_Format, plan.Kind));
			}
		}

		AgentActionResult Continue_DbgThread() {
			var manager = dbgManager.Value;
			manager.Dispatcher.VerifyAccess();
			if (!manager.IsDebugging)
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_NoDebugSession);
			if (manager.IsRunning == true)
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_DebuggeeAlreadyRunning);
			manager.RunAll();
			return AgentActionResult.CreateSuccess(dnSpy_Agent_Resources.ActionResult_ContinueRequested);
		}

		AgentActionResult BreakAll_DbgThread() {
			var manager = dbgManager.Value;
			manager.Dispatcher.VerifyAccess();
			if (!manager.IsDebugging)
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_NoDebugSession);
			if (manager.IsRunning == false)
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_DebuggeeAlreadyPaused);
			manager.BreakAll();
			return AgentActionResult.CreateSuccess(dnSpy_Agent_Resources.ActionResult_BreakAllRequested);
		}

		AgentActionResult StopDebugging_DbgThread() {
			var manager = dbgManager.Value;
			manager.Dispatcher.VerifyAccess();
			if (!manager.IsDebugging)
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_NoDebugSession);
			manager.StopDebuggingAll();
			return AgentActionResult.CreateSuccess(dnSpy_Agent_Resources.ActionResult_StopDebuggingRequested);
		}

		AgentActionResult Step_DbgThread(DbgStepKind stepKind) {
			var manager = dbgManager.Value;
			manager.Dispatcher.VerifyAccess();
			if (!manager.IsDebugging)
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_NoDebugSession);
			if (manager.IsRunning == true)
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_BreakBeforeStepping);
			var frame = dbgCallStackService.Value.ActiveFrame;
			if (frame is null)
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_NoActiveStackFrame);
			if (frame.Thread.Process.State != DbgProcessState.Paused)
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_CurrentProcessNotPaused);

			var stepper = frame.Thread.CreateStepper();
			if (!stepper.CanStep) {
				stepper.Close();
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_CannotStepNow);
			}
			stepper.Step(stepKind, autoClose: true);
			return AgentActionResult.CreateSuccess(string.Format(dnSpy_Agent_Resources.ActionResult_StepRequested_Format, stepKind));
		}

		AgentActionResult AddTemporaryBreakpointAtActiveFrame_DbgThread() {
			var manager = dbgManager.Value;
			manager.Dispatcher.VerifyAccess();
			if (!manager.IsDebugging)
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_NoDebugSession);
			if (manager.IsRunning == true)
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_BreakBeforeTemporaryBreakpoint);
			var frame = dbgCallStackService.Value.ActiveFrame;
			if (frame is null)
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_NoActiveStackFrame);
			var location = frame.Location;
			if (location is null)
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_FrameHasNoCodeLocation);

			var clonedLocation = location.Clone();
			var breakpoint = dbgCodeBreakpointsService.Value.Add(new DbgCodeBreakpointInfo(
				clonedLocation,
				new DbgCodeBreakpointSettings { IsEnabled = true },
				DbgCodeBreakpointOptions.Hidden | DbgCodeBreakpointOptions.Temporary | DbgCodeBreakpointOptions.OneShot));
			if (breakpoint is null) {
				clonedLocation.Close();
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_TemporaryBreakpointAlreadyExists);
			}

			manager.RunAll();
			return AgentActionResult.CreateSuccess(dnSpy_Agent_Resources.ActionResult_TemporaryBreakpointAdded);
		}

		AgentActionResult SetBreakpointEnabled_DbgThread(DebugActionPlan plan, bool isEnabled) {
			var manager = dbgManager.Value;
			manager.Dispatcher.VerifyAccess();
			if (!manager.IsDebugging)
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_NoDebugSession);
			if (!TryGetBreakpointId(plan, out var breakpointId))
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_BreakpointIdMissing);

			var breakpoint = dbgCodeBreakpointsService.Value.Breakpoints.FirstOrDefault(a => a.Id == breakpointId);
			if (breakpoint is null)
				return AgentActionResult.CreateFailure(string.Format(dnSpy_Agent_Resources.ActionError_BreakpointNotFound_Format, breakpointId));
			var settings = breakpoint.Settings;
			settings.IsEnabled = isEnabled;
			dbgCodeBreakpointsService.Value.Modify(breakpoint, settings);
			return AgentActionResult.CreateSuccess(string.Format(isEnabled ? dnSpy_Agent_Resources.ActionResult_BreakpointEnabled_Format : dnSpy_Agent_Resources.ActionResult_BreakpointDisabled_Format, breakpointId));
		}

		static bool TryGetBreakpointId(DebugActionPlan plan, out int breakpointId) {
			foreach (var name in new[] { "id", "breakpointId", "breakpoint" }) {
				if (plan.Parameters.TryGetValue(name, out var value) && int.TryParse(value, out breakpointId))
					return true;
			}
			breakpointId = 0;
			return false;
		}

		AgentActionResult EvaluateExpression_DbgThread(string expression, SafeEvalOptions options, CancellationToken cancellationToken) {
			var manager = dbgManager.Value;
			manager.Dispatcher.VerifyAccess();
			if (string.IsNullOrWhiteSpace(expression))
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_ExpressionEmpty);
			if (!manager.IsDebugging)
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_NoDebugSession);
			if (manager.IsRunning == true)
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_BreakBeforeEvaluating);

			var frame = dbgCallStackService.Value.ActiveFrame;
			if (frame is null)
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_NoActiveStackFrame);
			if (frame.Runtime.Process.State != DbgProcessState.Paused)
				return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_CurrentProcessNotPaused);

			var language = dbgLanguageService.Value.GetCurrentLanguage(frame.Runtime.RuntimeKindGuid);
			DbgEvaluationContext? context = null;
			DbgValue? value = null;
			try {
				context = language.CreateContext(frame, cancellationToken: cancellationToken);
				var evalInfo = new DbgEvaluationInfo(context, frame, cancellationToken);
				var evalOptions = DbgEvaluationOptions.Expression;
				if (!options.AllowSideEffects)
					evalOptions |= DbgEvaluationOptions.NoSideEffects;
				if (!options.AllowFuncEval)
					evalOptions |= DbgEvaluationOptions.NoFuncEval;
				var state = language.ExpressionEvaluator.CreateExpressionEvaluatorState();
				var result = language.ExpressionEvaluator.Evaluate(evalInfo, expression, evalOptions, state);
				if (result.Error is not null)
					return AgentActionResult.CreateFailure(string.Format(dnSpy_Agent_Resources.ActionError_EvaluationFailed_Format, result.Error));
				if (result.Value is null)
					return AgentActionResult.CreateFailure(dnSpy_Agent_Resources.ActionError_EvaluationNoValue);

				value = result.Value;
				var valueWriter = new AgentDbgTextWriter();
				var typeWriter = new AgentDbgTextWriter();
				var valueOptions = DbgValueFormatterOptions.NoDebuggerDisplay;
				if (options.AllowFuncEval)
					valueOptions |= DbgValueFormatterOptions.FuncEval | DbgValueFormatterOptions.ToString;
				language.Formatter.FormatValue(evalInfo, valueWriter, value, valueOptions, cultureInfo: null);
				language.Formatter.FormatType(evalInfo, typeWriter, value, DbgValueFormatterTypeOptions.IntrinsicTypeKeywords, cultureInfo: null);
				var formattedValue = redactionService.Truncate(valueWriter.ToString(), options.MaxValueLength);
				var formattedType = redactionService.Truncate(typeWriter.ToString(), 300);
				return AgentActionResult.CreateSuccess(string.IsNullOrWhiteSpace(formattedType) ? formattedValue : formattedType + " = " + formattedValue);
			}
			finally {
				value?.Close();
				context?.Close();
			}
		}
	}

	sealed class SafeEvalOptions {
		public bool AllowSideEffects { get; }
		public bool AllowFuncEval { get; }
		public int MaxValueLength { get; }

		public SafeEvalOptions(bool allowSideEffects, bool allowFuncEval, int maxValueLength) {
			AllowSideEffects = allowSideEffects;
			AllowFuncEval = allowFuncEval;
			MaxValueLength = Math.Max(128, maxValueLength);
		}
	}

	sealed class AgentActionResult {
		public bool Success { get; }
		public string Message { get; }

		AgentActionResult(bool success, string message) {
			Success = success;
			Message = message ?? string.Empty;
		}

		public static AgentActionResult CreateSuccess(string message) => new AgentActionResult(true, message);
		public static AgentActionResult CreateFailure(string message) => new AgentActionResult(false, message);
	}
}
