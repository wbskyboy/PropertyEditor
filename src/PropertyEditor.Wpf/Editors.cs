using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using BlenderProperties.Core;

namespace BlenderProperties.Wpf
{
    /// <summary>
    /// 支持鼠标横向拖动、键盘微调和文本输入的数值编辑器。
    /// </summary>
    public sealed class NumericEditor : EditorElement
    {
        private readonly Border surface;
        private readonly TextBlock display;
        private readonly TextBox input;
        private Point origin;
        private object original;
        private bool pressed, dragging, editing, finishing;
        public NumericEditor(PropertyEditContext context) : base(context)
        {
            Focusable = true;
            surface = new Border { CornerRadius = new CornerRadius(1), Background = (Brush)context.Owner.FindResource("FieldBrush"), BorderThickness = new Thickness(1), BorderBrush = Brushes.Transparent };
            display = new TextBlock { FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)context.Owner.FindResource("TextBrush") };
            input = new TextBox { Style = StyleFor("FieldTextBox"), Visibility = Visibility.Collapsed, TextAlignment = TextAlignment.Center };
            surface.Child = display; Children.Add(surface); Children.Add(input);
            MouseLeftButtonDown += Down; MouseMove += Move; MouseLeftButtonUp += Up;
            LostMouseCapture += (s, e) => { if (pressed) { pressed = dragging = false; Context.History.Cancel(); } };
            PreviewKeyDown += OnKeyDown;
            input.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) { FinishText(false); e.Handled = true; }
                else if (e.Key == Key.Escape) { FinishText(true); e.Handled = true; }
            };
            input.LostKeyboardFocus += (s, e) => { if (editing && !finishing) FinishText(false); };
            Refresh();
        }
        protected override void Refresh()
        {
            display.Text = NumericCodec.Format(Property.Value, Property.Numeric);
            Opacity = Property.IsEnabled ? 1 : 0.45;
            surface.BorderBrush = string.IsNullOrEmpty(Property.Error) ? Brushes.Transparent : (Brush)Context.Owner.FindResource("ErrorBrush");
            ToolTip = Property.Error ?? Property.Description;
            Cursor = Property.CanEdit ? Cursors.SizeWE : Cursors.Arrow;
        }
        private void Down(object sender, MouseButtonEventArgs e)
        {
            if (!Property.CanEdit || editing) return;
            Focus(); pressed = true; dragging = false; origin = e.GetPosition(this); original = Property.Value;
            CaptureMouse(); e.Handled = true;
        }
        private void Move(object sender, MouseEventArgs e)
        {
            if (!pressed || !Property.CanEdit) return;
            var distance = e.GetPosition(this).X - origin.X;
            if (!dragging && Math.Abs(distance) < 3) return;
            if (!dragging) { dragging = true; Context.History.Begin(Property); }
            // Shift 用于细调，Ctrl 用于把结果吸附到整数步长。
            var scale = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 0.1m : 1m;
            var delta = (decimal)distance * Property.Numeric.Step * scale;
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 && Property.Numeric.Step != 0)
                delta = decimal.Round(delta / Property.Numeric.Step, 0) * Property.Numeric.Step;
            try { Context.History.Preview(Property, NumericCodec.Offset(original, Property.ValueType, delta, Property.Numeric)); }
            catch (Exception ex) { Property.SetError(ex.Message); }
        }
        private void Up(object sender, MouseButtonEventArgs e)
        {
            if (!pressed) return;
            var wasDragging = dragging; pressed = dragging = false; ReleaseMouseCapture();
            if (wasDragging) Context.History.Commit(); else BeginText();
            e.Handled = true;
        }
        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (editing) return;
            if (e.Key == Key.Escape && dragging)
            { pressed = dragging = false; ReleaseMouseCapture(); Context.History.Cancel(); e.Handled = true; }
            else if ((e.Key == Key.Enter || e.Key == Key.F2) && Property.CanEdit) { BeginText(); e.Handled = true; }
            else if ((e.Key == Key.Left || e.Key == Key.Right) && Property.CanEdit)
            {
                try { Context.Commit(NumericCodec.Offset(Property.Value, Property.ValueType, Property.Numeric.Step * (e.Key == Key.Left ? -1 : 1), Property.Numeric)); }
                catch (Exception ex) { Property.SetError(ex.Message); }
                e.Handled = true;
            }
        }
        private void BeginText()
        {
            if (editing || !Property.CanEdit) return;
            editing = true; input.Text = Convert.ToString(Property.Value, CultureInfo.CurrentCulture);
            input.Visibility = Visibility.Visible; surface.Visibility = Visibility.Collapsed; input.Focus(); input.SelectAll();
        }
        private void FinishText(bool cancel)
        {
            if (!editing || finishing) return;
            finishing = true;
            if (!cancel)
            {
                object value; string error;
                if (!NumericCodec.TryParse(input.Text, Property.ValueType, Property.Numeric, out value, out error) || !Context.Commit(value))
                {
                    if (error != null) Property.SetError(error);
                    input.ToolTip = Property.Error; finishing = false; return;
                }
            }
            else Property.SetError(null);
            editing = false; input.Visibility = Visibility.Collapsed; surface.Visibility = Visibility.Visible;
            finishing = false; Refresh();
        }
        public override void Dispose()
        {
            // 滚动离开时取消未提交的文本，避免虚拟化容器复用旧输入。
            pressed = dragging = false; if (IsMouseCaptured) ReleaseMouseCapture();
            editing = false; base.Dispose();
        }
    }

    /// <summary>
    /// 普通文本属性编辑器，同时承担只读回退编辑器的显示职责。
    /// </summary>
    public sealed class TextEditor : EditorElement
    {
        private readonly TextBox input;
        private bool dirty, refreshing;
        private readonly bool fallback;
        public TextEditor(PropertyEditContext context, bool fallback = false) : base(context)
        {
            this.fallback = fallback;
            input = new TextBox { Style = StyleFor("FieldTextBox") };
            Children.Add(input);
            input.TextChanged += (s, e) => { if (!refreshing) dirty = true; };
            input.LostKeyboardFocus += (s, e) => Commit();
            input.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) { Commit(); e.Handled = true; }
                else if (e.Key == Key.Escape) { dirty = false; Refresh(); input.SelectAll(); e.Handled = true; }
            };
            Refresh();
        }
        private void Commit()
        {
            if (dirty && !fallback && Property.CanEdit && Context.Commit(input.Text)) dirty = false;
            Refresh();
        }
        protected override void Refresh()
        {
            refreshing = true;
            if (!dirty) input.Text = Property.Value?.ToString() ?? "";
            input.IsReadOnly = fallback || !Property.CanEdit;
            input.BorderBrush = string.IsNullOrEmpty(Property.Error) ? Brushes.Transparent : (Brush)Context.Owner.FindResource("ErrorBrush");
            input.ToolTip = Property.Error ?? Property.Description;
            Opacity = Property.IsEnabled ? 1 : 0.45; refreshing = false;
        }
    }

    /// <summary>
    /// 布尔值复选框编辑器。
    /// </summary>
    public sealed class BooleanEditor : EditorElement
    {
        private readonly CheckBox checkbox;
        private bool refreshing;
        public BooleanEditor(PropertyEditContext context) : base(context)
        {
            checkbox = new CheckBox { Style = StyleFor("BlenderCheckBox"), Margin = new Thickness(4, 0, 0, 0) };
            Children.Add(checkbox);
            checkbox.Checked += Changed; checkbox.Unchecked += Changed; Refresh();
        }
        private void Changed(object sender, RoutedEventArgs e) { if (!refreshing) Context.Commit(checkbox.IsChecked == true); }
        protected override void Refresh()
        { refreshing = true; checkbox.IsChecked = Equals(Property.Value, true); checkbox.IsEnabled = Property.CanEdit; ToolTip = Property.Error ?? Property.Description; refreshing = false; }
    }

    /// <summary>
    /// 枚举或候选值列表编辑器。
    /// </summary>
    public sealed class ChoiceEditor : EditorElement
    {
        private readonly Button button;
        private readonly TextBlock label;
        private readonly Popup popup;
        private readonly ListBox options;
        public ChoiceEditor(PropertyEditContext context) : base(context)
        {
            button = new Button { Style = StyleFor("FlatButton"), Background = new SolidColorBrush(Color.FromRgb(45, 45, 45)), Focusable = true, Padding = new Thickness(7, 0, 3, 0) };
            var panel = new DockPanel();
            var arrow = new TextBlock { Text = "⌄", Foreground = Brushes.LightGray, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(arrow, Dock.Right); panel.Children.Add(arrow);
            label = new TextBlock { FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.LightGray, TextTrimming = TextTrimming.CharacterEllipsis };
            panel.Children.Add(label); button.Content = panel; Children.Add(button);
            options = new ListBox { Background = new SolidColorBrush(Color.FromRgb(42, 42, 42)), Foreground = Brushes.LightGray, BorderThickness = new Thickness(0), FontSize = 11, MaxHeight = 280, MinWidth = 140 };
            var optionStyle = new Style(typeof(ListBoxItem));
            optionStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 5, 8, 5)));
            var border = new FrameworkElementFactory(typeof(Border)); border.SetValue(Border.PaddingProperty, new Thickness(8, 5, 8, 5)); border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            var template = new ControlTemplate(typeof(ListBoxItem)) { VisualTree = border };
            var selected = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Color.FromRgb(89, 89, 89))));
            // 通过模板绑定把选中状态的背景传递给内部 Border。
            border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            template.Triggers.Add(selected); optionStyle.Setters.Add(new Setter(Control.TemplateProperty, template)); options.ItemContainerStyle = optionStyle;
            popup = new Popup { Child = new Border { Child = options, Padding = new Thickness(3), Background = new SolidColorBrush(Color.FromRgb(42, 42, 42)), BorderBrush = Brushes.Black, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3) }, PlacementTarget = button, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true };
            button.Click += (s, e) =>
            {
                if (Property.Choices != null) options.ItemsSource = Property.Choices;
                else if (Property.ValueType.IsEnum) options.ItemsSource = Enum.GetValues(Property.ValueType).Cast<object>().ToList();
                else options.ItemsSource = new List<object>();
                options.SelectedItem = Property.Value; popup.IsOpen = !popup.IsOpen;
            };
            options.PreviewMouseLeftButtonUp += (s, e) => Select();
            options.PreviewKeyDown += (s, e) => { if (e.Key == Key.Enter) { Select(); e.Handled = true; } if (e.Key == Key.Escape) popup.IsOpen = false; };
            Refresh();
        }
        private void Select() { if (options.SelectedItem != null) Context.Commit(options.SelectedItem); popup.IsOpen = false; }
        protected override void Refresh() { label.Text = Property.Value?.ToString() ?? "None"; button.IsEnabled = Property.CanEdit; ToolTip = Property.Error ?? Property.Description; }
        public override void Dispose() { popup.IsOpen = false; base.Dispose(); }
    }

    /// <summary>
    /// 颜色色板和十六进制输入编辑器。
    /// </summary>
    public sealed class ColorEditor : EditorElement
    {
        private readonly Button swatch;
        private readonly Popup popup;
        private readonly TextBox hex;
        public ColorEditor(PropertyEditContext context) : base(context)
        {
            swatch = new Button { Style = StyleFor("FlatButton"), Focusable = true, BorderThickness = new Thickness(1) }; Children.Add(swatch);
            var body = new StackPanel { Margin = new Thickness(9), Width = 205 };
            body.Children.Add(new TextBlock { Text = "sRGB · #RRGGBBAA", Foreground = Brushes.LightGray, Margin = new Thickness(0, 0, 0, 8) });
            hex = new TextBox { Style = StyleFor("FieldTextBox"), Height = 24 }; body.Children.Add(hex);
            var palette = new WrapPanel { Margin = new Thickness(0, 8, 0, 6) };
            foreach (var color in new[] { "#E69645", "#D5526B", "#67A6D8", "#38B58A", "#F5F5F5", "#000000", "#A584C4", "#E4C06D" })
            {
                ColorValue value; ColorValue.TryParse(color, out value);
                var choice = new Button { Width = 24, Height = 24, Margin = new Thickness(0, 0, 2, 2), Background = new SolidColorBrush(Color.FromRgb(value.R, value.G, value.B)), Style = StyleFor("FlatButton") };
                var captured = value;
                choice.Click += (s, e) => { if (Context.Commit(captured)) popup.IsOpen = false; };
                palette.Children.Add(choice);
            }
            body.Children.Add(palette);
            var apply = new Button { Content = "Apply", Style = StyleFor("FlatButton"), Height = 23, Background = Brushes.DimGray };
            apply.Click += (s, e) => Apply(); body.Children.Add(apply);
            hex.PreviewKeyDown += (s, e) => { if (e.Key == Key.Enter) Apply(); if (e.Key == Key.Escape) popup.IsOpen = false; };
            popup = new Popup { PlacementTarget = swatch, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, Child = new Border { Child = body, Background = new SolidColorBrush(Color.FromRgb(40, 40, 40)), CornerRadius = new CornerRadius(3), BorderBrush = Brushes.Black, BorderThickness = new Thickness(1) } };
            swatch.Click += (s, e) => { hex.Text = Property.Value.ToString(); popup.IsOpen = !popup.IsOpen; };
            Refresh();
        }
        private void Apply()
        {
            ColorValue value;
            if (!ColorValue.TryParse(hex.Text, out value)) { Property.SetError("使用 #RRGGBB 或 #RRGGBBAA 格式。"); hex.ToolTip = Property.Error; return; }
            if (Context.Commit(value)) popup.IsOpen = false;
        }
        protected override void Refresh()
        {
            var color = Property.Value is ColorValue ? (ColorValue)Property.Value : new ColorValue();
            swatch.Background = new SolidColorBrush(Color.FromArgb(color.A, color.R, color.G, color.B)); swatch.IsEnabled = Property.CanEdit; ToolTip = Property.Error ?? Property.Description;
        }
        public override void Dispose() { popup.IsOpen = false; base.Dispose(); }
    }

    /// <summary>
    /// 文件、目录或宿主对象引用编辑器。
    /// </summary>
    public sealed class ReferenceEditor : EditorElement
    {
        private readonly TextBox text;
        public ReferenceEditor(PropertyEditContext context) : base(context)
        {
            ColumnDefinitions.Add(new ColumnDefinition()); ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(21) });
            text = new TextBox { Style = StyleFor("FieldTextBox"), IsReadOnly = true }; Children.Add(text);
            var button = new Button { Style = StyleFor("FlatButton"), Content = "…", Focusable = true }; SetColumn(button, 1); Children.Add(button);
            button.Click += (s, e) => { object value; if (Context.Owner.SelectionService?.TrySelect(Property, out value) == true) Context.Commit(value); };
            Refresh();
        }
        protected override void Refresh() { text.Text = Property.Value?.ToString() ?? "None"; IsEnabled = Property.CanEdit; ToolTip = Property.Error ?? Property.Description; }
    }
}
