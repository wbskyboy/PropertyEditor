using System;
using System.Collections.Generic;
using System.Globalization;

namespace BlenderProperties.Core
{
    /// <summary>
    /// 抽象出属性的读取和写入方式，既可以适配 CLR 属性，也可以适配动态数据。
    /// </summary>
    public interface IPropertyValueAccessor
    {
        object Read();
        void Write(object value);
    }

    /// <summary>
    /// 使用委托实现属性值访问。
    /// </summary>
    public sealed class DelegateValueAccessor : IPropertyValueAccessor
    {
        private readonly Func<object> read;
        private readonly Action<object> write;

        public DelegateValueAccessor(Func<object> read, Action<object> write)
        {
            this.read = read;
            this.write = write;
        }

        public object Read()
        {
            return read();
        }

        public void Write(object value)
        {
            if (write == null)
            {
                throw new InvalidOperationException("Property is read-only.");
            }

            write(value);
        }
    }

    /// <summary>
    /// 描述一个可编辑属性及其显示、校验和依赖关系。
    /// </summary>
    public sealed class PropertyDefinition : ObservableObject
    {
        private object value;
        private string error;
        private bool isVisible = true;
        private bool isEnabled = true;
        private bool isLocked;
        private bool hasKeyframe;
        private readonly List<PropertyDefinition> components = new List<PropertyDefinition>();

        public string Id { get; }
        public Type ValueType { get; }
        public string Label { get; set; }
        public string Description { get; set; }
        public string Category { get; set; } = "object";
        public string GroupPath { get; set; } = "Custom Properties";
        public int Order { get; set; }
        public string EditorKey { get; set; }
        public bool IsReadOnly { get; set; }
        public bool IsUserDefined { get; set; }
        public bool SupportsLock { get; set; }
        public bool SupportsAnimation { get; set; }
        public bool IsNullable => !ValueType.IsValueType || Nullable.GetUnderlyingType(ValueType) != null;

        public bool IsVisible
        {
            get => isVisible;
            internal set => Set(ref isVisible, value);
        }

        public bool IsEnabled
        {
            get => isEnabled;
            internal set
            {
                if (Set(ref isEnabled, value))
                {
                    Raise(nameof(CanEdit));
                }
            }
        }

        public bool IsLocked
        {
            get => isLocked;
            set
            {
                if (Set(ref isLocked, value))
                {
                    Raise(nameof(CanEdit));
                }
            }
        }

        public bool HasKeyframe
        {
            get => hasKeyframe;
            set => Set(ref hasKeyframe, value);
        }

        public bool CanEdit => !IsReadOnly && !IsLocked && IsEnabled;
        public object Value => value;
        public object DefaultValue { get; set; }
        public bool IsModified => !Equals(value, DefaultValue);
        public string Error { get => error; private set => Set(ref error, value); }
        public NumericOptions Numeric { get; set; } = new NumericOptions();
        public IReadOnlyList<PropertyDefinition> Components => components;
        public IList<object> Choices { get; set; }
        public Func<object, string> Validator { get; set; }
        public Func<bool> VisibilityCondition { get; set; }
        public Func<bool> EnabledCondition { get; set; }
        public string[] DependsOn { get; set; } = new string[0];
        public IPropertyValueAccessor Accessor { get; }

        public event EventHandler ValueChanged;

        public PropertyDefinition(
            string id,
            string label,
            Type type,
            IPropertyValueAccessor accessor)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException(
                    "A stable property id is required.",
                    nameof(id));
            }

            Id = id;
            Label = label;
            ValueType = type ?? throw new ArgumentNullException(nameof(type));
            Accessor = accessor ?? throw new ArgumentNullException(nameof(accessor));

            Refresh();
            DefaultValue = value;
        }

        /// <summary>
        /// 创建一个只保存在内存中的属性，适合动态属性和 Demo 数据。
        /// </summary>
        public static PropertyDefinition Local(
            string id,
            string label,
            object initialValue,
            Type type = null)
        {
            var stored = initialValue;
            var actualType = type ?? initialValue?.GetType() ?? typeof(string);

            return new PropertyDefinition(
                id,
                label,
                actualType,
                new DelegateValueAccessor(
                    () => stored,
                    value => stored = value));
        }

        /// <summary>
        /// 从实际数据源重新读取值，并同步通知绑定的编辑器。
        /// </summary>
        public void Refresh()
        {
            try
            {
                var current = Accessor.Read();
                Error = null;

                if (!Equals(value, current))
                {
                    value = current;
                    Raise(nameof(Value));
                    Raise(nameof(IsModified));

                    foreach (var component in components)
                    {
                        component.Refresh();
                    }

                    ValueChanged?.Invoke(this, EventArgs.Empty);
                }
            }
            catch (Exception ex)
            {
                Error = ex.Message;
            }
        }

        public void SetError(string message)
        {
            Error = message;
        }

        /// <summary>
        /// 校验并写入新值。撤销、重做等内部操作可以绕过只读限制。
        /// </summary>
        public bool TrySetValue(object newValue, bool bypassReadOnly = false)
        {
            if (!bypassReadOnly && !CanEdit)
            {
                Error = "该属性当前不可编辑。";
                return false;
            }

            try
            {
                var actualType = Nullable.GetUnderlyingType(ValueType) ?? ValueType;
                var invalidType = newValue == null && !IsNullable
                    || newValue != null && !actualType.IsInstanceOfType(newValue);

                if (invalidType)
                {
                    throw new ArgumentException("属性值类型不匹配。");
                }

                if (newValue != null && NumericCodec.IsNumeric(actualType))
                {
                    object checkedValue;
                    string numericError;
                    var text = Convert.ToString(
                        newValue,
                        CultureInfo.InvariantCulture);

                    if (!NumericCodec.TryParse(
                        text,
                        actualType,
                        Numeric,
                        out checkedValue,
                        out numericError))
                    {
                        throw new ArgumentException(numericError);
                    }
                }

                var message = Validator?.Invoke(newValue);
                if (!string.IsNullOrEmpty(message))
                {
                    Error = message;
                    return false;
                }

                if (!Equals(value, newValue))
                {
                    Accessor.Write(newValue);
                }

                Refresh();
                return string.IsNullOrEmpty(Error);
            }
            catch (Exception ex)
            {
                Error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 重新计算可见性和可编辑状态，并同步到向量子属性。
        /// </summary>
        public void EvaluateConditions()
        {
            try
            {
                IsVisible = VisibilityCondition?.Invoke() ?? true;
                IsEnabled = EnabledCondition?.Invoke() ?? true;
            }
            catch (Exception ex)
            {
                IsEnabled = false;
                Error = "条件计算失败：" + ex.Message;
            }

            foreach (var component in components)
            {
                component.IsVisible = IsVisible;
                component.IsEnabled = IsEnabled && !IsReadOnly && !IsLocked;
            }
        }

        /// <summary>
        /// 将 VectorValue 展开为 X/Y/Z/W 子属性，方便逐分量编辑。
        /// </summary>
        public void BuildVectorComponents()
        {
            var vector = value as VectorValue;
            if (vector == null || components.Count != 0)
            {
                return;
            }

            var names = new[] { "X", "Y", "Z", "W" };
            for (var i = 0; i < vector.Count; i++)
            {
                var index = i;
                var child = new PropertyDefinition(
                    Id + "." + names[i],
                    i == 0 ? Label + " " + names[i] : names[i],
                    typeof(double),
                    new DelegateValueAccessor(
                        () => ((VectorValue)Value)[index],
                        componentValue =>
                        {
                            var newVector = ((VectorValue)Value).With(
                                index,
                                (double)componentValue);

                            if (!TrySetValue(newVector))
                            {
                                throw new InvalidOperationException(Error);
                            }
                        }))
                {
                    Category = Category,
                    GroupPath = GroupPath,
                    Order = Order,
                    Numeric = Numeric.Clone(),
                    SupportsLock = SupportsLock,
                    SupportsAnimation = SupportsAnimation,
                    IsReadOnly = IsReadOnly,
                    DefaultValue = (DefaultValue as VectorValue ?? vector)[i],
                    Description = Description
                };

                components.Add(child);
            }
        }
    }
}
