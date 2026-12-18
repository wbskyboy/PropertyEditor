using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using BlenderProperties.Core;

namespace BlenderProperties.Wpf
{
    /// <summary>
    /// 编辑器工厂的统一接口。
    /// </summary>
    public interface IPropertyEditorFactory
    {
        string Key { get; }
        int Priority { get; }
        bool CanEdit(PropertyDefinition definition);
        FrameworkElement Create(PropertyEditContext context);
    }

    /// <summary>
    /// 为文件、对象引用等需要宿主参与选择的编辑器提供回调。
    /// </summary>
    public interface IPropertySelectionService
    {
        bool TrySelect(PropertyDefinition definition, out object value);
    }

    /// <summary>
    /// 编辑器实例使用的上下文，封装属性、宿主控件和历史记录。
    /// </summary>
    public sealed class PropertyEditContext
    {
        public PropertyDefinition Property { get; }
        public PropertyEditor Owner { get; }
        public EditHistory History => Owner.History;

        public PropertyEditContext(
            PropertyDefinition property,
            PropertyEditor owner)
        {
            Property = property;
            Owner = owner;
        }

        public bool Commit(object value)
        {
            return History.Set(Property, value);
        }
    }

    /// <summary>
    /// 使用委托快速创建自定义编辑器工厂。
    /// </summary>
    public sealed class EditorFactory : IPropertyEditorFactory
    {
        private readonly Func<PropertyDefinition, bool> matches;
        private readonly Func<PropertyEditContext, FrameworkElement> create;

        public string Key { get; }
        public int Priority { get; }

        public EditorFactory(
            string key,
            Func<PropertyDefinition, bool> matches,
            Func<PropertyEditContext, FrameworkElement> create,
            int priority = 0)
        {
            Key = key;
            this.matches = matches;
            this.create = create;
            Priority = priority;
        }

        public bool CanEdit(PropertyDefinition definition)
        {
            return matches(definition);
        }

        public FrameworkElement Create(PropertyEditContext context)
        {
            return create(context);
        }
    }

    /// <summary>
    /// 根据属性类型或显式键选择具体编辑器。
    /// </summary>
    public sealed class PropertyEditorRegistry
    {
        private readonly List<IPropertyEditorFactory> factories =
            new List<IPropertyEditorFactory>();

        public event EventHandler Changed;

        public void Register(IPropertyEditorFactory factory)
        {
            if (factory == null)
            {
                throw new ArgumentNullException(nameof(factory));
            }

            factories.RemoveAll(
                item => item.Key == factory.Key
                    && item.Priority == factory.Priority);
            factories.Add(factory);
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public FrameworkElement Create(PropertyEditContext context)
        {
            var property = context.Property;
            var explicitFactory = factories
                .Where(factory =>
                    !string.IsNullOrEmpty(property.EditorKey)
                    && factory.Key == property.EditorKey)
                .OrderByDescending(factory => factory.Priority)
                .FirstOrDefault();

            var matchingFactory = explicitFactory
                ?? factories
                    .Where(factory => factory.CanEdit(property))
                    .OrderByDescending(factory => factory.Priority)
                    .FirstOrDefault();

            try
            {
                return matchingFactory?.Create(context)
                    ?? new TextEditor(context, true);
            }
            catch (Exception ex)
            {
                property.SetError("编辑器加载失败：" + ex.Message);
                return new TextEditor(context, true);
            }
        }

        /// <summary>
        /// 创建内置编辑器注册表，覆盖常用的属性类型。
        /// </summary>
        public static PropertyEditorRegistry CreateDefault()
        {
            var registry = new PropertyEditorRegistry();
            registry.Register(new EditorFactory(
                "number",
                property => NumericCodec.IsNumeric(property.ValueType),
                context => new NumericEditor(context),
                10));
            registry.Register(new EditorFactory(
                "boolean",
                property => property.ValueType == typeof(bool),
                context => new BooleanEditor(context),
                10));
            registry.Register(new EditorFactory(
                "enum",
                property => property.ValueType.IsEnum || property.Choices != null,
                context => new ChoiceEditor(context),
                10));
            registry.Register(new EditorFactory(
                "color",
                property => property.ValueType == typeof(ColorValue),
                context => new ColorEditor(context),
                10));
            registry.Register(new EditorFactory(
                "text",
                property => property.ValueType == typeof(string),
                context => new TextEditor(context),
                0));
            registry.Register(new EditorFactory(
                "file",
                property => false,
                context => new ReferenceEditor(context)));
            registry.Register(new EditorFactory(
                "directory",
                property => false,
                context => new ReferenceEditor(context)));
            registry.Register(new EditorFactory(
                "reference",
                property => false,
                context => new ReferenceEditor(context)));
            return registry;
        }
    }

    /// <summary>
    /// 编辑器控件基类，负责订阅属性变化并在回收时解绑。
    /// </summary>
    public abstract class EditorElement : Grid, IDisposable
    {
        protected readonly PropertyEditContext Context;
        protected PropertyDefinition Property => Context.Property;

        private bool disposed;

        protected EditorElement(PropertyEditContext context)
        {
            Context = context;
            Property.PropertyChanged += PropertyChanged;

            SetValue(
                System.Windows.Automation.AutomationProperties.NameProperty,
                Property.Label);
            MinHeight = 19;
            VerticalAlignment = VerticalAlignment.Stretch;
        }

        private void PropertyChanged(
            object sender,
            PropertyChangedEventArgs e)
        {
            if (Dispatcher.CheckAccess())
            {
                Refresh();
            }
            else
            {
                Dispatcher.BeginInvoke(
                    new Action(() =>
                    {
                        if (!disposed)
                        {
                            Refresh();
                        }
                    }));
            }
        }

        protected abstract void Refresh();

        public virtual void Dispose()
        {
            disposed = true;
            Property.PropertyChanged -= PropertyChanged;

            // 虚拟化容器离开视口时，避免遗留未提交的编辑事务。
            if (Context.History.EditingProperty == Property)
            {
                Context.History.Cancel();
            }
        }

        protected Style StyleFor(string key)
        {
            return (Style)Context.Owner.FindResource(key);
        }
    }
}
