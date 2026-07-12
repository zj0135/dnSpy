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

using System.ComponentModel.Composition;
using System.Windows;
using System.Windows.Input;
using dnSpy.Contracts.Controls;

namespace dnSpy.Agent {
	interface IAgentContent : IUIObjectProvider {
		void OnShow();
		void OnClose();
		void OnVisible();
		void OnHidden();
		void Focus();
	}

	[Export(typeof(IAgentContent))]
	sealed class AgentContent : IAgentContent {
		public object? UIObject => agentControl;
		public IInputElement? FocusedElement => agentControl.FocusableElement;
		public FrameworkElement? ZoomElement => agentControl;

		readonly AgentControl agentControl;
		readonly AgentViewModel agentViewModel;

		[ImportingConstructor]
		AgentContent(AgentDebugContextService debugContextService, AgentDebugActionsService debugActionsService, AgentPromptBuilder promptBuilder, IAgentClient agentClient, AgentSettings agentSettings) {
			agentControl = new AgentControl();
			agentViewModel = new AgentViewModel(debugContextService, debugActionsService, promptBuilder, agentClient, agentSettings);
			agentControl.DataContext = agentViewModel;
		}

		public void Focus() => agentControl.FocusableElement.Focus();
		public void OnClose() => agentViewModel.OnClose();
		public void OnShow() => agentViewModel.OnShow();
		public void OnHidden() => agentViewModel.OnHidden();
		public void OnVisible() => agentViewModel.OnVisible();
	}
}

