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
using dnSpy.Agent.Properties;
using dnSpy.Contracts.Settings.Dialog;

namespace dnSpy.Agent {
	[Export(typeof(IAppSettingsPageProvider))]
	sealed class AgentSettingsPageProvider : IAppSettingsPageProvider {
		readonly AgentSettings agentSettings;

		[ImportingConstructor]
		AgentSettingsPageProvider(AgentSettings agentSettings) => this.agentSettings = agentSettings;

		public IEnumerable<AppSettingsPage> Create() {
			yield return new AgentSettingsPage(agentSettings);
		}
	}

	sealed class AgentSettingsPage : AppSettingsPage {
		static readonly Guid PAGE_GUID = new Guid("AB53A080-09F9-4EC0-92D4-5543367541CB");
		static readonly Guid DEBUGGER_PAGE_GUID = new Guid("8D2BC2FB-5CA4-4907-84C7-F4F705327AC8");

		public override Guid ParentGuid => DEBUGGER_PAGE_GUID;
		public override Guid Guid => PAGE_GUID;
		public override double Order => AppSettingsConstants.ORDER_DEBUGGER + 0.1;
		public override string Title => dnSpy_Agent_Resources.Window_Agent_Title;
		public override object? UIObject {
			get {
				if (uiObject is null) {
					uiObject = new AgentSettingsControl();
					uiObject.DataContext = newSettings;
				}
				return uiObject;
			}
		}
		AgentSettingsControl? uiObject;

		readonly AgentSettings globalSettings;
		readonly AgentSettings newSettings;

		public AgentSettingsPage(AgentSettings agentSettings) {
			globalSettings = agentSettings;
			newSettings = agentSettings.Clone();
		}

		public override void OnApply() => newSettings.CopyTo(globalSettings);
	}
}
