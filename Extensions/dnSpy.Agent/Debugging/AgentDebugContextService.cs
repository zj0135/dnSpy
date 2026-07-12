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

namespace dnSpy.Agent {
	[Export(typeof(AgentDebugContextService))]
	sealed class AgentDebugContextService {
		const int MaxStackFrames = 20;
		const int MaxBreakpoints = 50;
		const int MaxModules = 50;
		const int MaxVariables = 32;

		public event EventHandler? ContextChanged;

		readonly Lazy<DbgManager> dbgManager;
		readonly Lazy<DbgCallStackService> dbgCallStackService;
		readonly Lazy<DbgCodeBreakpointsService> dbgCodeBreakpointsService;
		readonly Lazy<DbgLanguageService> dbgLanguageService;
		readonly UIDispatcher uiDispatcher;
		readonly AgentRedactionService redactionService;
		bool isStarted;

		[ImportingConstructor]
		AgentDebugContextService(Lazy<DbgManager> dbgManager, Lazy<DbgCallStackService> dbgCallStackService, Lazy<DbgCodeBreakpointsService> dbgCodeBreakpointsService, Lazy<DbgLanguageService> dbgLanguageService, UIDispatcher uiDispatcher, AgentRedactionService redactionService) {
			this.dbgManager = dbgManager;
			this.dbgCallStackService = dbgCallStackService;
			this.dbgCodeBreakpointsService = dbgCodeBreakpointsService;
			this.dbgLanguageService = dbgLanguageService;
			this.uiDispatcher = uiDispatcher;
			this.redactionService = redactionService;
		}

		public void Start() => DbgThread(Start_DbgThread);
		public void Stop() => DbgThread(Stop_DbgThread);

		public async Task<DebugContextSnapshot> CaptureAsync(CancellationToken cancellationToken, bool includeVariables = false) {
			var tcs = new TaskCompletionSource<DebugContextSnapshot>();
			using (cancellationToken.Register(() => tcs.TrySetCanceled())) {
				DbgThread(() => {
					if (cancellationToken.IsCancellationRequested) {
						tcs.TrySetCanceled();
						return;
					}
					try {
						tcs.TrySetResult(Capture_DbgThread(includeVariables));
					}
					catch (Exception ex) {
						tcs.TrySetException(ex);
					}
				});
				return await tcs.Task.ConfigureAwait(false);
			}
		}

		void Start_DbgThread() {
			var manager = dbgManager.Value;
			manager.Dispatcher.VerifyAccess();
			if (isStarted)
				return;
			isStarted = true;
			manager.IsDebuggingChanged += DbgManager_ContextChanged;
			manager.IsRunningChanged += DbgManager_ContextChanged;
			manager.ProcessPaused += DbgManager_ProcessPaused;
			manager.ProcessesChanged += DbgManager_ProcessesChanged;
			manager.CurrentProcessChanged += DbgManager_CurrentProcessChanged;
			manager.CurrentRuntimeChanged += DbgManager_CurrentRuntimeChanged;
			manager.CurrentThreadChanged += DbgManager_CurrentThreadChanged;
			dbgCallStackService.Value.FramesChanged += DbgCallStackService_FramesChanged;
			dbgCodeBreakpointsService.Value.BreakpointsChanged += DbgCodeBreakpointsService_BreakpointsChanged;
			dbgCodeBreakpointsService.Value.BreakpointsModified += DbgCodeBreakpointsService_BreakpointsModified;
			dbgCodeBreakpointsService.Value.BoundBreakpointsMessageChanged += DbgCodeBreakpointsService_BoundBreakpointsMessageChanged;
		}

		void Stop_DbgThread() {
			var manager = dbgManager.Value;
			manager.Dispatcher.VerifyAccess();
			if (!isStarted)
				return;
			isStarted = false;
			manager.IsDebuggingChanged -= DbgManager_ContextChanged;
			manager.IsRunningChanged -= DbgManager_ContextChanged;
			manager.ProcessPaused -= DbgManager_ProcessPaused;
			manager.ProcessesChanged -= DbgManager_ProcessesChanged;
			manager.CurrentProcessChanged -= DbgManager_CurrentProcessChanged;
			manager.CurrentRuntimeChanged -= DbgManager_CurrentRuntimeChanged;
			manager.CurrentThreadChanged -= DbgManager_CurrentThreadChanged;
			dbgCallStackService.Value.FramesChanged -= DbgCallStackService_FramesChanged;
			dbgCodeBreakpointsService.Value.BreakpointsChanged -= DbgCodeBreakpointsService_BreakpointsChanged;
			dbgCodeBreakpointsService.Value.BreakpointsModified -= DbgCodeBreakpointsService_BreakpointsModified;
			dbgCodeBreakpointsService.Value.BoundBreakpointsMessageChanged -= DbgCodeBreakpointsService_BoundBreakpointsMessageChanged;
		}

		DebugContextSnapshot Capture_DbgThread(bool includeVariables) {
			var manager = dbgManager.Value;
			manager.Dispatcher.VerifyAccess();
			var warnings = new List<string>();
			var processes = manager.Processes;
			var currentProcess = manager.CurrentProcess.Current;
			var currentRuntime = manager.CurrentRuntime.Current;
			var currentThread = manager.CurrentThread.Current;
			var runtimeCount = processes.Sum(a => SafeCount(() => a.Runtimes.Length));

			var session = new DebugSessionSnapshot(manager.IsDebugging, manager.IsRunning, processes.Length, runtimeCount);
			var processSnapshot = currentProcess is null ? null : CreateProcessSnapshot(currentProcess);
			var runtimeSnapshot = currentRuntime is null ? null : CreateRuntimeSnapshot(currentRuntime);
			var threadSnapshot = currentThread is null ? null : CreateThreadSnapshot(currentThread);
			var breakReason = CreateBreakReasonSnapshot(currentRuntime, warnings);
			var stackFrames = CreateStackFrameSnapshots(manager, warnings, out var framesTruncated);
			var breakpoints = CreateBreakpointSnapshots(warnings);
			var modules = CreateModuleSnapshots(currentRuntime, warnings);
			var variables = includeVariables ? CreateVariableSnapshots(manager, warnings) : new List<VariableSnapshot>();

			return new DebugContextSnapshot(DateTimeOffset.Now, session, processSnapshot, runtimeSnapshot, threadSnapshot, breakReason, stackFrames, framesTruncated, breakpoints, modules, variables, warnings);
		}

		DebugProcessSnapshot CreateProcessSnapshot(DbgProcess process) =>
			new DebugProcessSnapshot(process.Id, process.Name, redactionService.RedactPath(process.Filename), process.Architecture.ToString(), process.Bitness, process.OperatingSystem.ToString(), process.State.ToString(), process.IsRunning, string.Join(", ", process.Debugging));

		DebugRuntimeSnapshot CreateRuntimeSnapshot(DbgRuntime runtime) =>
			new DebugRuntimeSnapshot(runtime.Name, runtime.Guid, runtime.RuntimeKindGuid, string.Join(", ", runtime.Tags), SafeCount(() => runtime.AppDomains.Length), SafeCount(() => runtime.Modules.Length), SafeCount(() => runtime.Threads.Length));

		static DebugThreadSnapshot CreateThreadSnapshot(DbgThread thread) =>
			new DebugThreadSnapshot(thread.Id, thread.ManagedId, thread.Name, thread.Kind, string.Join(", ", thread.State.Select(a => a.ToString())), thread.SuspendedCount);

		BreakReasonSnapshot? CreateBreakReasonSnapshot(DbgRuntime? runtime, List<string> warnings) {
			if (runtime is null)
				return null;
			try {
				var breakInfo = runtime.BreakInfos.FirstOrDefault();
				if (breakInfo.Kind == DbgBreakInfoKind.Unknown && breakInfo.Data is null)
					return null;
				if (breakInfo.Kind == DbgBreakInfoKind.Connected)
					return new BreakReasonSnapshot("Connected", "Debugger connected to the process.");
				if (breakInfo.Kind != DbgBreakInfoKind.Message || !(breakInfo.Data is DbgMessageEventArgs message))
					return new BreakReasonSnapshot(breakInfo.Kind.ToString(), breakInfo.ToString());
				return CreateMessageBreakReasonSnapshot(message);
			}
			catch (Exception ex) {
				warnings.Add(string.Format(dnSpy_Agent_Resources.Warning_CouldNotReadBreakReason_Format, ex.Message));
				return null;
			}
		}

		BreakReasonSnapshot CreateMessageBreakReasonSnapshot(DbgMessageEventArgs message) {
			switch (message) {
			case DbgMessageExceptionThrownEventArgs ex:
				var exception = ex.Exception;
				return new BreakReasonSnapshot(message.Kind.ToString(), exception.Message ?? exception.Id.ToString(), exception.Id.ToString(), exception.Id.Name, exception.Message, exception.HResult is null ? null : "0x" + exception.HResult.Value.ToString("X8"), exception.IsUnhandled, exception.Process.Id, moduleName: exception.Module?.Name);

			case DbgMessageBoundBreakpointEventArgs bp:
				return new BreakReasonSnapshot(message.Kind.ToString(), "Code breakpoint hit.", breakpointId: bp.BoundBreakpoint.Breakpoint.Id, moduleName: bp.BoundBreakpoint.Module?.Name, address: bp.BoundBreakpoint.HasAddress ? "0x" + bp.BoundBreakpoint.Address.ToString("X") : null);

			case DbgMessageStepCompleteEventArgs step:
				return new BreakReasonSnapshot(message.Kind.ToString(), step.HasError ? step.Error ?? "Step failed." : "Step completed.");

			case DbgMessageUserMessageEventArgs userMessage:
				return new BreakReasonSnapshot(message.Kind.ToString(), userMessage.Message);

			case DbgMessageProgramMessageEventArgs programMessage:
				return new BreakReasonSnapshot(message.Kind.ToString(), programMessage.Message);

			default:
				return new BreakReasonSnapshot(message.Kind.ToString(), message.Kind.ToString());
			}
		}

		List<StackFrameSnapshot> CreateStackFrameSnapshots(DbgManager manager, List<string> warnings, out bool framesTruncated) {
			framesTruncated = false;
			var result = new List<StackFrameSnapshot>();
			if (!manager.IsDebugging || manager.IsRunning == true)
				return result;
			try {
				var framesInfo = dbgCallStackService.Value.Frames;
				framesTruncated = framesInfo.FramesTruncated;
				var count = Math.Min(framesInfo.Frames.Count, MaxStackFrames);
				for (int i = 0; i < count; i++) {
					var frame = framesInfo.Frames[i];
					var module = frame.Module;
					var location = frame.Location;
					result.Add(new StackFrameSnapshot(i, i == framesInfo.ActiveFrameIndex, location is not null, location?.Type ?? string.Empty, module?.Name ?? string.Empty, redactionService.RedactPath(module?.Filename), frame.FunctionToken, frame.FunctionOffset, frame.Flags.ToString()));
				}
			}
			catch (Exception ex) {
				warnings.Add(string.Format(dnSpy_Agent_Resources.Warning_CouldNotReadCallStack_Format, ex.Message));
			}
			return result;
		}

		List<BreakpointSnapshot> CreateBreakpointSnapshots(List<string> warnings) {
			var result = new List<BreakpointSnapshot>();
			try {
				var breakpoints = dbgCodeBreakpointsService.Value.Breakpoints;
				for (int i = 0; i < breakpoints.Length && i < MaxBreakpoints; i++) {
					var bp = breakpoints[i];
					result.Add(new BreakpointSnapshot(bp.Id, bp.IsEnabled, bp.IsHidden, bp.IsTemporary, bp.IsOneShot, bp.Condition is not null, bp.HitCount is not null, bp.Filter is not null, bp.Trace is not null, string.Join(", ", bp.Labels), bp.BoundBreakpoints.Length, bp.BoundBreakpointsMessage.Message, bp.Location.Type));
				}
			}
			catch (Exception ex) {
				warnings.Add(string.Format(dnSpy_Agent_Resources.Warning_CouldNotReadBreakpoints_Format, ex.Message));
			}
			return result;
		}

		List<ModuleSnapshot> CreateModuleSnapshots(DbgRuntime? runtime, List<string> warnings) {
			var result = new List<ModuleSnapshot>();
			if (runtime is null)
				return result;
			try {
				var modules = runtime.Modules;
				for (int i = 0; i < modules.Length && i < MaxModules; i++) {
					var module = modules[i];
					result.Add(new ModuleSnapshot(module.Name, redactionService.RedactPath(module.Filename), module.IsDynamic, module.IsInMemory, module.IsOptimized, module.Order));
				}
			}
			catch (Exception ex) {
				warnings.Add(string.Format(dnSpy_Agent_Resources.Warning_CouldNotReadModules_Format, ex.Message));
			}
			return result;
		}

		List<VariableSnapshot> CreateVariableSnapshots(DbgManager manager, List<string> warnings) {
			var result = new List<VariableSnapshot>();
			if (!manager.IsDebugging || manager.IsRunning == true)
				return result;
			var frame = dbgCallStackService.Value.ActiveFrame;
			if (frame is null)
				return result;
			if (frame.Runtime.Process.State != DbgProcessState.Paused)
				return result;

			DbgEvaluationContext? context = null;
			try {
				var language = dbgLanguageService.Value.GetCurrentLanguage(frame.Runtime.RuntimeKindGuid);
				context = language.CreateContext(frame, cancellationToken: CancellationToken.None);
				var evalInfo = new DbgEvaluationInfo(context, frame, CancellationToken.None);
				var nodeOptions =
					DbgValueNodeEvaluationOptions.NoFuncEval |
					DbgValueNodeEvaluationOptions.HideCompilerGeneratedMembers |
					DbgValueNodeEvaluationOptions.RespectHideMemberAttributes |
					DbgValueNodeEvaluationOptions.HideDeprecatedError;
				var variables = language.LocalsProvider.GetNodes(evalInfo, nodeOptions, DbgLocalsValueNodeEvaluationOptions.None);
				for (int i = 0; i < variables.Length && i < MaxVariables; i++)
					result.Add(CreateVariableSnapshot(evalInfo, variables[i]));
				if (variables.Length > MaxVariables)
					warnings.Add(string.Format(dnSpy_Agent_Resources.Warning_VariableSummaryTruncated_Format, MaxVariables));
			}
			catch (Exception ex) {
				warnings.Add(string.Format(dnSpy_Agent_Resources.Warning_CouldNotReadVariables_Format, ex.Message));
			}
			finally {
				context?.Close();
			}
			return result;
		}

		VariableSnapshot CreateVariableSnapshot(DbgEvaluationInfo evalInfo, DbgLocalsValueNodeInfo info) {
			var node = info.ValueNode;
			var nameWriter = new AgentDbgTextWriter();
			var valueWriter = new AgentDbgTextWriter();
			var typeWriter = new AgentDbgTextWriter();
			var valueOptions = DbgValueFormatterOptions.NoDebuggerDisplay;
			var typeOptions = DbgValueFormatterTypeOptions.IntrinsicTypeKeywords;
			try {
				node.FormatName(evalInfo, nameWriter, DbgValueFormatterOptions.None);
				node.FormatValue(evalInfo, valueWriter, valueOptions, cultureInfo: null);
				node.FormatActualType(evalInfo, typeWriter, typeOptions, valueOptions, cultureInfo: null);
			}
			catch (Exception ex) {
				return new VariableSnapshot(info.Kind.ToString(), string.Empty, string.Empty, string.Empty, false, node.IsReadOnly, node.CausesSideEffects, true, ex.Message);
			}

			var name = redactionService.Truncate(nameWriter.ToString(), 160);
			var value = redactionService.RedactNameValue(name, redactionService.Truncate(valueWriter.ToString(), 240));
			var type = redactionService.Truncate(typeWriter.ToString(), 240);
			return new VariableSnapshot(info.Kind.ToString(), name, type, value, node.HasChildren == true, node.IsReadOnly, node.CausesSideEffects, node.HasError, node.ErrorMessage ?? string.Empty);
		}

		void DbgThread(Action callback) => dbgManager.Value.Dispatcher.BeginInvoke(callback);

		void RaiseContextChanged() {
			if (!isStarted)
				return;
			uiDispatcher.UI(() => ContextChanged?.Invoke(this, EventArgs.Empty));
		}

		void DbgManager_ContextChanged(object? sender, EventArgs e) => RaiseContextChanged();
		void DbgManager_ProcessPaused(object? sender, ProcessPausedEventArgs e) => RaiseContextChanged();
		void DbgManager_ProcessesChanged(object? sender, DbgCollectionChangedEventArgs<DbgProcess> e) => RaiseContextChanged();
		void DbgManager_CurrentProcessChanged(object? sender, DbgCurrentObjectChangedEventArgs<DbgProcess> e) => RaiseContextChanged();
		void DbgManager_CurrentRuntimeChanged(object? sender, DbgCurrentObjectChangedEventArgs<DbgRuntime> e) => RaiseContextChanged();
		void DbgManager_CurrentThreadChanged(object? sender, DbgCurrentObjectChangedEventArgs<DbgThread> e) => RaiseContextChanged();
		void DbgCallStackService_FramesChanged(object? sender, FramesChangedEventArgs e) => RaiseContextChanged();
		void DbgCodeBreakpointsService_BreakpointsChanged(object? sender, DbgCollectionChangedEventArgs<DbgCodeBreakpoint> e) => RaiseContextChanged();
		void DbgCodeBreakpointsService_BreakpointsModified(object? sender, DbgBreakpointsModifiedEventArgs e) => RaiseContextChanged();
		void DbgCodeBreakpointsService_BoundBreakpointsMessageChanged(object? sender, DbgBoundBreakpointsMessageChangedEventArgs e) => RaiseContextChanged();

		static int SafeCount(Func<int> getter) {
			try {
				return getter();
			}
			catch {
				return 0;
			}
		}
	}
}
