using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;

namespace BlenderProperties.Core
{
    /// <summary>
    /// 定义左侧分类页签及其图标信息。
    /// </summary>
    public sealed class CategoryDefinition
    {
        public string Id { get; set; }
        public string Label { get; set; }
        public string IconGeometry { get; set; }
        public string IconColor { get; set; } = "#B8B8B8";
    }

    /// <summary>
    /// 定义属性分组在分类树中的路径和显示顺序。
    /// </summary>
    public sealed class GroupDefinition
    {
        public string Category { get; set; } = "object";
        public string Path { get; set; }
        public string Title { get; set; }
        public bool InitiallyExpanded { get; set; }
        public int Order { get; set; }
        public string Id => Category + "/" + Path;
    }

    /// <summary>
    /// 属性编辑器的数据源抽象。
    /// </summary>
    public interface IPropertySource : IDisposable
    {
        string Identity { get; }
        string DisplayName { get; }
        ObservableCollection<PropertyDefinition> Properties { get; }
        IList<CategoryDefinition> Categories { get; }
        IList<GroupDefinition> Groups { get; }
        event EventHandler StructureChanged;
    }

    /// <summary>
    /// 管理属性集合、属性依赖关系和属性变更订阅。
    /// </summary>
    public class PropertySource : IPropertySource
    {
        private readonly HashSet<PropertyDefinition> subscribed =
            new HashSet<PropertyDefinition>();

        private readonly Dictionary<string, List<PropertyDefinition>> dependencies =
            new Dictionary<string, List<PropertyDefinition>>();

        public string Identity { get; }
        public string DisplayName { get; set; }

        public ObservableCollection<PropertyDefinition> Properties { get; } =
            new ObservableCollection<PropertyDefinition>();

        public IList<CategoryDefinition> Categories { get; } =
            new List<CategoryDefinition>();

        public IList<GroupDefinition> Groups { get; } =
            new List<GroupDefinition>();

        public event EventHandler StructureChanged;

        public PropertySource(string identity, string displayName)
        {
            Identity = identity;
            DisplayName = displayName;
            Properties.CollectionChanged += CollectionChanged;
        }

        public void NotifyStructureChanged()
        {
            RebuildDependencies();
            StructureChanged?.Invoke(this, EventArgs.Empty);
        }

        private void CollectionChanged(
            object sender,
            NotifyCollectionChangedEventArgs e)
        {
            if (e.OldItems != null)
            {
                foreach (PropertyDefinition item in e.OldItems)
                {
                    Unsubscribe(item);
                }
            }

            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                foreach (var item in subscribed.ToArray())
                {
                    Unsubscribe(item);
                }
            }

            if (e.NewItems != null)
            {
                foreach (PropertyDefinition item in e.NewItems)
                {
                    Subscribe(item);
                }
            }

            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                foreach (var item in Properties)
                {
                    Subscribe(item);
                }
            }

            // 结构刷新由消费者统一调度，避免批量添加属性时反复重建依赖表。
            StructureChanged?.Invoke(this, EventArgs.Empty);
        }

        private void Subscribe(PropertyDefinition item)
        {
            if (subscribed.Add(item))
            {
                item.ValueChanged += ValueChanged;
                item.PropertyChanged += PropertyChanged;
            }
        }

        private void Unsubscribe(PropertyDefinition item)
        {
            if (subscribed.Remove(item))
            {
                item.ValueChanged -= ValueChanged;
                item.PropertyChanged -= PropertyChanged;
            }
        }

        /// <summary>
        /// 重建依赖索引，并计算每个属性当前的可见性和可编辑状态。
        /// </summary>
        public void RebuildDependencies()
        {
            dependencies.Clear();

            foreach (var item in Properties)
            {
                item.BuildVectorComponents();

                foreach (var id in item.DependsOn)
                {
                    List<PropertyDefinition> list;
                    if (!dependencies.TryGetValue(id, out list))
                    {
                        list = new List<PropertyDefinition>();
                        dependencies[id] = list;
                    }

                    list.Add(item);
                }

                item.EvaluateConditions();
            }
        }

        private void ValueChanged(object sender, EventArgs e)
        {
            List<PropertyDefinition> list;
            if (dependencies.TryGetValue(
                ((PropertyDefinition)sender).Id,
                out list))
            {
                foreach (var item in list)
                {
                    item.EvaluateConditions();
                }
            }
        }

        private void PropertyChanged(
            object sender,
            PropertyChangedEventArgs e)
        {
            var item = (PropertyDefinition)sender;

            if (e.PropertyName == nameof(PropertyDefinition.IsVisible))
            {
                StructureChanged?.Invoke(this, EventArgs.Empty);
            }

            if (e.PropertyName == nameof(PropertyDefinition.IsLocked))
            {
                item.EvaluateConditions();
            }
        }

        public virtual void Dispose()
        {
            Properties.CollectionChanged -= CollectionChanged;

            foreach (var item in subscribed.ToArray())
            {
                Unsubscribe(item);
            }

            dependencies.Clear();
        }
    }

    /// <summary>
    /// 用于从 CLR 属性生成编辑器布局元数据。
    /// </summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class PropertyLayoutAttribute : Attribute
    {
        public string Group { get; }
        public int Order { get; }
        public string Category { get; set; } = "object";
        public string Unit { get; set; } = "";
        public double Step { get; set; } = 0.1;
        public int Precision { get; set; } = 3;
        public bool TrimZeros { get; set; } = true;
        public string EditorKey { get; set; }
        public bool Decorate { get; set; }

        public PropertyLayoutAttribute(string group, int order = 0)
        {
            Group = group;
            Order = order;
        }
    }

    /// <summary>
    /// 将普通 CLR 对象适配为属性编辑器数据源。
    /// </summary>
    public sealed class ObjectPropertySource : PropertySource
    {
        private readonly object instance;
        private readonly INotifyPropertyChanged notifications;

        // 数据源通常在 UI 线程创建，外部线程的属性通知需要切回该上下文。
        private readonly System.Threading.SynchronizationContext context;
        private bool disposed;

        public ObjectPropertySource(
            object instance,
            string name = null)
            : base(
                Guid.NewGuid().ToString("N"),
                name ?? instance?.GetType().Name)
        {
            this.instance = instance
                ?? throw new ArgumentNullException(nameof(instance));
            context = System.Threading.SynchronizationContext.Current;

            foreach (PropertyDescriptor descriptor
                     in TypeDescriptor.GetProperties(instance))
            {
                if (!descriptor.IsBrowsable)
                {
                    continue;
                }

                var captured = descriptor;
                var layout = descriptor.Attributes[
                    typeof(PropertyLayoutAttribute)]
                    as PropertyLayoutAttribute;

                var property = new PropertyDefinition(
                    descriptor.Name,
                    descriptor.DisplayName,
                    descriptor.PropertyType,
                    new DelegateValueAccessor(
                        () => captured.GetValue(this.instance),
                        value => captured.SetValue(this.instance, value)))
                {
                    Description = descriptor.Description,
                    IsReadOnly = descriptor.IsReadOnly,
                    GroupPath = layout?.Group ?? descriptor.Category,
                    Category = layout?.Category ?? "object",
                    Order = layout?.Order ?? 0,
                    EditorKey = layout?.EditorKey,
                    SupportsLock = layout?.Decorate ?? false,
                    SupportsAnimation = layout?.Decorate ?? false,
                    Numeric = new NumericOptions
                    {
                        Unit = layout?.Unit ?? "",
                        Step = (decimal)(layout?.Step ?? 0.1),
                        Precision = layout?.Precision ?? 3,
                        TrimZeros = layout?.TrimZeros ?? true
                    }
                };

                var defaultAttribute = descriptor.Attributes[
                    typeof(DefaultValueAttribute)]
                    as DefaultValueAttribute;

                if (defaultAttribute != null)
                {
                    property.DefaultValue = defaultAttribute.Value;
                }

                if (descriptor.PropertyType.IsEnum)
                {
                    property.Choices = Enum.GetValues(descriptor.PropertyType)
                        .Cast<object>()
                        .ToList();
                }

                Properties.Add(property);
            }

            RebuildDependencies();
            notifications = instance as INotifyPropertyChanged;
            if (notifications != null)
            {
                notifications.PropertyChanged += OnObjectChanged;
            }
        }

        private void OnObjectChanged(
            object sender,
            PropertyChangedEventArgs e)
        {
            Action refresh = () =>
            {
                if (disposed)
                {
                    return;
                }

                foreach (var property in Properties)
                {
                    if (string.IsNullOrEmpty(e.PropertyName)
                        || property.Id == e.PropertyName)
                    {
                        property.Refresh();
                    }
                }
            };

            if (context != null
                && context != System.Threading.SynchronizationContext.Current)
            {
                context.Post(_ => refresh(), null);
            }
            else
            {
                refresh();
            }
        }

        public override void Dispose()
        {
            disposed = true;

            if (notifications != null)
            {
                notifications.PropertyChanged -= OnObjectChanged;
            }

            base.Dispose();
        }
    }
}
