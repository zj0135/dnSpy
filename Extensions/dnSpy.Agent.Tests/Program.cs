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
using System.Collections;
using System.Globalization;
using System.Linq;
using System.Reflection;
using dnSpy.Agent.Properties;

namespace dnSpy.Agent.Tests {
	static class Program {
		static int Main() {
			try {
				TestResources();
				TestRedaction();
				TestAgentResponseParsing();
				Console.WriteLine("dnSpy.Agent.Tests passed.");
				return 0;
			}
			catch (Exception ex) {
				Console.Error.WriteLine(ex);
				return 1;
			}
		}

		static void TestResources() {
			var oldCulture = dnSpy_Agent_Resources.Culture;
			try {
				dnSpy_Agent_Resources.Culture = CultureInfo.GetCultureInfo("en");
				AssertEqual("Send", dnSpy_Agent_Resources.Button_Send, "neutral resource lookup");
				AssertEqual("Agent", dnSpy_Agent_Resources.Window_Agent_Title, "neutral title resource lookup");

				dnSpy_Agent_Resources.Culture = CultureInfo.GetCultureInfo("zh-CN");
				AssertEqual("发送", dnSpy_Agent_Resources.Button_Send, "zh-CN resource lookup");
				AssertEqual("运行中", dnSpy_Agent_Resources.Status_Running, "zh-CN status resource lookup");
			}
			finally {
				dnSpy_Agent_Resources.Culture = oldCulture;
			}
		}

		static void TestRedaction() {
			var service = CreateInternal("dnSpy.Agent.AgentRedactionService");
			AssertEqual("app.dll", InvokeString(service, "RedactPath", @"C:\Users\me\secret\app.dll"), "path redaction");
			AssertEqual("[redacted]", InvokeString(service, "RedactNameValue", "password", "hunter2"), "sensitive value redaction");
			AssertEqual("abc...", InvokeString(service, "Truncate", "abcdef", 3), "truncation");
		}

		static void TestAgentResponseParsing() {
			var agentClientType = AgentAssembly.GetType("dnSpy.Agent.AgentClient") ?? throw new InvalidOperationException("AgentClient type not found.");
			var parseMethod = agentClientType.GetMethod("ParseAgentResponse", BindingFlags.Static | BindingFlags.NonPublic) ?? throw new InvalidOperationException("ParseAgentResponse method not found.");
			var response = parseMethod.Invoke(null, new object[] {
				"{\"text\":\"Step over the current statement.\",\"suggestedActions\":[{\"kind\":\"step-over\",\"title\":\"Step over\",\"reason\":\"Move to the next statement\",\"impact\":\"The current thread will run briefly\",\"requiresConfirmation\":false,\"parameters\":{}},{\"kind\":\"DisableBreakpoint\",\"title\":\"Disable breakpoint\",\"reason\":\"It is no longer needed\",\"impact\":\"Breakpoint #7 will be disabled\",\"requiresConfirmation\":true,\"parameters\":{\"breakpointId\":\"7\"}}]}"
			}) ?? throw new InvalidOperationException("ParseAgentResponse returned null.");

			AssertEqual("Step over the current statement.", GetProperty<string>(response, "Text"), "parsed response text");
			var actions = ((IEnumerable)(GetProperty<object>(response, "SuggestedActions") ?? throw new InvalidOperationException("SuggestedActions was null"))).Cast<object>().ToArray();
			AssertEqual(2, actions.Length, "parsed suggested action count");
			AssertEqual("StepOver", GetProperty<object>(actions[0], "Kind")?.ToString(), "normalized action kind");
			AssertEqual("Step over", GetProperty<string>(actions[0], "Title"), "parsed action title");
			AssertEqual(false, GetProperty<bool>(actions[0], "RequiresConfirmation"), "parsed confirmation flag");
			AssertEqual("DisableBreakpoint", GetProperty<object>(actions[1], "Kind")?.ToString(), "parsed breakpoint action kind");
			var parameters = GetProperty<object>(actions[1], "Parameters") ?? throw new InvalidOperationException("Parameters was null.");
			var value = parameters.GetType().GetProperty("Item")?.GetValue(parameters, new object[] { "breakpointId" });
			AssertEqual("7", value, "parsed breakpoint id parameter");
		}

		static Assembly AgentAssembly => typeof(dnSpy_Agent_Resources).Assembly;

		static object CreateInternal(string typeName) {
			var type = AgentAssembly.GetType(typeName) ?? throw new InvalidOperationException(typeName + " type not found.");
			return Activator.CreateInstance(type, nonPublic: true) ?? throw new InvalidOperationException("Could not create " + typeName + ".");
		}

		static string InvokeString(object instance, string methodName, params object?[] args) {
			var method = instance.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ?? throw new InvalidOperationException(methodName + " method not found.");
			return (string)(method.Invoke(instance, args) ?? string.Empty);
		}

		static T? GetProperty<T>(object instance, string propertyName) {
			var property = instance.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ?? throw new InvalidOperationException(propertyName + " property not found.");
			return (T?)property.GetValue(instance);
		}

		static void AssertEqual<T>(T expected, T actual, string name) {
			if (!object.Equals(expected, actual))
				throw new InvalidOperationException(name + " failed. Expected: " + expected + ", actual: " + actual);
		}
	}
}
