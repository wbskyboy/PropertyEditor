using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using BlenderProperties.Core;
using BlenderProperties.Wpf;

namespace PropertyEditor.Demo
{
    /// <summary>
    /// Demo 主窗口，提供普通对象和大规模属性两种演示场景。
    /// </summary>
    public partial class MainWindow : Window
    {
        private CubeModel cube;
        private PropertySource source;

        public MainWindow()
        {
            InitializeComponent();

            cube = new CubeModel();
            LoadCube();

            Editor.AddPropertyRequested += AddProperty;
            Editor.ObjectSelectionRequested += (sender, args) =>
                MessageBox.Show(
                    "Object selection is supplied by the host application.",
                    "Property Editor",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
        }

        /// <summary>
        /// 加载带有分类、分组和常见编辑器类型的 Cube 示例。
        /// </summary>
        private void LoadCube()
        {
            source?.Dispose();
            source = new ObjectPropertySource(cube, "Cube");

            source.Categories.Add(new CategoryDefinition
            {
                Id = "object",
                Label = "Object",
                IconGeometry = "M3,1 L10,1 10,10 3,10 Z M1,3 L1,12 8,12",
                IconColor = "#B7B7B7"
            });
            source.Categories.Add(new CategoryDefinition
            {
                Id = "modifiers",
                Label = "Modifiers",
                IconGeometry = "M7,0 L12,5 7,10 2,5 Z",
                IconColor = "#6D9FE5"
            });
            source.Categories.Add(new CategoryDefinition
            {
                Id = "material",
                Label = "Material",
                IconGeometry =
                    "M6,0 C10,0 12,4 12,7 C12,11 8,13 5,10 "
                    + "C1,8 1,3 6,0 Z",
                IconColor = "#D57FAD"
            });
            source.Categories.Add(new CategoryDefinition
            {
                Id = "custom",
                Label = "Custom",
                IconGeometry =
                    "M2,2 L10,2 10,10 2,10 Z M6,0 L6,12 M0,6 L12,6",
                IconColor = "#72C6A1"
            });

            AddGroup("Transform", "Transform", true, 0);
            AddGroup("Delta Transform", "Delta Transform", false, 1);
            AddGroup("Relations", "Relations", false, 2);
            AddGroup("Collections", "Collections", false, 3);
            AddGroup("Instancing", "Instancing", false, 4);
            AddGroup("Motion Paths", "Motion Paths", false, 5);
            AddGroup("Visibility", "Visibility", false, 6);
            AddGroup("Viewport Display", "Viewport Display", false, 7);
            AddGroup("Custom Properties", "Custom Properties", true, 8);

            var mode = source.Properties.FirstOrDefault(
                property => property.Id == nameof(CubeModel.RotationMode));
            if (mode != null)
            {
                mode.Choices = new List<object>
                {
                    "XYZ Euler",
                    "Quaternion",
                    "Axis Angle"
                };
            }

            Editor.Source = source;
            Editor.SelectCategory("object");
            Status.Text = "Cube loaded · realized rows will appear after layout";
        }

        private void AddGroup(
            string path,
            string title,
            bool initiallyExpanded,
            int order)
        {
            source.Groups.Add(new GroupDefinition
            {
                Category = "object",
                Path = path,
                Title = title,
                InitiallyExpanded = initiallyExpanded,
                Order = order
            });
        }

        private void CubeClicked(object sender, RoutedEventArgs e)
        {
            if (Editor.IsPinned)
            {
                Editor.SetPinned(false);
            }

            LoadCube();
        }

        /// <summary>
        /// 创建 10,000 个属性，用于观察列表投影和容器回收效果。
        /// </summary>
        private void HeavyClicked(object sender, RoutedEventArgs e)
        {
            var watch = Stopwatch.StartNew();
            var heavy = new PropertySource(
                "heavy",
                "Performance Test · 10,000 properties");

            heavy.Categories.Add(new CategoryDefinition
            {
                Id = "object",
                Label = "Object",
                IconGeometry = "M3,1 L10,1 10,10 3,10 Z",
                IconColor = "#B7B7B7"
            });

            for (var i = 0; i < 200; i++)
            {
                var groupName = "Group " + (i + 1).ToString("D3");
                heavy.Groups.Add(new GroupDefinition
                {
                    Category = "object",
                    Path = groupName,
                    Title = groupName,
                    InitiallyExpanded = i == 0,
                    Order = i,
                });
            }

            for (var i = 0; i < 10000; i++)
            {
                var group = "Group " + (i / 50 + 1).ToString("D3");
                PropertyDefinition property;

                if (i % 7 == 0)
                {
                    property = PropertyDefinition.Local(
                        "stress." + i,
                        "Value " + i,
                        (double)(i % 100));
                    property.Numeric = new NumericOptions
                    {
                        Minimum = 0,
                        Maximum = 100,
                        Step = 0.1m,
                        Precision = 2
                    };
                }
                else
                {
                    property = PropertyDefinition.Local(
                        "stress." + i,
                        "Value " + i,
                        "Item " + i);
                }

                property.Category = "object";
                property.GroupPath = group;
                property.Order = i;
                heavy.Properties.Add(property);
            }

            heavy.RebuildDependencies();
            Editor.Source = heavy;
            Editor.SelectCategory("object");
            watch.Stop();

            Status.Text =
                "10,000 properties loaded in "
                + watch.ElapsedMilliseconds
                + " ms · measuring visible containers…";

            Dispatcher.BeginInvoke(
                new Action(() =>
                    Status.Text =
                        "10,000 properties loaded in "
                        + watch.ElapsedMilliseconds
                        + " ms · realized containers: "
                        + Editor.RealizedContainerCount),
                System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private void AddProperty(object sender, EventArgs e)
        {
            if (Editor.ActiveSource == null)
            {
                return;
            }

            var number = Editor.ActiveSource.Properties.Count(p => p.IsUserDefined) + 1;
            var property = PropertyDefinition.Local(
                "custom.user." + number,
                "Custom " + number,
                "Value");

            property.GroupPath = "Custom Properties";
            property.Category = Editor.SelectedCategory;
            property.IsUserDefined = true;
            property.Description = "A user-defined property";

            Editor.ActiveSource.Properties.Add(property);
            Editor.RefreshStructure();
            Status.Text = "Added " + property.Label;
        }
    }
}
