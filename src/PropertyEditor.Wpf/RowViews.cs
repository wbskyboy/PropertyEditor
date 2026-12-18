using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using BlenderProperties.Core;

namespace BlenderProperties.Wpf
{
    /// <summary>
    /// 绘制可折叠分组标题，并处理展开/收起操作。
    /// </summary>
    public sealed class GroupRowView : Button
    {
        public GroupRowView()
        {
            Height = 24;
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            VerticalContentAlignment = VerticalAlignment.Center;
            Padding = new Thickness(7, 0, 7, 0);

            Loaded += (sender, args) => Render();
            DataContextChanged += (sender, args) =>
            {
                if (IsLoaded)
                {
                    Render();
                }
            };
            Click += (sender, args) =>
            {
                var row = DataContext as GroupRow;
                row?.Owner.ToggleGroup(row);
            };
        }

        private void Render()
        {
            var row = DataContext as GroupRow;
            if (row == null)
            {
                return;
            }

            Style = (Style)row.Owner.FindResource("FlatButton");
            Background = row.Depth == 0
                ? (Brush)row.Owner.FindResource("SectionBrush")
                : (Brush)row.Owner.FindResource("SurfaceBrush");

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(13 + row.Depth * 12)
            });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(12)
            });

            var triangle = new Path
            {
                Data = Geometry.Parse(
                    row.Expanded
                        ? "M0,0 L6,0 3,5 Z"
                        : "M0,0 L0,6 5,3 Z"),
                Fill = (Brush)row.Owner.FindResource("DimTextBrush"),
                Width = 6,
                Height = 6,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            grid.Children.Add(triangle);

            var title = new TextBlock
            {
                Text = row.Title,
                FontSize = 12,
                Foreground = (Brush)row.Owner.FindResource("TextBrush"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(title, 1);
            grid.Children.Add(title);

            if (row.Depth == 0)
            {
                var dots = new Path
                {
                    Data = Geometry.Parse(
                        "M0,0 L1,0 M3,0 L4,0 M6,0 L7,0 "
                        + "M0,3 L1,3 M3,3 L4,3 M6,3 L7,3"),
                    Stroke = (Brush)row.Owner.FindResource("DimTextBrush"),
                    StrokeThickness = 1,
                    VerticalAlignment = VerticalAlignment.Center,
                    Width = 9,
                    Height = 5
                };
                Grid.SetColumn(dots, 2);
                grid.Children.Add(dots);
            }

            Content = grid;
            ToolTip = row.Title;
            System.Windows.Automation.AutomationProperties.SetName(
                this,
                row.Title + (row.Expanded ? " expanded" : " collapsed"));
        }
    }

    /// <summary>
    /// 将属性模型绑定到编辑器控件，并管理回收容器的事件解绑。
    /// </summary>
    public sealed class PropertyRowView : Grid
    {
        private PropertyRow row;
        private FrameworkElement editor;
        private TextBlock label;
        private Button lockButton;
        private Button keyButton;

        public PropertyRowView()
        {
            Margin = new Thickness(8, 0, 8, 1);
            MinHeight = 19;

            Loaded += (sender, args) => Bind();
            Unloaded += (sender, args) => Unbind();
            DataContextChanged += (sender, args) =>
            {
                if (IsLoaded)
                {
                    Bind();
                }
            };
            MouseRightButtonUp += ShowMenu;
        }

        private void Bind()
        {
            Unbind();
            row = DataContext as PropertyRow;
            if (row == null)
            {
                return;
            }

            var property = row.Definition;
            ColumnDefinitions.Clear();
            Children.Clear();
            ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(row.Owner.LabelColumnWidth)
            });
            ColumnDefinitions.Add(new ColumnDefinition());
            ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(property.SupportsLock ? 23 : 0)
            });
            ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(property.SupportsAnimation ? 15 : 0)
            });

            label = new TextBlock
            {
                Text = property.Label,
                FontSize = 11,
                Foreground = (Brush)row.Owner.FindResource("TextBrush"),
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = property.Description ?? property.Label
            };
            Children.Add(label);

            editor = row.Owner.Registry.Create(
                new PropertyEditContext(property, row.Owner));
            SetColumn(editor, 1);
            Children.Add(editor);

            lockButton = new Button
            {
                Style = (Style)row.Owner.FindResource("FlatButton"),
                Padding = new Thickness(3, 0, 1, 0),
                ToolTip = "Lock / unlock"
            };
            SetColumn(lockButton, 2);
            Children.Add(lockButton);
            lockButton.Click += (sender, args) =>
                property.IsLocked = !property.IsLocked;

            keyButton = new Button
            {
                Style = (Style)row.Owner.FindResource("FlatButton"),
                Padding = new Thickness(2, 0, 0, 0),
                ToolTip = "Toggle keyframe marker"
            };
            SetColumn(keyButton, 3);
            Children.Add(keyButton);
            keyButton.Click += (sender, args) =>
                property.HasKeyframe = !property.HasKeyframe;

            property.PropertyChanged += Changed;
            UpdateStatus();
        }

        private void Changed(object sender, PropertyChangedEventArgs e)
        {
            if (Dispatcher.CheckAccess())
            {
                UpdateStatus();
            }
            else
            {
                Dispatcher.BeginInvoke(
                    new Action(() =>
                    {
                        if (row != null)
                        {
                            UpdateStatus();
                        }
                    }));
            }
        }

        private void UpdateStatus()
        {
            var property = row.Definition;
            label.Opacity = property.IsEnabled ? 1 : 0.45;

            var brush = (Brush)row.Owner.FindResource(
                property.IsLocked ? "AccentBrush" : "DimTextBrush");
            lockButton.Content = new Path
            {
                Data = Geometry.Parse(
                    property.IsLocked
                        ? "M1,6 L10,6 10,12 1,12 Z "
                          + "M3,6 L3,3 C3,0 8,0 8,3 L8,6"
                        : "M1,6 L10,6 10,12 1,12 Z "
                          + "M3,6 L3,3 C3,0 8,0 8,3"),
                Stroke = brush,
                StrokeThickness = 0.85,
                Width = 12,
                Height = 12,
                Stretch = Stretch.Uniform
            };

            keyButton.Content = property.HasKeyframe
                ? (FrameworkElement)new Path
                {
                    Data = Geometry.Parse("M4,0 L8,4 4,8 0,4 Z"),
                    Fill = (Brush)row.Owner.FindResource("AccentBrush"),
                    Width = 7,
                    Height = 7,
                    Stretch = Stretch.Uniform
                }
                : new Ellipse
                {
                    Fill = (Brush)row.Owner.FindResource("TextBrush"),
                    Width = 3,
                    Height = 3
                };
        }

        private void Unbind()
        {
            if (row != null)
            {
                row.Definition.PropertyChanged -= Changed;
            }

            (editor as IDisposable)?.Dispose();
            editor = null;
            row = null;
            Children.Clear();
        }

        private void ShowMenu(object sender, MouseButtonEventArgs e)
        {
            if (row == null)
            {
                return;
            }

            var property = row.Definition;
            var owner = row.Owner;
            var menu = new ContextMenu();

            owner.AddMenu(
                menu,
                "Reset to default",
                () => owner.History.Set(property, property.DefaultValue),
                property.CanEdit);
            owner.AddMenu(
                menu,
                "Copy value",
                () => Clipboard.SetText(
                    Convert.ToString(
                        property.Value,
                        CultureInfo.CurrentCulture) ?? ""));
            owner.AddMenu(
                menu,
                "Paste value",
                () =>
                {
                    var text = Clipboard.GetText();
                    if (NumericCodec.IsNumeric(property.ValueType))
                    {
                        object value;
                        string error;
                        if (NumericCodec.TryParse(
                            text,
                            property.ValueType,
                            property.Numeric,
                            out value,
                            out error))
                        {
                            owner.History.Set(property, value);
                        }
                        else
                        {
                            property.SetError(error);
                        }
                    }
                    else if (property.ValueType == typeof(string))
                    {
                        owner.History.Set(property, text);
                    }
                },
                property.CanEdit
                    && (NumericCodec.IsNumeric(property.ValueType)
                        || property.ValueType == typeof(string)));

            if (property.SupportsLock)
            {
                owner.AddMenu(
                    menu,
                    property.IsLocked ? "Unlock" : "Lock",
                    () => property.IsLocked = !property.IsLocked);
            }

            if (property.SupportsAnimation)
            {
                owner.AddMenu(
                    menu,
                    "Toggle keyframe marker",
                    () => property.HasKeyframe = !property.HasKeyframe);
            }

            if (property.IsUserDefined)
            {
                owner.AddMenu(
                    menu,
                    "Remove custom property",
                    () => owner.ActiveSource.Properties.Remove(property));
            }

            menu.PlacementTarget = this;
            menu.IsOpen = true;
            e.Handled = true;
        }
    }
}
