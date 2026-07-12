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
using System.ComponentModel.Composition;
using System.IO;

namespace dnSpy.Agent {
	[Export(typeof(AgentRedactionService))]
	sealed class AgentRedactionService {
		static readonly string[] SensitiveNames = new[] {
			"api_key",
			"apikey",
			"authorization",
			"bearer",
			"connectionstring",
			"password",
			"secret",
			"token",
		};

		public string RedactPath(string? path) {
			if (string.IsNullOrWhiteSpace(path))
				return string.Empty;
			var nonNullPath = path!;
			try {
				return Path.GetFileName(nonNullPath) ?? nonNullPath;
			}
			catch {
				return nonNullPath;
			}
		}

		public string RedactNameValue(string name, string value) {
			if (IsSensitiveName(name))
				return "[redacted]";
			return value;
		}

		public string Truncate(string? text, int maxLength) {
			if (string.IsNullOrEmpty(text))
				return string.Empty;
			var nonNullText = text!;
			if (maxLength <= 0 || nonNullText.Length <= maxLength)
				return nonNullText;
			return nonNullText.Substring(0, maxLength) + "...";
		}

		static bool IsSensitiveName(string? name) {
			if (string.IsNullOrEmpty(name))
				return false;
			var nonNullName = name!;
			foreach (var sensitiveName in SensitiveNames) {
				if (nonNullName.IndexOf(sensitiveName, StringComparison.OrdinalIgnoreCase) >= 0)
					return true;
			}
			return false;
		}
	}
}
