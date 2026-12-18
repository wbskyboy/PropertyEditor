# PropertyEditor

WPF / C# / .NET Framework 4.8 的 Blender 风格属性编辑器原型。当前实现包含可嵌入控件库、核心属性模型和 Demo 应用。

## 构建和运行

需要 Visual Studio 2022（含 .NET Framework 4.8 Developer Pack）或已安装 .NET Framework 4.8 引用程序集：

```powershell
dotnet restore PropertyEditor.sln
dotnet build PropertyEditor.sln -c Release
Start-Process .\src\PropertyEditor.Demo\bin\Release\net48\PropertyEditor.Demo.exe
```

解决方案包含：

- `src/PropertyEditor.Core`：属性定义、动态/CLR 对象适配器、数值和颜色值、验证、依赖条件和撤销事务。
- `src/PropertyEditor.Wpf`：`PropertyEditor` 控件、Blender 主题、可回收的一维行投影、基础编辑器和注册表。
- `src/PropertyEditor.Demo`：参考图中的 Cube 数据、扩展属性示例和 10,000 属性压力场景。

## 在宿主应用中使用

```xml
<Window xmlns:editor="clr-namespace:BlenderProperties.Wpf;assembly=PropertyEditor.Wpf">
  <editor:PropertyEditor Source="{Binding CurrentPropertySource}" />
</Window>
```

宿主可以使用 `ObjectPropertySource` 适配普通 CLR 对象，也可以直接构建 `PropertySource` 并添加动态 `PropertyDefinition`。通过 `PropertyLayoutAttribute` 设置分组、顺序、单位、精度和编辑器键：

```csharp
[PropertyLayout("Transform", 0, Unit = "m", Step = 0.1, Precision = 3)]
public double Length { get; set; }
```

自定义编辑器通过 `PropertyEditorRegistry.Register` 注册。编辑器工厂接收 `PropertyEditContext`，通过 `Context.Commit(value)` 提交值；可在 `PropertyEditor.Wpf` 外部程序集实现并引用 Core/Wpf。

```csharp
Editor.Registry.Register(new EditorFactory(
    "range", p => p.ValueType == typeof(MyRange),
    context => new MyRangeEditor(context), priority: 100));
```

## 当前行为

- 主列表把分组标题、属性行和向量分量展平为一维集合，并配置 `VirtualizingStackPanel` + Recycling + Pixel scrolling。
- 编辑器在行容器卸载时解绑事件；编辑中的文本在离开视口时取消，避免回收容器把输入带到另一属性。
- 支持 Ctrl+F 搜索、分组折叠、锁定/关键帧标记、右键重置/复制/粘贴、Ctrl+Z/Ctrl+Y 和自定义属性添加。
- Demo 的压力场景生成 10,000 个属性；右侧面板可通过滚动观察回收容器数量。

这是第一阶段可运行实现，视觉尺寸、动画状态和高 DPI 仍应按需求文档中的基准截图做逐项验收；性能目标也需要在目标硬件上实测后再冻结。
