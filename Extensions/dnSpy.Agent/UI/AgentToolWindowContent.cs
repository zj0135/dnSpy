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
using System.Windows;
using System.Windows.Input;
using dnSpy.Agent.Properties;
using dnSpy.Contracts.Controls;
using dnSpy.Contracts.ToolWindows;
using dnSpy.Contracts.ToolWindows.App;

namespace dnSpy.Agent {
	[Export(typeof(IToolWindowContentProvider))]
	sealed class AgentToolWindowContentProvider : IToolWindowContentProvider {
		readonly Lazy<IAgentContent> agentContent;

		public AgentToolWindowContent AgentToolWindowContent => agentToolWindowContent ??= new AgentToolWindowContent(agentContent);
		AgentToolWindowContent? agentToolWindowContent;

		[ImportingConstructor]
		AgentToolWindowContentProvider(Lazy<IAgentContent> agentContent) => this.agentContent = agentContent;

		public IEnumerable<ToolWindowContentInfo> ContentInfos {
			get { yield return new ToolWindowContentInfo(AgentToolWindowContent.THE_GUID, AgentToolWindowContent.DEFAULT_LOCATION, AgentToolWindowContent.DEFAULT_CONTENT_ORDER, false); }
		}

		public ToolWindowContent? GetOrCreate(Guid guid) => guid == AgentToolWindowContent.THE_GUID ? AgentToolWindowContent : null;
	}

	sealed class AgentToolWindowContent : ToolWindowContent, IFocusable {
		public static readonly Guid THE_GUID = new Guid("0917C3F2-1C52-40EF-9E14-C0E8759AFEF4");
		public const AppToolWindowLocation DEFAULT_LOCATION = AppToolWindowLocation.Right;
		public static readonly double DEFAULT_CONTENT_ORDER = AppToolWindowConstants.DEFAULT_CONTENT_ORDER_BOTTOM_DEBUGGER_MEMORY + 100;

		public override IInputElement? FocusedElement => agentContent.Value.FocusedElement;
		public override FrameworkElement? ZoomElement => agentContent.Value.ZoomElement;
		public override Guid Guid => THE_GUID;
		public override string Title => dnSpy_Agent_Resources.Window_Agent_Title;
		public override object? UIObject => agentContent.Value.UIObject;
		public bool CanFocus => true;

		readonly Lazy<IAgentContent> agentContent;

		public AgentToolWindowContent(Lazy<IAgentContent> agentContent) => this.agentContent = agentContent;

		public void Focus() => agentContent.Value.Focus();

		public override void OnVisibilityChanged(ToolWindowContentVisibilityEvent visEvent) {
			switch (visEvent) {
			case ToolWindowContentVisibilityEvent.Added:
				agentContent.Value.OnShow();
				break;
			case ToolWindowContentVisibilityEvent.Removed:
				agentContent.Value.OnClose();
				break;
			case ToolWindowContentVisibilityEvent.Visible:
				agentContent.Value.OnVisible();
				break;
			case ToolWindowContentVisibilityEvent.Hidden:
				agentContent.Value.OnHidden();
				break;
			}
		}
	}
}

