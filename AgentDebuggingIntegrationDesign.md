# dnSpy 调试 Agent 控件接入设计文档

## 1. 背景与目标

当前项目是一个基于 dnSpy 架构的 .NET 调试工具，UI 使用 WPF，调试能力以扩展形式组织。目标是在现有调试体验中增加一个 Agent 工具窗口，用于辅助分析当前调试状态、解释异常和断点命中原因、总结调用栈和变量、建议下一步调试动作，并在用户确认后执行部分安全的调试操作。

本设计的核心原则是：

- Agent 作为独立扩展接入，不侵入主窗口和底层调试引擎。
- 优先复用现有调试抽象契约，如 `DbgManager`、`DbgCallStackService`、`DbgCodeBreakpointsService`、`DbgLanguageService`。
- Agent 默认只读，不自动改变调试状态。
- 涉及继续、暂停、单步、断点、表达式求值等动作时必须受控、可取消、可审计。
- 严格区分 WPF UI 线程和调试器 dispatcher 线程，避免死锁和跨线程访问异常。

### 1.1 当前实施状态

阶段 1 的扩展骨架已提交（commit `3d0f46ea7`，位于 `Extensions/dnSpy.Agent/`），当前已按功能整理为子目录，包含：

- `Infrastructure/TheExtension.cs`：扩展入口
- `UI/AgentToolWindowContent.cs`：工具窗口注册与内容宿主
- `UI/AgentContent.cs` / `UI/AgentControl.xaml(.cs)` / `UI/AgentViewModel.cs`：Agent 工具窗口 UI
- `Infrastructure/Commands.cs`：Debug -> Windows -> Agent 菜单入口
- `dnSpy.Agent.csproj`：已加入 `dnSpy.sln`，net48/net10.0-windows 双目标构建通过

当前工作树已在阶段 1 骨架基础上补齐第一版 Agent 调试辅助闭环，包含：

- `dnSpy.Contracts.Debugger` 引用，Agent DLL 双目标构建通过并输出到主程序 bin。
- 调试状态、当前进程/运行时/线程、调用栈、断点和模块摘要快照采集。
- 变量摘要按设置开关采集，默认关闭，不在隐私开关关闭时读取变量值。
- 手动表达式求值，默认使用 `NoSideEffects` 和 `NoFuncEval`，支持取消。
- Agent 对话 UI、手动发送、附加上下文开关、请求取消、错误消息展示。
- OpenAI-compatible HTTP JSON 客户端、prompt 构造、基础脱敏和上下文截断。
- Agent 建议动作解析、确认卡片、状态变化失效、白名单动作执行结果写入消息流。
- Options -> Debugging -> Agent 设置页与持久化设置，包含上下文、求值和动作权限开关。

第一版仍刻意不实现自动变量展开和任意源码位置临时断点；这两项保留为后续增强。当前已新增轻量自动化验证项目 `Extensions/dnSpy.Agent.Tests`，覆盖资源本地化、脱敏和 Agent 动作响应解析。

## 2. 当前项目调试技术栈梳理

### 2.1 构建与运行时

项目统一配置位于 `DnSpyCommon.props`：

- 目标框架：`net48;net10.0-windows`
- UI：WPF，主程序还启用 WinForms 兼容
- 语言版本：`latest`
- 空引用：多项目开启 nullable
- 输出形态：主程序是 Windows 桌面应用，扩展 DLL 输出到主程序 bin 目录

主要依赖包括：

- `Microsoft.VisualStudio.Composition`：MEF 组合与缓存
- `System.ComponentModel.Composition`：扩展导出标注
- `Microsoft.VisualStudio.Text.UI.Wpf`：VS Text Editor WPF 控件体系
- `Microsoft.VisualStudio.Language.Intellisense`：编辑器智能提示相关能力
- `Roslyn`：C#/VB 编辑与脚本相关能力
- `dnlib`：.NET 元数据与程序集处理
- `Iced`：反汇编支持
- `Microsoft.Diagnostics.DbgShim`：CoreCLR 调试发现/附加
- `Microsoft.Diagnostics.Runtime`：CLR 诊断辅助
- `Mono.Debugger.Soft`：Mono/Unity 调试支持

### 2.2 扩展系统

主程序启动时会构建 MEF 容器，并扫描主程序 bin 目录和 `Extensions` 子目录（含其一级子目录）中的扩展 DLL。扩展 DLL 的命名模式是：

```text
*.x.dll
```

扩展入口使用：

```csharp
[ExportExtension]
sealed class TheExtension : IExtension
```

每个扩展可以：

- 提供 `ExtensionInfo`
- 合并 WPF ResourceDictionary
- 监听应用生命周期事件
- 通过 MEF 导出工具窗口、菜单项、命令、服务、设置页等

自动加载类使用：

```csharp
[ExportAutoLoaded]
sealed class Loader : IAutoLoaded
```

可以按 `AutoLoadedLoadType` 控制加载时机。

### 2.3 调试模块分层

调试相关代码主要位于：

```text
dnSpy/dnSpy.Contracts.Debugger
dnSpy/dnSpy.Contracts.Debugger.DotNet
dnSpy/dnSpy.Contracts.Debugger.DotNet.CorDebug
dnSpy/dnSpy.Contracts.Debugger.DotNet.Mono
Extensions/dnSpy.Debugger/dnSpy.Debugger
Extensions/dnSpy.Debugger/dnSpy.Debugger.DotNet
Extensions/dnSpy.Debugger/dnSpy.Debugger.DotNet.CorDebug
Extensions/dnSpy.Debugger/dnSpy.Debugger.DotNet.Mono
```

分层含义：

- `dnSpy.Contracts.Debugger`：通用调试抽象，不绑定具体运行时。
- `dnSpy.Contracts.Debugger.DotNet`：.NET 运行时相关契约。
- `dnSpy.Contracts.Debugger.DotNet.CorDebug`：CorDebug 调试相关契约。
- `dnSpy.Contracts.Debugger.DotNet.Mono`：Mono/Unity 调试相关契约。
- `Extensions/dnSpy.Debugger/dnSpy.Debugger`：通用调试 UI、调试服务实现、断点、调用栈、线程、模块、进程、输出窗口等。
- `Extensions/dnSpy.Debugger/dnSpy.Debugger.DotNet`：.NET 调试语言、元数据、求值、反编译映射等。
- `Extensions/dnSpy.Debugger/dnSpy.Debugger.DotNet.CorDebug`：.NET Framework/CoreCLR 调试引擎实现。
- `Extensions/dnSpy.Debugger/dnSpy.Debugger.DotNet.Mono`：Mono/Unity 调试引擎实现。

### 2.4 调试引擎

调试引擎通过 `DbgEngineProvider` 选择：

```csharp
public abstract class DbgEngineProvider {
    public abstract DbgEngine? Create(DbgManager dbgManager, DebugProgramOptions options);
}
```

当前主要实现：

- CorDebug 引擎
  - 支持 .NET Framework
  - 支持 .NET/CoreCLR
  - 使用 `ICorDebug`、`DbgShim` 等底层能力
- Mono/Unity 引擎
  - 使用 `Mono.Debugger.Soft`

上层工具窗口和服务不直接依赖具体引擎，而是依赖统一的 `DbgManager`、`DbgProcess`、`DbgThread`、`DbgRuntime` 等抽象。

Agent 不应新增调试引擎，也不应直接访问 CorDebug/Mono 的内部实现。Agent 应消费上层调试契约，这样可以同时适配 .NET Framework、CoreCLR、Mono 和 Unity。

### 2.5 调试会话中枢：DbgManager

`DbgManager` 是调试会话的核心入口，负责：

- 启动调试：`Start(DebugProgramOptions options)`
- 重新启动：`Restart()`
- 暂停全部进程：`BreakAll()`
- 继续全部进程：`RunAll()`
- 停止调试：`StopDebuggingAll()`
- 终止全部进程：`TerminateAll()`
- 分离全部进程：`DetachAll()`
- 当前进程：`CurrentProcess`
- 当前运行时：`CurrentRuntime`
- 当前线程：`CurrentThread`
- 进程集合：`Processes`
- 调试状态：`IsDebugging`、`IsRunning`
- 调试消息：`Message`、`MessageExceptionThrown`、`MessageBoundBreakpoint`、`MessageStepComplete` 等
- 输出消息：`WriteMessage()`、`DbgManagerMessage`

重要线程规则：

- 大部分调试事件在 `DbgManager.Dispatcher` 线程触发。
- `DbgManagerMessage` 注释说明可能来自随机线程。
- UI 更新必须切回 WPF UI 线程。

如果某个服务需要在第一次调试前挂事件，应导出：

```csharp
[Export(typeof(IDbgManagerStartListener))]
sealed class Listener : IDbgManagerStartListener {
    public void OnStart(DbgManager dbgManager) {
        // hook events
    }
}
```

### 2.6 工具窗口系统

工具窗口通过 `IToolWindowContentProvider` 注册：

```csharp
[Export(typeof(IToolWindowContentProvider))]
sealed class SomeToolWindowContentProvider : IToolWindowContentProvider {
    public IEnumerable<ToolWindowContentInfo> ContentInfos { get; }
    public ToolWindowContent? GetOrCreate(Guid guid);
}
```

窗口内容继承：

```csharp
public abstract class ToolWindowContent : IUIObjectProvider
```

关键属性：

- `UIObject`：WPF 控件或可由 DataTemplate 渲染的对象
- `FocusedElement`：默认获得焦点的元素
- `ZoomElement`：参与缩放的元素
- `Guid`：工具窗口唯一标识
- `Title`：标题
- `OnVisibilityChanged()`：窗口生命周期回调

打开窗口使用：

```csharp
IDsToolWindowService.Show(Guid guid, AppToolWindowLocation? location = null)
```

已有调试工具窗口包括：

- Locals
- Autos
- Watch
- Call Stack
- Threads
- Modules
- Processes
- Breakpoints
- Exception Settings
- Memory
- Output

Agent 窗口应采用相同模式实现。

### 2.7 调用栈

调用栈服务：

```csharp
public abstract class DbgCallStackService {
    public abstract DbgThread? Thread { get; }
    public abstract int ActiveFrameIndex { get; set; }
    public DbgStackFrame? ActiveFrame => Frames.ActiveStackFrame;
    public abstract DbgCallStackFramesInfo Frames { get; }
    public abstract event EventHandler<FramesChangedEventArgs>? FramesChanged;
}
```

调用栈帧：

```csharp
public abstract class DbgStackFrame : DbgObject {
    public abstract DbgThread Thread { get; }
    public abstract DbgCodeLocation? Location { get; }
    public abstract DbgModule? Module { get; }
    public abstract DbgStackFrameFlags Flags { get; }
    public abstract uint FunctionOffset { get; }
    public abstract uint FunctionToken { get; }
}
```

Agent 可以使用调用栈服务获取：

- 当前线程
- 当前活动帧
- 前 N 层调用栈
- 当前语句位置
- 当前模块和方法 token

注意：

- `Frames` 返回 `DbgCallStackFramesInfo`，其中 `FramesTruncated` 表示帧列表被截断，快照应携带该标志。
- 栈帧的方法签名格式化必须复用 `DbgLanguage.Formatter.FormatFrame()`，并用 `DbgEvaluationContextOptions.NoMethodBody` 创建轻量求值上下文（参考 `Extensions/dnSpy.Debugger/dnSpy.Debugger/ToolWindows/CallStack/StackFrameVM.cs`），不要自行解析 token。

### 2.8 断点服务

代码断点服务：

```csharp
public abstract class DbgCodeBreakpointsService {
    public abstract DbgCodeBreakpoint[] Breakpoints { get; }
    public abstract DbgCodeBreakpoint[] Add(DbgCodeBreakpointInfo[] breakpoints);
    public abstract void Modify(DbgCodeBreakpointAndSettings[] settings);
    public abstract void Remove(DbgCodeBreakpoint[] breakpoints);
    public abstract DbgCodeBreakpoint? TryGetBreakpoint(DbgCodeLocation location);
    public abstract void Clear();
}
```

断点支持：

- 启用/禁用
- 条件
- 命中次数
- 过滤器
- Trace message
- 标签
- 临时断点
- 隐藏断点
- 一次性断点

Agent 可用于：

- 总结当前断点状态
- 解释断点未绑定原因
- 推荐条件断点
- 在用户确认后添加隐藏临时一次性断点，用于受控的 Run To Cursor/Run Until 类场景

### 2.9 表达式求值

表达式求值入口：

```csharp
DbgLanguageService
DbgLanguage
DbgExpressionEvaluator
```

流程：

1. 通过当前 runtime kind 获取当前语言。
2. 使用当前帧创建 `DbgEvaluationContext`。
3. 创建 `DbgEvaluationInfo`。
4. 调用 `DbgExpressionEvaluator.Evaluate()`。

求值选项：

```csharp
DbgEvaluationOptions.Expression
DbgEvaluationOptions.NoSideEffects
DbgEvaluationOptions.NoFuncEval
DbgEvaluationOptions.RawLocals
```

Agent 自动采集变量或表达式时默认必须使用：

```csharp
DbgEvaluationOptions.Expression |
DbgEvaluationOptions.NoSideEffects |
DbgEvaluationOptions.NoFuncEval
```

只有用户明确允许时，才可以开启可能调用被调试程序代码的 func-eval。

关键机制（已对照实现验证）：

1. 求值用的 `DbgEvaluationContext` 创建时不能带 `DbgEvaluationContextOptions.NoMethodBody`，`DbgExpressionEvaluatorImpl.Evaluate` 对此有断言（"Missing method debug info"）。这意味着创建 context 可能触发对当前方法的反编译（获取序列点），开销不小，同一次暂停内应缓存复用。缓存模式参考 `DbgCodeBreakpointConditionChecker`：用 `DbgObject.GetOrCreateData<T>()` 缓存 `DbgEvaluationContext` 和 `CreateExpressionEvaluatorState()` 的结果，语言或表达式变化时重建。
2. `Evaluate()` 返回的 `DbgValue` 在 runtime 恢复运行时自动关闭（`CloseOnContinue`）。必须在暂停期间立刻把值格式化成字符串写入快照 DTO，不能持有 `DbgValue` 跨越继续运行。
3. 变量快照优先使用 `DbgLanguage.LocalsProvider`（`DbgLocalsValueNodeProvider`，即 Locals 窗口的数据源），而不是把局部变量逐个拼成表达式求值。
4. 仅做格式化（栈帧、线程位置等）时用 `NoMethodBody` 创建轻量 context，避免不必要的反编译。
5. func-eval 超时通过 `CreateContext` 的 `funcEvalTimeout` 参数控制，默认 `DbgLanguage.DefaultFuncEvalTimeout` 为 1 秒。

### 2.10 单步执行

单步通过 `DbgThread.CreateStepper()` 创建：

```csharp
var thread = dbgManager.CurrentThread.Current;
var stepper = thread.CreateStepper();
stepper.Step(DbgStepKind.StepOver, autoClose: true);
```

支持：

- `StepInto`
- `StepOver`
- `StepOut`
- `StepIntoProcess`
- `StepOverProcess`
- `StepOutProcess`

Agent 执行单步前必须检查：

- 当前正在调试
- 当前线程不为空
- 当前进程处于暂停状态
- 当前没有未完成的 Agent 动作

## 3. Agent 功能范围

### 3.1 MVP 功能

第一阶段只做只读辅助：

- 显示 Agent 工具窗口
- 显示当前调试摘要
- 监听调试状态变化
- 在暂停时生成上下文快照
- 用户点击按钮后把上下文发送给 Agent
- Agent 返回：
  - 当前停在什么位置
  - 为什么停下
  - 调用栈摘要
  - 可能的异常原因
  - 下一步建议

MVP 不自动执行任何调试动作。

### 3.2 第二阶段功能

增加受控动作：

- 继续
- 暂停
- 停止调试
- Step Into/Over/Out
- 切换当前帧
- 添加临时一次性断点
- 启用/禁用断点
- 只读表达式求值

所有动作需要：

- Agent 给出计划
- UI 明确展示将执行的动作
- 用户点击确认
- 执行结果写入 Agent 对话

### 3.3 第三阶段功能

增强分析能力：

- 根据当前异常自动收集异常类型、HResult、消息、抛出模块、调用栈
- 根据断点命中收集断点 ID、绑定模块、命中线程、条件和 trace 配置
- 变量快照
- 模块列表摘要
- 线程状态摘要
- 进程架构、运行时、AppDomain、动态模块信息
- 结合反编译文档上下文解释当前代码（当前帧到反编译文本的映射路径尚未调研，预计涉及 `IDocumentTabService`/反编译器服务，实施前需补充调研）

### 3.4 明确不做的事

初期不建议做：

- 自动继续或自动单步
- 默认上传全部源码
- 默认上传全部变量值
- 默认读取大块内存
- 默认允许函数求值
- 直接修改被调试进程内存
- 直接调用 CorDebug/Mono 内部实现
- 复用 internal UI 类作为公共 API

## 4. 总体架构

扩展项目结构（按功能分类，标注现状）：

```text
Extensions/dnSpy.Agent/
  dnSpy.Agent.csproj            已存在（SDK 项目递归包含子目录下 .cs/.xaml）
  Infrastructure/               扩展注册、菜单命令和通用基础设施
    TheExtension.cs             已存在
    Commands.cs                 已存在（Debug -> Windows -> Agent 菜单入口，默认打开到右侧）
    UIDispatcher.cs             已存在（UI 线程调度辅助，仿照 dnSpy.Debugger 内部同名类自行实现）
    LazyToolWindowVMHelper.cs   计划（懒加载策略，仿照 dnSpy.Debugger 内部同名类自行实现）
  UI/                           工具窗口内容、XAML 和 ViewModel
    AgentToolWindowContent.cs   已存在
    AgentContent.cs             已存在
    AgentControl.xaml           已存在
    AgentControl.xaml.cs        已存在
    AgentViewModel.cs           已存在，已扩展
  Debugging/                    调试上下文采集、动作执行和调试输出写入
    AgentDebugContextService.cs 已存在
    AgentDebugActionsService.cs 已存在（表达式求值和白名单调试动作执行）
    AgentDbgTextWriter.cs       已存在
  Llm/                          模型请求、prompt 构造和脱敏
    AgentClient.cs              已存在
    AgentPromptBuilder.cs       已存在
    AgentRedactionService.cs    已存在（基础脱敏，见 12.2）
  Settings/                     Agent 设置模型、Options 页面和设置 UI
    AgentSettings.cs            已存在
    AgentSettingsPage.cs        已存在
    AgentSettingsControl.xaml   已存在
    AgentSettingsControl.xaml.cs 已存在
  Properties/
    dnSpy.Agent.Resources.resx  已存在（neutral/en）
    dnSpy.Agent.Resources.zh-CN.resx 已存在
  Models/
    DebugContextSnapshot.cs     已存在
    DebugActionPlan.cs          已存在（模型响应解析和确认执行已接入）
    AgentMessage.cs             已存在
Extensions/dnSpy.Agent.Tests/
  dnSpy.Agent.Tests.csproj      已存在（无第三方测试框架的控制台验证项目）
  Program.cs                    已存在
```

### 4.1 组件职责

#### TheExtension

职责：

- 声明扩展信息
- 合并 Agent 样式资源（当前实现返回空集合；仅当需要自定义样式模板时再添加 `Themes/wpf.styles.templates.xaml` 并同步此处）
- 响应应用生命周期事件

当前实现：

```csharp
[ExportExtension]
sealed class TheExtension : IExtension {
    public IEnumerable<string> MergedResourceDictionaries {
        get { yield break; }
    }

    public ExtensionInfo ExtensionInfo => new ExtensionInfo {
        ShortDescription = "Debugging Agent",
    };

    public void OnEvent(ExtensionEvent @event, object? obj) {
    }
}
```

#### AgentToolWindowContentProvider

职责：

- 向主程序注册 Agent 工具窗口
- 延迟创建 `AgentToolWindowContent`
- 返回默认位置和排序

默认位置建议：

```csharp
AppToolWindowLocation.DefaultHorizontal
```

排序建议放在调试工具窗口和 Output 之间，例如：

```csharp
AppToolWindowConstants.DEFAULT_CONTENT_ORDER_BOTTOM_DEBUGGER_MEMORY + 100
```

如果不想改公共常量，直接使用固定数字也可以：

```csharp
20050
```

#### AgentToolWindowContent

职责：

- 实现 `ToolWindowContent`
- 持有 `Lazy<IAgentContent>`
- 转发生命周期：
  - Added -> `OnShow()`
  - Removed -> `OnClose()`
  - Visible -> `OnVisible()`
  - Hidden -> `OnHidden()`

#### AgentContent

职责：

- 创建 `AgentControl`
- 绑定 `AgentViewModel`
- 注册 WPF 命令
- 暴露 FocusedElement 和 ZoomElement

#### AgentViewModel

职责：

- 维护对话消息
- 维护当前调试摘要
- 发起上下文采集
- 调用 Agent 客户端
- 渲染 Agent 回复
- 展示动作确认卡片
- 调用动作服务执行确认后的动作

#### AgentDebugContextService

职责：

- 监听或读取 `DbgManager`
- 读取当前进程、运行时、线程
- 读取调用栈
- 读取断点状态
- 读取当前暂停原因
- 受控读取变量/表达式
- 生成不可变 `DebugContextSnapshot`

#### AgentDebugActionsService

职责：

- 封装调试动作
- 检查动作前置条件
- 切换到正确 dispatcher
- 返回执行结果

可提供动作：

```csharp
Task<AgentActionResult> ContinueAsync();
Task<AgentActionResult> BreakAllAsync();
Task<AgentActionResult> StopDebuggingAsync();
Task<AgentActionResult> StepAsync(DbgStepKind kind);
Task<AgentActionResult> AddTemporaryBreakpointAsync(DbgCodeLocation location);
Task<AgentActionResult> EvaluateExpressionAsync(string expression, SafeEvalOptions options);
```

#### AgentPromptBuilder

职责：

- 把 `DebugContextSnapshot` 转换成模型输入
- 做脱敏和截断
- 限制上下文大小
- 生成结构化 prompt

#### AgentClient

职责：

- 对接实际 LLM 服务
- 支持取消
- 支持超时
- 支持流式响应
- 隐藏 API Key
- 统一错误处理

#### AgentSettings

职责：

- 模型服务地址
- API Key 引用
- 是否自动附带调用栈
- 是否自动附带断点
- 是否自动附带变量
- 是否允许上传源码片段
- 是否允许 func-eval
- 是否允许 Agent 建议动作
- 是否允许 Agent 执行动作

## 5. 扩展项目设计

### 5.1 csproj

建议项目文件：

```xml
<Project Sdk="Microsoft.NET.Sdk.WindowsDesktop">
  <Import Project="..\..\DnSpyCommon.props" />

  <PropertyGroup>
    <Copyright>$(DnSpyAssemblyCopyright)</Copyright>
    <Version>$(DnSpyAssemblyVersion)</Version>
    <InformationalVersion>$(DnSpyAssemblyInformationalVersion)</InformationalVersion>
    <AssemblyName>dnSpy.Agent.x</AssemblyName>
    <SignAssembly>True</SignAssembly>
    <AssemblyOriginatorKeyFile>..\..\dnSpy.snk</AssemblyOriginatorKeyFile>
    <OutputPath>..\..\dnSpy\dnSpy\bin\$(Configuration)\</OutputPath>
    <Nullable>enable</Nullable>
    <UseWPF>true</UseWPF>
  </PropertyGroup>

  <ItemGroup>
    <ProjectReference Include="..\..\dnSpy\dnSpy.Contracts.DnSpy\dnSpy.Contracts.DnSpy.csproj" />
    <ProjectReference Include="..\..\dnSpy\dnSpy.Contracts.Debugger\dnSpy.Contracts.Debugger.csproj" />
    <ProjectReference Include="..\..\dnSpy\dnSpy.Contracts.Debugger.DotNet\dnSpy.Contracts.Debugger.DotNet.csproj" />
    <ProjectReference Include="..\..\dnSpy\dnSpy.Contracts.Logic\dnSpy.Contracts.Logic.csproj" />
  </ItemGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.VisualStudio.Text.UI.Wpf" Version="$(MSVSTextVersion)" />
  </ItemGroup>
</Project>
```

说明：

- `AssemblyName` 必须以 `.x` 结尾，生成 `dnSpy.Agent.x.dll`。
- 输出目录与其他调试扩展一致。
- 如果 MVP 不需要 .NET 特有信息，可以先不引用 `dnSpy.Contracts.Debugger.DotNet`。
- 当前 csproj 已引用 `dnSpy.Contracts.Debugger`，暂未引用 `dnSpy.Contracts.Debugger.DotNet`。
- JSON 依赖：当前实现显式添加 `Newtonsoft.Json` 的 PackageReference，版本号使用 `DnSpyCommon.props` 中的 `$(NewtonsoftJsonVersion)`，避免为 net48/net10 双目标引入额外 SDK 依赖差异。

### 5.2 解决方案接入

需要把项目加入 `dnSpy.sln`。后续构建时，Agent DLL 会输出到主程序 bin 目录，主程序启动扫描后会加载。

### 5.3 菜单入口

建议添加：

```text
Debug -> Windows -> Agent
```

使用：

```csharp
[ExportMenuItem(
    OwnerGuid = MenuConstants.APP_MENU_DEBUG_WINDOWS_GUID,
    Header = "Agent",
    Group = MenuConstants.GROUP_APP_MENU_DEBUG_WINDOWS_INFO,
    Order = 100)]
```

命令执行：

```csharp
toolWindowService.Show(AgentToolWindowContent.THE_GUID);
```

是否可见：

- Agent 窗口可以始终可见。
- 如果只希望调试时显示，则依赖 `DbgManager.IsDebugging`。

推荐始终可见，因为用户可能想在未开始调试前询问启动/附加建议。

### 5.4 本地化

仓库有完整的本地化基础设施：每个扩展带 `Properties/<扩展名>.Resources.resx` 及多语言 satellite 资源（dnSpy.Debugger 有 15 种语言，简体中文翻译已完成），菜单项 Header 支持 `res:` 前缀引用资源键（如 `Header = "res:CallStackCommand"`）。

约定：

- MVP 阶段可暂用硬编码英文字符串（当前骨架即如此）。
- 正式合入前建立 `Properties/dnSpy.Agent.Resources.resx`，至少提供 en 和 zh-CN，窗口标题、菜单 Header、设置页文本全部改走资源键。

## 6. UI 设计

### 6.1 窗口布局

Agent 工具窗口建议使用三段式布局：

```text
┌──────────────────────────────────────┐
│ Header: 状态摘要 + 当前进程/线程       │
├──────────────────────────────────────┤
│ Messages: 对话与分析结果              │
│                                      │
│ - User message                       │
│ - Agent answer                       │
│ - Debug snapshot card                │
│ - Action confirmation card           │
├──────────────────────────────────────┤
│ Composer: 输入框 + 附加上下文按钮      │
└──────────────────────────────────────┘
```

### 6.2 Header

展示：

- 调试状态：未调试/运行中/暂停/混合
- 当前进程名和 PID
- 当前线程 ID/托管线程 ID
- 当前暂停原因
- 上下文是否已附加

### 6.3 Messages

消息类型：

- 用户输入
- Agent 回复
- 系统事件
- 调试快照
- 动作计划
- 动作执行结果
- 错误消息

Agent 回复中应区分：

- 观察
- 推断
- 建议
- 可执行动作

### 6.4 Composer

控件：

- 多行输入框
- 发送按钮
- 附加当前上下文开关
- 附加变量开关
- 停止生成按钮
- 清空对话按钮

默认：

- 附加调用栈：开
- 附加断点：开
- 附加变量：关
- 附加源码片段：关

### 6.5 动作确认卡片

当 Agent 建议动作时，显示卡片：

```text
建议动作：Step Over
原因：当前停在属性 getter 调用前，Step Over 可跳过内部实现。
影响：被调试线程将执行一条单步操作。

[执行] [取消]
```

动作执行前不允许直接调用调试 API。

## 7. 调试上下文模型

### 7.1 DebugContextSnapshot

建议模型：

```csharp
sealed class DebugContextSnapshot {
    public DateTimeOffset CreatedAt { get; init; }
    public DebugSessionState Session { get; init; }
    public DebugProcessSnapshot? CurrentProcess { get; init; }
    public DebugRuntimeSnapshot? CurrentRuntime { get; init; }
    public DebugThreadSnapshot? CurrentThread { get; init; }
    public BreakReasonSnapshot? BreakReason { get; init; }
    public IReadOnlyList<StackFrameSnapshot> StackFrames { get; init; }
    public IReadOnlyList<BreakpointSnapshot> Breakpoints { get; init; }
    public IReadOnlyList<ModuleSnapshot> Modules { get; init; }
    public IReadOnlyList<VariableSnapshot> Variables { get; init; }
    public IReadOnlyList<string> Warnings { get; init; }
}
```

### 7.2 Session

字段：

- `IsDebugging`
- `IsRunning`
- `ProcessCount`
- `RuntimeCount`
- `CurrentLanguage`

### 7.3 CurrentProcess

字段：

- `Id`
- `Name`
- `Filename`
- `Architecture`
- `Bitness`
- `OperatingSystem`
- `State`
- `IsRunning`
- `Debugging`

### 7.4 CurrentRuntime

字段：

- `Name`
- `Guid`
- `RuntimeKindGuid`
- `Tags`
- `AppDomainCount`
- `ModuleCount`
- `ThreadCount`

### 7.5 CurrentThread

字段：

- `Id`
- `ManagedId`
- `Name`
- `Kind`
- `State`
- `SuspendedCount`

### 7.6 BreakReason

从 `DbgRuntime.BreakInfos` 和 `DbgManager.Message*` 事件提取：

- `Unknown`
- `Connected`
- `ExceptionThrown`
- `BoundBreakpoint`
- `EntryPointBreak`
- `ProgramBreak`
- `StepComplete`
- `Break`
- `UserMessage`

异常信息：

- Exception ID
- Exception name
- Message
- HResult
- IsUnhandled
- Process ID

断点信息：

- Breakpoint ID
- Module
- Address
- Bound breakpoint message

参考实现：`Extensions/dnSpy.Debugger/dnSpy.Debugger/DbgUI/DebuggerImpl.cs` 中用 `dbgManager.CurrentRuntime.Break?.BreakInfos` 组装"当前停在哪里"的提示消息，快照提取逻辑可对照该实现。

### 7.7 StackFrame

字段：

- `Index`
- `IsActive`
- `HasLocation`
- `LocationType`
- `ModuleName`
- `ModuleFileName`
- `FunctionToken`
- `FunctionOffset`
- `Flags`

快照还应在栈列表层面携带 `FramesTruncated`（来自 `DbgCallStackFramesInfo`），表示帧列表被截断。

后续可以增加格式化后的方法签名：复用 `DbgLanguage.Formatter.FormatFrame()` 并以 `NoMethodBody` 创建轻量上下文（参考 `StackFrameVM`），而不是自行解析 token。

### 7.8 Breakpoint

字段：

- `Id`
- `IsEnabled`
- `IsHidden`
- `IsTemporary`
- `IsOneShot`
- `HasCondition`
- `HasHitCount`
- `HasFilter`
- `HasTrace`
- `Labels`
- `BoundCount`
- `BoundMessage`
- `LocationType`

### 7.9 Variable

默认不采集变量。用户启用后：

- 仅在暂停状态采集
- 限制数量
- 限制字符串长度
- 默认禁止 func-eval
- 出错时记录错误，不抛出到 UI

字段：

- `Name`
- `Type`
- `ValuePreview`
- `Error`
- `IsExpandable`

## 8. 线程模型

### 8.1 线程类型

系统里至少存在：

- WPF UI 线程
- `DbgManager.Dispatcher` 调试线程
- Agent 网络请求后台线程
- 可能的模型流式响应线程

### 8.2 基本规则

规则 1：读取调试对象尽量在调试线程。

```csharp
dbgManager.Dispatcher.BeginInvoke(() => {
    // read debugger state
});
```

规则 2：更新 ObservableCollection 和 WPF 属性必须在 UI 线程。

```csharp
uiDispatcher.UI(() => {
    Messages.Add(message);
});
```

注意：`UIDispatcher` 不是公共契约，而是 dnSpy 各程序集内部各自复制一份的 internal 辅助类（`dnSpy/dnSpy/UI/UIDispatcher.cs`、`Extensions/dnSpy.Debugger/dnSpy.Debugger/UI/UIDispatcher.cs` 等）。Agent 扩展需按同样模式在自己项目内实现一份，或直接持有窗口创建时捕获的 WPF `Dispatcher`。

规则 3：Agent 网络请求不能阻塞 UI 线程或调试线程。

规则 4：不要在 UI 线程同步等待调试线程，也不要在调试线程同步等待 UI 线程。

规则 5：传给 AgentClient 的是快照 DTO，不是 `DbgObject`。

规则 6：一份快照（栈帧、BreakInfos、当前进程/线程）必须在 `DbgManager.Dispatcher` 上一次性读取完成（`Dispatcher.BeginInvoke`），因为进程随时可能恢复运行，分批跨线程读取会得到撕裂状态。

### 8.3 生命周期

工具窗口生命周期：

- `OnShow`：创建 VM、订阅必要事件、刷新当前摘要
- `OnVisible`：启用实时 UI 更新
- `OnHidden`：暂停高频 UI 更新
- `OnClose`：取消请求、取消未确认动作、解除事件订阅

建议实现类似 `LazyToolWindowVMHelper` 的懒加载策略（该类在 dnSpy.Debugger 扩展和主程序 Bookmarks 中各有一份 internal 实现，不能直接引用，需在 Agent 项目内复制实现）：

- 打开窗口才订阅调试事件
- 隐藏后延迟释放重资源
- 调试停止且窗口不可见时释放上下文缓存

## 9. Agent 调试动作设计

### 9.1 动作枚举

```csharp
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
```

注意：`Restart`、`DetachAll`、`TerminateAll` 不在第二阶段功能范围（见 3.2），列入枚举仅为预留。第二阶段不实现这三项，也不将其作为可用工具暴露给模型。

### 9.2 动作计划

```csharp
sealed class DebugActionPlan {
    public AgentDebugActionKind Kind { get; init; }
    public string Title { get; init; }
    public string Reason { get; init; }
    public string Impact { get; init; }
    public bool RequiresConfirmation { get; init; } = true;
    public IReadOnlyDictionary<string, string> Parameters { get; init; }
}
```

### 9.3 执行策略

动作执行前检查：

- 当前调试状态仍然匹配计划生成时的状态
- 当前进程/线程未变化，或用户确认继续执行
- 表达式求值仍在暂停状态
- 断点位置仍有效

动作执行后：

- 记录结果到消息流
- 刷新上下文摘要
- 如果动作导致运行，取消当前帧/变量相关缓存

### 9.4 单步示例

```csharp
void Step(DbgStepKind kind) {
    var thread = dbgManager.CurrentThread.Current;
    if (thread is null)
        return;

    if (thread.Process.State != DbgProcessState.Paused)
        return;

    var stepper = thread.CreateStepper();
    stepper.Step(kind, autoClose: true);
}
```

### 9.5 临时断点示例

```csharp
var info = new DbgCodeBreakpointInfo(
    location.Clone(),
    new DbgCodeBreakpointSettings { IsEnabled = true },
    DbgCodeBreakpointOptions.Hidden |
    DbgCodeBreakpointOptions.Temporary |
    DbgCodeBreakpointOptions.OneShot);

var breakpoint = dbgCodeBreakpointsService.Add(info);
dbgManager.RunAll();
```

注意：

- `DbgCodeLocation` 有所有权要求，如果不拥有必须 `Clone()`。
- 失败时需要关闭 clone 或由断点服务接管。

## 10. 表达式求值安全设计

### 10.1 默认求值模式

默认使用：

```csharp
DbgEvaluationOptions.Expression |
DbgEvaluationOptions.NoSideEffects |
DbgEvaluationOptions.NoFuncEval
```

这意味着：

- 不调用属性 getter
- 不调用方法
- 不执行可能改变 debuggee 状态的代码
- 不允许需要 func-eval 的结果

### 10.2 高风险求值

需要用户显式启用：

- 调用方法
- 调用属性 getter
- 调用 `ToString()`
- 读取大量集合
- 展开深层对象

UI 需要提示：

```text
该表达式可能执行被调试进程代码，可能改变状态或导致死锁。是否继续？
```

### 10.3 超时和取消

求值应有：

- `CancellationToken`
- func-eval timeout：通过 `CreateContext` 的 `funcEvalTimeout` 参数设置，默认 `DbgLanguage.DefaultFuncEvalTimeout`（1 秒）
- 最大变量数量
- 最大字符串长度
- 最大递归深度

## 11. AgentClient 设计

### 11.1 抽象接口

```csharp
interface IAgentClient {
    Task<AgentResponse> SendAsync(
        AgentRequest request,
        IProgress<AgentToken>? progress,
        CancellationToken cancellationToken);
}
```

### 11.2 请求模型

```csharp
sealed class AgentRequest {
    public string UserMessage { get; init; }
    public DebugContextSnapshot? DebugContext { get; init; }
    public AgentSettingsSnapshot Settings { get; init; }
}
```

### 11.3 响应模型

```csharp
sealed class AgentResponse {
    public string Text { get; init; }
    public IReadOnlyList<DebugActionPlan> SuggestedActions { get; init; }
    public IReadOnlyList<string> Warnings { get; init; }
}
```

### 11.4 网络与依赖

如果需要接 OpenAI 或其他模型服务，需要决定：

- 是否引入官方 SDK
- 是否使用 `HttpClient` 手写 REST
- API Key 存储方式
- 是否支持企业内网代理
- 是否支持本地模型端点

考虑到项目多目标 `net48;net10.0-windows`，为了减少依赖冲突，推荐初期使用 `HttpClient` + JSON DTO，避免直接引入较重 SDK。JSON 序列化可优先用项目已有依赖；若新增依赖，需要确认 net48 和 net10 双目标兼容。

## 12. 隐私与安全边界

### 12.1 默认不上传

默认不上传：

- 完整源码
- 完整反编译代码
- 完整变量对象图
- 内存 dump
- API Key
- 用户机器路径中的敏感片段
- 环境变量

默认可上传：

- 调试状态摘要
- 调用栈基础结构
- 模块名
- 异常类型和消息
- 断点摘要

### 12.2 脱敏规则

应提供 `AgentRedactionService`：

- 路径只保留文件名或相对路径
- 字符串变量默认截断
- 命中常见 token/key/password 字段名时隐藏值
- 用户可在设置里配置额外脱敏关键词

### 12.3 动作权限

动作分级：

低风险：

- 读取调试状态
- 读取调用栈
- 读取断点摘要

中风险：

- 表达式求值，禁止副作用
- 切换当前帧

高风险：

- 继续运行
- 单步
- 停止调试
- 分离/终止进程
- 添加/删除断点
- 允许 func-eval
- 写内存

高风险动作默认必须确认。写内存初期不提供。

## 13. 错误处理

需要处理：

- 未开始调试
- 当前正在运行，无法读取调用栈
- 当前线程为空
- 当前帧为空
- 断点位置为空
- 表达式求值失败
- func-eval 超时
- Agent 网络超时
- API Key 缺失
- 模型响应无法解析动作
- 调试状态在动作确认前变化

错误展示原则：

- 不弹全局 MessageBox，除非现有平台 API 强制要求。
- 在 Agent 消息流内展示错误。
- 可恢复错误不打断调试流程。
- 执行动作失败要展示失败原因和当前状态。

## 14. 设置页设计

新增设置页建议放在：

```text
Options -> Debugging -> Agent
```

设置项：

- Enable Agent
- Model endpoint
- API key
- Model name
- Request timeout
- Max context tokens/characters
- Include call stack by default
- Include breakpoints by default
- Include modules by default
- Include variables by default
- Include source by default
- Allow no-side-effect expression evaluation
- Allow function evaluation
- Allow suggested debug actions
- Require confirmation for all actions
- Redaction keywords

设置存储可使用现有 `ISettingsService` 模式。

## 15. 与现有 UI 的关系

Agent 不替代现有工具窗口，而是聚合和解释它们的信息：

- Locals/Autos/Watch：变量来源
- Call Stack：调用栈来源
- Breakpoints：断点来源
- Threads：线程来源
- Modules：模块来源
- Processes：进程来源
- Output：调试输出来源

Agent 窗口自身不应重复实现完整表格能力，只做摘要、解释、建议、受控动作。

## 16. 测试计划

当前自动化验证入口：

```powershell
dotnet run --project Extensions\dnSpy.Agent.Tests\dnSpy.Agent.Tests.csproj -c Debug
```

覆盖范围：

- neutral/en 和 zh-CN 资源访问
- 路径、敏感字段和值截断脱敏
- Agent JSON 响应解析、动作 kind 归一化和确认标志解析

### 16.1 构建测试

- `dnSpy.Agent.x.dll` 能生成到主程序 bin
- 主程序启动时能加载扩展
- MEF 组合无错误
- 资源字典能正确合并

### 16.2 UI 测试

- Agent 窗口可以从菜单打开
- 窗口关闭/隐藏/重新打开不重复订阅事件
- 调试状态变化时 Header 更新
- 发送请求时 UI 不阻塞
- 取消请求有效

### 16.3 调试状态测试

场景：

- 未开始调试
- 启动后运行中
- 断点暂停
- 异常暂停
- StepComplete 暂停
- 多进程调试
- 当前线程切换
- 调试结束

### 16.4 动作测试

- Continue
- BreakAll
- StopDebugging
- StepInto/StepOver/StepOut
- EnableBreakpoint/DisableBreakpoint
- 添加隐藏临时一次性断点
- 表达式求值成功
- 表达式求值失败
- 表达式求值超时

### 16.5 安全测试

- 默认不上传变量值
- 默认不上传源码
- 路径脱敏
- token/password 字段脱敏
- 高风险动作必须确认
- 状态变化后动作计划失效

## 17. 分阶段实施计划

### 阶段 1：扩展和空工具窗口

目标：

- 新建 `dnSpy.Agent.x` 扩展项目
- 注册 `TheExtension`
- 注册 Agent 工具窗口
- 添加 Debug 菜单入口
- 显示基础 WPF 控件

验收：

- 构建成功
- 主程序启动能加载扩展
- 菜单可以打开 Agent 窗口

### 阶段 2：调试上下文只读采集

目标：

- 注入 `Lazy<DbgManager>`
- 注入 `Lazy<DbgCallStackService>`
- 注入 `Lazy<DbgCodeBreakpointsService>`
- 显示当前调试状态
- 调试暂停时生成快照

验收：

- 未调试时显示空状态
- 断点暂停时显示进程、线程、调用栈
- 调试结束后清理状态

### 阶段 3：Agent 对话

目标：

- 增加输入框、消息列表
- 实现 `AgentPromptBuilder`
- 实现 `AgentClient`
- 支持取消请求
- 支持上下文开关

验收：

- 用户可发送当前上下文
- Agent 回复显示在窗口中
- 网络失败有错误提示

### 阶段 4：表达式和变量

当前状态：已实现。

目标：

- 支持用户手动输入表达式
- 默认安全求值
- 支持变量摘要
- 增加求值超时和取消

验收：

- 暂停时可安全求值
- 运行中不能求值
- func-eval 默认禁用
- 变量摘要仅在 `IncludeVariables` 开启时采集，默认关闭

### 阶段 5：受控调试动作

当前状态：已实现第一版白名单动作闭环。

目标：

- Agent 生成动作计划
- UI 展示确认卡片
- 用户确认后执行
- 动作结果写入消息流

验收：

- StepOver 可用
- Continue 可用
- EnableBreakpoint/DisableBreakpoint 可用（按断点 id）
- AddTemporaryBreakpoint 可用（当前实现为活动帧位置的隐藏一次性临时断点）
- 状态变化后计划失效

### 阶段 6：设置页和隐私

当前状态：已实现设置页、持久化、基础脱敏、权限开关和 neutral/zh-CN `.resx` 本地化资源。

目标：

- 增加设置页
- 持久化配置
- 增加脱敏规则
- 增加权限开关

验收：

- 设置重启后保留
- 隐私开关生效
- 高风险能力可统一禁用

## 18. 关键风险与规避

### 18.1 线程死锁

风险：

- UI 线程同步等待调试线程
- 调试线程同步等待 UI 线程

规避：

- 全部使用异步调度
- 快照 DTO 作为线程边界
- 不跨线程持有可变调试对象

### 18.2 表达式求值副作用

风险：

- 属性 getter 或方法调用改变 debuggee 状态
- func-eval 死锁

规避：

- 默认 `NoSideEffects | NoFuncEval`
- 高风险求值必须用户确认
- 超时和取消

### 18.3 上下文泄漏

风险：

- 上传源码、路径、变量敏感值

规避：

- 默认只上传摘要
- 脱敏服务
- 明确 UI 开关
- 请求预览

### 18.4 内部 API 依赖

风险：

- 直接依赖 `Extensions/dnSpy.Debugger` internal 类，后续维护困难

规避：

- 只依赖 `dnSpy.Contracts.*`
- 必要时新增公共契约，而不是引用内部 UI 实现

### 18.5 MEF 组合失败

风险：

- 新扩展导出重复类型
- 构造函数依赖不可满足

规避：

- 使用 `Lazy<T>` 延迟依赖
- MVP 阶段减少导出类型
- 构造函数不要做重逻辑

## 19. 建议的第一版交付内容

第一版建议交付：

- `dnSpy.Agent.x` 扩展项目
- Agent 工具窗口
- Debug 菜单入口
- 当前调试状态 Header
- 调用栈/断点摘要快照
- 手动发送上下文给模型
- Agent 回复显示
- 请求取消
- 手动安全表达式求值
- 按需变量摘要
- Agent 建议动作确认卡片
- 白名单动作执行：Continue、Break、StopDebugging、StepInto/Over/Out、Enable/Disable Breakpoint、活动帧临时断点
- 基础设置：endpoint、API key、model、是否附加上下文、上下文内容、求值和动作权限

不在第一版做：

- 自动执行动作
- 自动变量展开
- 默认启用 func-eval
- 任意源码位置临时断点
- 写内存
- 大规模源码上传

## 20. 总结

当前项目已经具备非常适合接入 Agent 的扩展基础：WPF 工具窗口、MEF 扩展、统一调试契约、调用栈服务、断点服务、表达式求值服务和调试动作接口都已经存在。Agent 的最佳接入方式是新增独立 `dnSpy.Agent.x` 扩展，通过工具窗口聚合现有调试上下文，再通过受控动作服务调用现有调试 API。

设计重点不在于重写调试能力，而在于：

- 正确采集上下文
- 正确跨线程
- 正确限制副作用
- 正确保护隐私
- 正确把 Agent 建议转成用户可确认的调试动作

按分阶段路线推进，可以先快速得到一个只读分析工具窗口，再逐步扩展到可执行调试辅助。
