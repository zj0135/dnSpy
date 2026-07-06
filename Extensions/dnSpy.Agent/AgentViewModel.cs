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

using dnSpy.Contracts.MVVM;

namespace dnSpy.Agent {
	sealed class AgentViewModel : ViewModelBase {
		public string Header => "Debugging Agent";
		public string Status => IsOpen ? IsVisible ? "Visible" : "Hidden" : "Closed";
		public string EmptyMessage => "No agent session.";

		public bool IsOpen {
			get => isOpen;
			set {
				if (isOpen != value) {
					isOpen = value;
					OnPropertyChanged();
					OnPropertyChanged(nameof(Status));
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
					OnPropertyChanged(nameof(Status));
				}
			}
		}
		bool isVisible;
	}
}

