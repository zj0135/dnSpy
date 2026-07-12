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

namespace dnSpy.Agent.Models {
	sealed class AgentMessage {
		public string Kind { get; }
		public string Text { get; }
		public DateTimeOffset CreatedAt { get; }

		public AgentMessage(string kind, string text)
			: this(kind, text, DateTimeOffset.Now) {
		}

		public AgentMessage(string kind, string text, DateTimeOffset createdAt) {
			Kind = kind ?? string.Empty;
			Text = text ?? string.Empty;
			CreatedAt = createdAt;
		}
	}
}
