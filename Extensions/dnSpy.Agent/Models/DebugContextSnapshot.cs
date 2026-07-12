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
using dnSpy.Agent.Properties;

namespace dnSpy.Agent.Models {
	sealed class DebugContextSnapshot {
		public DateTimeOffset CreatedAt { get; }
		public DebugSessionSnapshot Session { get; }
		public DebugProcessSnapshot? CurrentProcess { get; }
		public DebugRuntimeSnapshot? CurrentRuntime { get; }
		public DebugThreadSnapshot? CurrentThread { get; }
		public BreakReasonSnapshot? BreakReason { get; }
		public ReadOnlyCollection<StackFrameSnapshot> StackFrames { get; }
		public bool FramesTruncated { get; }
		public ReadOnlyCollection<BreakpointSnapshot> Breakpoints { get; }
		public ReadOnlyCollection<ModuleSnapshot> Modules { get; }
		public ReadOnlyCollection<VariableSnapshot> Variables { get; }
		public ReadOnlyCollection<string> Warnings { get; }

		public DebugContextSnapshot(DateTimeOffset createdAt, DebugSessionSnapshot session, DebugProcessSnapshot? currentProcess, DebugRuntimeSnapshot? currentRuntime, DebugThreadSnapshot? currentThread, BreakReasonSnapshot? breakReason, IList<StackFrameSnapshot> stackFrames, bool framesTruncated, IList<BreakpointSnapshot> breakpoints, IList<ModuleSnapshot> modules, IList<VariableSnapshot> variables, IList<string> warnings) {
			CreatedAt = createdAt;
			Session = session ?? throw new ArgumentNullException(nameof(session));
			CurrentProcess = currentProcess;
			CurrentRuntime = currentRuntime;
			CurrentThread = currentThread;
			BreakReason = breakReason;
			StackFrames = new ReadOnlyCollection<StackFrameSnapshot>(stackFrames ?? throw new ArgumentNullException(nameof(stackFrames)));
			FramesTruncated = framesTruncated;
			Breakpoints = new ReadOnlyCollection<BreakpointSnapshot>(breakpoints ?? throw new ArgumentNullException(nameof(breakpoints)));
			Modules = new ReadOnlyCollection<ModuleSnapshot>(modules ?? throw new ArgumentNullException(nameof(modules)));
			Variables = new ReadOnlyCollection<VariableSnapshot>(variables ?? throw new ArgumentNullException(nameof(variables)));
			Warnings = new ReadOnlyCollection<string>(warnings ?? throw new ArgumentNullException(nameof(warnings)));
		}
	}

	sealed class DebugSessionSnapshot {
		public bool IsDebugging { get; }
		public bool? IsRunning { get; }
		public int ProcessCount { get; }
		public int RuntimeCount { get; }
		public string State { get; }

		public DebugSessionSnapshot(bool isDebugging, bool? isRunning, int processCount, int runtimeCount) {
			IsDebugging = isDebugging;
			IsRunning = isRunning;
			ProcessCount = processCount;
			RuntimeCount = runtimeCount;
			State = GetState(isDebugging, isRunning);
		}

		static string GetState(bool isDebugging, bool? isRunning) {
			if (!isDebugging)
				return dnSpy_Agent_Resources.Status_NotDebugging;
			if (isRunning == true)
				return dnSpy_Agent_Resources.Status_Running;
			if (isRunning == false)
				return dnSpy_Agent_Resources.Status_Paused;
			return dnSpy_Agent_Resources.Status_Mixed;
		}
	}

	sealed class DebugProcessSnapshot {
		public int Id { get; }
		public string Name { get; }
		public string Filename { get; }
		public string Architecture { get; }
		public int Bitness { get; }
		public string OperatingSystem { get; }
		public string State { get; }
		public bool IsRunning { get; }
		public string Debugging { get; }

		public DebugProcessSnapshot(int id, string name, string filename, string architecture, int bitness, string operatingSystem, string state, bool isRunning, string debugging) {
			Id = id;
			Name = name ?? string.Empty;
			Filename = filename ?? string.Empty;
			Architecture = architecture ?? string.Empty;
			Bitness = bitness;
			OperatingSystem = operatingSystem ?? string.Empty;
			State = state ?? string.Empty;
			IsRunning = isRunning;
			Debugging = debugging ?? string.Empty;
		}
	}

	sealed class DebugRuntimeSnapshot {
		public string Name { get; }
		public Guid Guid { get; }
		public Guid RuntimeKindGuid { get; }
		public string Tags { get; }
		public int AppDomainCount { get; }
		public int ModuleCount { get; }
		public int ThreadCount { get; }

		public DebugRuntimeSnapshot(string name, Guid guid, Guid runtimeKindGuid, string tags, int appDomainCount, int moduleCount, int threadCount) {
			Name = name ?? string.Empty;
			Guid = guid;
			RuntimeKindGuid = runtimeKindGuid;
			Tags = tags ?? string.Empty;
			AppDomainCount = appDomainCount;
			ModuleCount = moduleCount;
			ThreadCount = threadCount;
		}
	}

	sealed class DebugThreadSnapshot {
		public ulong Id { get; }
		public ulong? ManagedId { get; }
		public string Name { get; }
		public string Kind { get; }
		public string State { get; }
		public int SuspendedCount { get; }

		public DebugThreadSnapshot(ulong id, ulong? managedId, string name, string kind, string state, int suspendedCount) {
			Id = id;
			ManagedId = managedId;
			Name = name ?? string.Empty;
			Kind = kind ?? string.Empty;
			State = state ?? string.Empty;
			SuspendedCount = suspendedCount;
		}
	}

	sealed class BreakReasonSnapshot {
		public string Kind { get; }
		public string Details { get; }
		public string? ExceptionId { get; }
		public string? ExceptionName { get; }
		public string? ExceptionMessage { get; }
		public string? HResult { get; }
		public bool? IsUnhandled { get; }
		public int? ProcessId { get; }
		public int? BreakpointId { get; }
		public string? ModuleName { get; }
		public string? Address { get; }

		public BreakReasonSnapshot(string kind, string details, string? exceptionId = null, string? exceptionName = null, string? exceptionMessage = null, string? hResult = null, bool? isUnhandled = null, int? processId = null, int? breakpointId = null, string? moduleName = null, string? address = null) {
			Kind = kind ?? string.Empty;
			Details = details ?? string.Empty;
			ExceptionId = exceptionId;
			ExceptionName = exceptionName;
			ExceptionMessage = exceptionMessage;
			HResult = hResult;
			IsUnhandled = isUnhandled;
			ProcessId = processId;
			BreakpointId = breakpointId;
			ModuleName = moduleName;
			Address = address;
		}
	}

	sealed class StackFrameSnapshot {
		public int Index { get; }
		public bool IsActive { get; }
		public bool HasLocation { get; }
		public string LocationType { get; }
		public string ModuleName { get; }
		public string ModuleFileName { get; }
		public uint FunctionToken { get; }
		public uint FunctionOffset { get; }
		public string Flags { get; }

		public StackFrameSnapshot(int index, bool isActive, bool hasLocation, string locationType, string moduleName, string moduleFileName, uint functionToken, uint functionOffset, string flags) {
			Index = index;
			IsActive = isActive;
			HasLocation = hasLocation;
			LocationType = locationType ?? string.Empty;
			ModuleName = moduleName ?? string.Empty;
			ModuleFileName = moduleFileName ?? string.Empty;
			FunctionToken = functionToken;
			FunctionOffset = functionOffset;
			Flags = flags ?? string.Empty;
		}
	}

	sealed class BreakpointSnapshot {
		public int Id { get; }
		public bool IsEnabled { get; }
		public bool IsHidden { get; }
		public bool IsTemporary { get; }
		public bool IsOneShot { get; }
		public bool HasCondition { get; }
		public bool HasHitCount { get; }
		public bool HasFilter { get; }
		public bool HasTrace { get; }
		public string Labels { get; }
		public int BoundCount { get; }
		public string BoundMessage { get; }
		public string LocationType { get; }

		public BreakpointSnapshot(int id, bool isEnabled, bool isHidden, bool isTemporary, bool isOneShot, bool hasCondition, bool hasHitCount, bool hasFilter, bool hasTrace, string labels, int boundCount, string boundMessage, string locationType) {
			Id = id;
			IsEnabled = isEnabled;
			IsHidden = isHidden;
			IsTemporary = isTemporary;
			IsOneShot = isOneShot;
			HasCondition = hasCondition;
			HasHitCount = hasHitCount;
			HasFilter = hasFilter;
			HasTrace = hasTrace;
			Labels = labels ?? string.Empty;
			BoundCount = boundCount;
			BoundMessage = boundMessage ?? string.Empty;
			LocationType = locationType ?? string.Empty;
		}
	}

	sealed class ModuleSnapshot {
		public string Name { get; }
		public string Filename { get; }
		public bool IsDynamic { get; }
		public bool IsInMemory { get; }
		public bool? IsOptimized { get; }
		public int Order { get; }

		public ModuleSnapshot(string name, string filename, bool isDynamic, bool isInMemory, bool? isOptimized, int order) {
			Name = name ?? string.Empty;
			Filename = filename ?? string.Empty;
			IsDynamic = isDynamic;
			IsInMemory = isInMemory;
			IsOptimized = isOptimized;
			Order = order;
		}
	}

	sealed class VariableSnapshot {
		public string Kind { get; }
		public string Name { get; }
		public string Type { get; }
		public string Value { get; }
		public bool HasChildren { get; }
		public bool IsReadOnly { get; }
		public bool CausesSideEffects { get; }
		public bool HasError { get; }
		public string Error { get; }

		public VariableSnapshot(string kind, string name, string type, string value, bool hasChildren, bool isReadOnly, bool causesSideEffects, bool hasError, string error) {
			Kind = kind ?? string.Empty;
			Name = name ?? string.Empty;
			Type = type ?? string.Empty;
			Value = value ?? string.Empty;
			HasChildren = hasChildren;
			IsReadOnly = isReadOnly;
			CausesSideEffects = causesSideEffects;
			HasError = hasError;
			Error = error ?? string.Empty;
		}
	}
}
