using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Windows.Media;
using BlenderProperties.Core;

namespace BlenderProperties.Wpf
{
    /// <summary>
    /// 属性列表中所有可见行的基类。
    /// </summary>
    public abstract class EditorRow
    {
        public string Id { get; protected set; }
    }

    /// <summary>
    /// 表示一个可折叠的属性分组行。
    /// </summary>
    public sealed class GroupRow : EditorRow
    {
        public string Title { get; }
        public int Depth { get; }
        public bool Expanded { get; }
        public PropertyEditor Owner { get; }

        public GroupRow(
            string id,
            string title,
            int depth,
            bool expanded,
            PropertyEditor owner)
        {
            Id = id;
            Title = title;
            Depth = depth;
            Expanded = expanded;
            Owner = owner;
        }
    }

    /// <summary>
    /// 表示一个属性编辑行。
    /// </summary>
    public sealed class PropertyRow : EditorRow
    {
        public PropertyDefinition Definition { get; }
        public PropertyEditor Owner { get; }

        public PropertyRow(
            PropertyDefinition definition,
            PropertyEditor owner)
        {
            Id = definition.Id;
            Definition = definition;
            Owner = owner;
        }
    }

    /// <summary>
    /// 左侧分类导航项，将 Core 中的图标字符串转换为 WPF 对象。
    /// </summary>
    public sealed class NavigationItem
    {
        private const string DefaultIcon = "M2,2 L12,2 12,12 2,12 Z";

        public string Id { get; }
        public string Label { get; }
        public Geometry Icon { get; }
        public Brush Color { get; }

        public NavigationItem(CategoryDefinition category)
        {
            Id = category.Id;
            Label = category.Label;

            try
            {
                Icon = Geometry.Parse(category.IconGeometry ?? DefaultIcon);
            }
            catch (FormatException)
            {
                Icon = Geometry.Parse(DefaultIcon);
            }

            try
            {
                Color = (Brush)new BrushConverter()
                    .ConvertFromString(category.IconColor);
            }
            catch (Exception)
            {
                Color = Brushes.LightGray;
            }

            if (Icon.CanFreeze)
            {
                Icon.Freeze();
            }

            if (Color.CanFreeze)
            {
                Color.Freeze();
            }
        }
    }

    /// <summary>
    /// 保存分类、分组展开状态和标签列宽度。
    /// </summary>
    [DataContract]
    public sealed class EditorPreferences
    {
        [DataMember]
        public string Category { get; set; } = "object";

        [DataMember]
        public List<string> CollapsedGroups { get; set; } =
            new List<string>();

        [DataMember]
        public List<string> ExpandedGroups { get; set; } =
            new List<string>();

        [DataMember]
        public double LabelWidth { get; set; } = 128;
    }
}
