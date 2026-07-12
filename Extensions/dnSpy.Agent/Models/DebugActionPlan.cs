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

namespace dnSpy.Agent.Models {
	enum AgentDebugActionKind {
		ContinueAll,
		BreakAll,
		StopDebugging,
		Restart,
		DetachAll,
		TerminateAll,
		StepInto,
		StepOver,
		StepOut,
		StepIntoCurrentProcess,
		StepOverCurrentProcess,
		StepOutCurrentProcess,
		AddTemporaryBreakpoint,
		EnableBreakpoint,
		DisableBreakpoint,
		EvaluateExpression,
	}

	sealed class DebugActionPlan {
		public AgentDebugActionKind Kind { get; }
		public string Title { get; }
		public string Reason { get; }
		public string Impact { get; }
		public bool RequiresConfirmation { get; }
		public ReadOnlyDictionary<string, string> Parameters { get; }

		public DebugActionPlan(AgentDebugActionKind kind, string title, string reason, string impact, bool requiresConfirmation, IDictionary<string, string> parameters) {
			Kind = kind;
			Title = title ?? string.Empty;
			Reason = reason ?? string.Empty;
			Impact = impact ?? string.Empty;
			RequiresConfirmation = requiresConfirmation;
			Parameters = new ReadOnlyDictionary<string, string>(parameters ?? throw new ArgumentNullException(nameof(parameters)));
		}
	}
}
