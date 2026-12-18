using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using BlenderProperties.Core;

namespace BlenderProperties.Wpf
{
    /// <summary>
    /// Blender 风格的属性编辑器控件，负责分类导航、分组投影和虚拟化列表。
    /// </summary>
    public partial class PropertyEditor : UserControl
    {
        /// <summary>
        /// 用于把树形分组临时投影成一维列表的内部节点。
        /// </summary>
        private sealed class Node
        {
            public string Path;
            public string Title;
            public string Id;
            public int Order;
            public int Depth;
            public bool DefaultExpanded;
            public List<Node> Children = new List<Node>();
            public List<PropertyDefinition> Properties =
                new List<PropertyDefinition>();
        }

        public static readonly DependencyProperty SourceProperty =
            DependencyProperty.Register(
                nameof(Source),
                typeof(IPropertySource),
                typeof(PropertyEditor),
                new PropertyMetadata(null, SourceChanged));

        public static readonly DependencyProperty LabelColumnWidthProperty =
            DependencyProperty.Register(
                nameof(LabelColumnWidth),
                typeof(double),
                typeof(PropertyEditor),
                new PropertyMetadata(128.0, LayoutChanged));

        private IPropertySource activeSource;
        private bool rebuilding;
        private bool pinned;
        private bool pendingProjection;
        private PropertyEditorRegistry registry;

        // 保存不同数据源的界面状态，切换对象时可以恢复用户的展开习惯。
        private readonly Dictionary<string, bool> expanded =
            new Dictionary<string, bool>();

        private readonly Dictionary<string, EditorPreferences> sourcePreferences =
            new Dictionary<string, EditorPreferences>();

        private readonly DispatcherTimer searchTimer;

        public IPropertySource Source
        {
            get => (IPropertySource)GetValue(SourceProperty);
            set => SetValue(SourceProperty, value);
        }

        public IPropertySource ActiveSource => activeSource;

        public double LabelColumnWidth
        {
            get => (double)GetValue(LabelColumnWidthProperty);
            set => SetValue(
                LabelColumnWidthProperty,
                Math.Max(55, Math.Min(220, value)));
        }

        public EditHistory History { get; } = new EditHistory();
        public IPropertySelectionService SelectionService { get; set; }
        public bool IsPinned => pinned;

        public string SelectedCategory =>
            (Navigation.SelectedItem as NavigationItem)?.Id ?? "object";

        public ObservableCollection<EditorRow> Rows { get; private set; } =
            new ObservableCollection<EditorRow>();

        public event EventHandler ObjectSelectionRequested;
        public event EventHandler AddPropertyRequested;

        public PropertyEditorRegistry Registry
        {
            get => registry;
            set
            {
                if (registry != null)
                {
                    registry.Changed -= RegistryChanged;
                }

                registry = value ?? PropertyEditorRegistry.CreateDefault();
                registry.Changed += RegistryChanged;
                ScheduleProjection();
            }
        }

        public PropertyEditor()
        {
            InitializeComponent();
            Registry = PropertyEditorRegistry.CreateDefault();

            searchTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(120)
            };
            searchTimer.Tick += (sender, args) =>
            {
                searchTimer.Stop();
                RebuildProjection();
            };

            PreviewKeyDown += OnKey;
            Loaded += (sender, args) =>
            {
                if (activeSource != null)
                {
                    RebuildProjection();
                }
            };
            Unloaded += (sender, args) =>
            {
                searchTimer.Stop();
                History.Cancel();
            };

            RowsList.ItemsSource = Rows;
        }

        private static void SourceChanged(
            DependencyObject obj,
            DependencyPropertyChangedEventArgs args)
        {
            var owner = (PropertyEditor)obj;
            if (!owner.pinned)
            {
                owner.ApplySource((IPropertySource)args.NewValue);
            }
        }

        private static void LayoutChanged(
            DependencyObject obj,
            DependencyPropertyChangedEventArgs args)
        {
            ((PropertyEditor)obj).ScheduleProjection();
        }

        private void RegistryChanged(object sender, EventArgs e)
        {
            ScheduleProjection();
        }

        private void ApplySource(IPropertySource source)
        {
            if (activeSource != null)
            {
                sourcePreferences[activeSource.Identity] = ExportPreferences();
                activeSource.StructureChanged -= OnStructureChanged;
            }

            History.Clear();
            activeSource = source;
            expanded.Clear();
            rebuilding = true;

            Navigation.ItemsSource = source?.Categories
                .Select(category => new NavigationItem(category))
                .ToList();
            ObjectTitle.Text = source?.DisplayName ?? "No object";
            ObjectName.Text = source?.DisplayName ?? "No object";

            if (source != null)
            {
                source.StructureChanged += OnStructureChanged;

                EditorPreferences preferences;
                if (sourcePreferences.TryGetValue(
                    source.Identity,
                    out preferences))
                {
                    ApplyExpanded(preferences);
                    LabelColumnWidth = preferences.LabelWidth;
                    SelectCategory(preferences.Category);
                }
                else
                {
                    Navigation.SelectedItem = Navigation.Items
                        .Cast<NavigationItem>()
                        .FirstOrDefault(item => item.Id == "object")
                        ?? Navigation.Items
                            .Cast<NavigationItem>()
                            .FirstOrDefault();
                }
            }

            rebuilding = false;
            RebuildProjection();
        }

        private void OnStructureChanged(object sender, EventArgs e)
        {
            ScheduleProjection();
        }

        /// <summary>
        /// 把多个连续结构通知合并到 UI 空闲阶段，避免重复构建列表。
        /// </summary>
        private void ScheduleProjection()
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(ScheduleProjection));
                return;
            }

            if (pendingProjection || RowsList == null)
            {
                return;
            }

            pendingProjection = true;
            Dispatcher.BeginInvoke(
                DispatcherPriority.DataBind,
                new Action(() =>
                {
                    pendingProjection = false;
                    RebuildProjection();
                }));
        }

        public void RefreshStructure()
        {
            RebuildProjection();
        }

        /// <summary>
        /// 根据当前分类、搜索文本和折叠状态重建可见行集合。
        /// </summary>
        private void RebuildProjection()
        {
            if (RowsList == null || rebuilding)
            {
                return;
            }

            var source = activeSource;
            if (source == null)
            {
                Rows = new ObservableCollection<EditorRow>();
                RowsList.ItemsSource = Rows;
                return;
            }

            var concrete = source as PropertySource;
            concrete?.RebuildDependencies();

            var category = SelectedCategory;
            var root = new Node
            {
                Path = "",
                Depth = -1
            };
            var nodes = new Dictionary<string, Node>
            {
                [""] = root
            };

            Func<string, Node> getNode = null;
            getNode = path =>
            {
                Node found;
                if (nodes.TryGetValue(path ?? "", out found))
                {
                    return found;
                }

                var index = path.LastIndexOf('/');
                var parent = getNode(
                    index < 0 ? "" : path.Substring(0, index));
                var node = new Node
                {
                    Path = path,
                    Title = index < 0 ? path : path.Substring(index + 1),
                    Id = category + "/" + path,
                    Depth = parent.Depth + 1,
                    DefaultExpanded = true,
                    Order = 1000
                };

                nodes[path] = node;
                parent.Children.Add(node);
                return node;
            };

            foreach (var group in source.Groups.Where(
                item => item.Category == category))
            {
                var node = getNode(group.Path);
                node.Title = group.Title ?? node.Title;
                node.Order = group.Order;
                node.DefaultExpanded = group.InitiallyExpanded;
            }

            foreach (var property in source.Properties.Where(
                item => item.Category == category && item.IsVisible))
            {
                getNode(property.GroupPath ?? "").Properties.Add(property);
            }

            var result = new List<EditorRow>();
            var query = SearchBox.Text.Trim();
            var filtering = query.Length > 0;

            Func<PropertyDefinition, bool> matches = property =>
                !filtering
                || (property.Label + " "
                    + property.Id + " "
                    + property.GroupPath + " "
                    + property.Description).IndexOf(
                        query,
                        StringComparison.CurrentCultureIgnoreCase) >= 0;

            Func<Node, bool> hasMatches = null;
            hasMatches = node =>
                node.Properties.Any(matches)
                || node.Children.Any(hasMatches);

            Action<Node> append = null;
            append = node =>
            {
                if (filtering && !hasMatches(node))
                {
                    return;
                }

                if (node != root)
                {
                    bool isExpanded;
                    if (!expanded.TryGetValue(node.Id, out isExpanded))
                    {
                        isExpanded = node.DefaultExpanded;
                    }

                    result.Add(new GroupRow(
                        node.Id,
                        node.Title,
                        node.Depth,
                        filtering || isExpanded,
                        this));

                    if (!isExpanded && !filtering)
                    {
                        return;
                    }
                }

                foreach (var property in node.Properties
                    .Where(matches)
                    .OrderBy(item => item.Order))
                {
                    if (property.Components.Count == 0)
                    {
                        result.Add(new PropertyRow(property, this));
                    }
                    else
                    {
                        foreach (var child in property.Components)
                        {
                            if (child.IsVisible)
                            {
                                result.Add(new PropertyRow(child, this));
                            }
                        }
                    }
                }

                foreach (var child in node.Children
                    .OrderBy(item => item.Order)
                    .ThenBy(
                        item => item.Title,
                        StringComparer.CurrentCulture))
                {
                    append(child);
                }
            };

            append(root);

            // 用一次性替换集合减少大批量属性添加时的同步通知次数。
            var scroll = FindVisual<ScrollViewer>(RowsList);
            var offset = scroll?.VerticalOffset ?? 0;
            History.Cancel();
            Rows = new ObservableCollection<EditorRow>(result);
            RowsList.ItemsSource = Rows;

            Dispatcher.BeginInvoke(
                DispatcherPriority.Loaded,
                new Action(() => scroll?.ScrollToVerticalOffset(offset)));
        }

        public void ToggleGroup(GroupRow group)
        {
            expanded[group.Id] = !group.Expanded;
            RebuildProjection();
        }

        public void ExpandAll(bool expand)
        {
            if (activeSource == null)
            {
                return;
            }

            foreach (var group in activeSource.Groups.Where(
                item => item.Category == SelectedCategory))
            {
                expanded[group.Id] = expand;
            }

            foreach (var row in Rows.OfType<GroupRow>())
            {
                expanded[row.Id] = expand;
            }

            RebuildProjection();
        }

        public void SelectCategory(string id)
        {
            Navigation.SelectedItem = Navigation.Items
                .Cast<NavigationItem>()
                .FirstOrDefault(item => item.Id == id)
                ?? Navigation.Items
                    .Cast<NavigationItem>()
                    .FirstOrDefault();
        }

        public void SetSearch(string text)
        {
            SearchArea.Visibility = string.IsNullOrEmpty(text)
                ? Visibility.Collapsed
                : Visibility.Visible;
            SearchBox.Text = text ?? "";
            searchTimer.Stop();
            RebuildProjection();
        }

        public EditorPreferences ExportPreferences()
        {
            return new EditorPreferences
            {
                Category = SelectedCategory,
                LabelWidth = LabelColumnWidth,
                CollapsedGroups = expanded
                    .Where(item => !item.Value)
                    .Select(item => item.Key)
                    .ToList(),
                ExpandedGroups = expanded
                    .Where(item => item.Value)
                    .Select(item => item.Key)
                    .ToList()
            };
        }

        private void ApplyExpanded(EditorPreferences preferences)
        {
            expanded.Clear();

            foreach (var id in preferences.CollapsedGroups
                ?? new List<string>())
            {
                expanded[id] = false;
            }

            foreach (var id in preferences.ExpandedGroups
                ?? new List<string>())
            {
                expanded[id] = true;
            }
        }

        public void ImportPreferences(EditorPreferences preferences)
        {
            if (preferences == null)
            {
                return;
            }

            ApplyExpanded(preferences);
            LabelColumnWidth = preferences.LabelWidth;
            SelectCategory(preferences.Category);
            RebuildProjection();
        }

        public void SetPinned(bool value)
        {
            if (pinned == value)
            {
                return;
            }

            pinned = value;
            PinPath.Stroke = (Brush)FindResource(
                pinned ? "AccentBrush" : "DimTextBrush");

            if (!pinned && activeSource != Source)
            {
                ApplySource(Source);
            }
        }

        private void PinClicked(object sender, RoutedEventArgs e)
        {
            SetPinned(!pinned);
        }

        private void CategoryChanged(
            object sender,
            SelectionChangedEventArgs e)
        {
            if (!rebuilding)
            {
                RebuildProjection();
            }
        }

        private void SearchChanged(object sender, TextChangedEventArgs e)
        {
            if (searchTimer != null)
            {
                searchTimer.Stop();
                searchTimer.Start();
            }
        }

        private void CloseSearchClicked(
            object sender,
            RoutedEventArgs e)
        {
            SetSearch("");
        }

        private void ObjectSelectorClicked(
            object sender,
            RoutedEventArgs e)
        {
            ObjectSelectionRequested?.Invoke(this, EventArgs.Empty);
        }

        private void HeaderMenuClicked(object sender, RoutedEventArgs e)
        {
            var menu = new ContextMenu();
            AddMenu(
                menu,
                "Search properties   Ctrl+F",
                () =>
                {
                    SearchArea.Visibility = Visibility.Visible;
                    SearchBox.Focus();
                });
            AddMenu(menu, "Expand all", () => ExpandAll(true));
            AddMenu(menu, "Collapse all", () => ExpandAll(false));
            AddMenu(
                menu,
                "Add custom property…",
                () => AddPropertyRequested?.Invoke(
                    this,
                    EventArgs.Empty));

            menu.PlacementTarget = (UIElement)sender;
            menu.IsOpen = true;
        }

        internal void AddMenu(
            ContextMenu menu,
            string label,
            Action action,
            bool enabled = true)
        {
            menu.Style = (Style)FindResource(typeof(ContextMenu));
            var item = new MenuItem
            {
                Header = label,
                IsEnabled = enabled,
                Style = (Style)FindResource("MenuItemStyle")
            };
            item.Click += (sender, args) => action();
            menu.Items.Add(item);
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0)
            {
                return;
            }

            if (e.Key == Key.F)
            {
                SearchArea.Visibility = Visibility.Visible;
                SearchBox.Focus();
                SearchBox.SelectAll();
                e.Handled = true;
            }
            else if (e.Key == Key.Z)
            {
                History.Undo();
                e.Handled = true;
            }
            else if (e.Key == Key.Y)
            {
                History.Redo();
                e.Handled = true;
            }
        }

        public int RealizedContainerCount
        {
            get
            {
                var panel = FindVisual<VirtualizingStackPanel>(RowsList);
                return panel?.Children.Count ?? 0;
            }
        }

        public void ScrollToOffset(double offset)
        {
            FindVisual<ScrollViewer>(RowsList)
                ?.ScrollToVerticalOffset(offset);
        }

        /// <summary>
        /// 在视觉树中查找第一个指定类型的后代控件。
        /// </summary>
        public static T FindVisual<T>(DependencyObject parent)
            where T : DependencyObject
        {
            if (parent is T)
            {
                return (T)parent;
            }

            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = FindVisual<T>(
                    VisualTreeHelper.GetChild(parent, i));
                if (child != null)
                {
                    return child;
                }
            }

            return null;
        }

        public void Detach()
        {
            SetPinned(false);
            Source = null;
            History.Clear();
            searchTimer.Stop();
            sourcePreferences.Clear();
        }
    }
}
