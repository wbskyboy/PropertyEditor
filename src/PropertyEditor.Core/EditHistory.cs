using System;
using System.Collections.Generic;

namespace BlenderProperties.Core
{
    /// <summary>
    /// 管理属性编辑过程，并提供撤销、重做和编辑事务支持。
    /// </summary>
    public sealed class EditHistory : ObservableObject
    {
        private sealed class Change
        {
            public PropertyDefinition Property;
            public object Before;
            public object After;
        }

        private readonly List<Change> undo = new List<Change>();
        private readonly List<Change> redo = new List<Change>();
        private Change current;

        public int Capacity { get; set; } = 200;
        public bool CanUndo => undo.Count > 0;
        public bool CanRedo => redo.Count > 0;
        public bool IsEditing => current != null;
        public PropertyDefinition EditingProperty => current?.Property;

        public event EventHandler Committed;

        /// <summary>
        /// 开始一次编辑事务，记录属性的初始值。
        /// </summary>
        public void Begin(PropertyDefinition property)
        {
            if (current != null)
            {
                Cancel();
            }

            current = new Change
            {
                Property = property,
                Before = property.Value
            };
        }

        /// <summary>
        /// 在拖动或连续输入过程中预览属性值，但暂不生成历史记录。
        /// </summary>
        public bool Preview(PropertyDefinition property, object value)
        {
            if (current == null || current.Property != property)
            {
                Begin(property);
            }

            return property.TrySetValue(value);
        }

        /// <summary>
        /// 提交当前编辑事务，并将实际发生变化的值加入撤销栈。
        /// </summary>
        public void Commit()
        {
            if (current == null)
            {
                return;
            }

            current.After = current.Property.Value;
            if (!Equals(current.Before, current.After))
            {
                undo.Add(current);
                redo.Clear();

                if (undo.Count > Math.Max(1, Capacity))
                {
                    undo.RemoveAt(0);
                }

                Committed?.Invoke(this, EventArgs.Empty);
            }

            current = null;
            Notify();
        }

        /// <summary>
        /// 取消当前事务，并恢复到事务开始前的值。
        /// </summary>
        public void Cancel()
        {
            if (current != null)
            {
                current.Property.TrySetValue(current.Before, true);
                current = null;
            }

            Notify();
        }

        /// <summary>
        /// 直接设置属性值，并将本次修改作为一个完整事务提交。
        /// </summary>
        public bool Set(PropertyDefinition property, object value)
        {
            Begin(property);
            if (!Preview(property, value))
            {
                current = null;
                return false;
            }

            Commit();
            return true;
        }

        public bool Undo()
        {
            Cancel();
            return Transfer(undo, redo, true);
        }

        public bool Redo()
        {
            Cancel();
            return Transfer(redo, undo, false);
        }

        /// <summary>
        /// 在撤销栈和重做栈之间转移一条记录。
        /// </summary>
        private bool Transfer(List<Change> from, List<Change> to, bool reverse)
        {
            if (from.Count == 0)
            {
                return false;
            }

            var change = from[from.Count - 1];
            var value = reverse ? change.Before : change.After;
            if (!change.Property.TrySetValue(value, true))
            {
                return false;
            }

            from.RemoveAt(from.Count - 1);
            to.Add(change);
            Notify();
            return true;
        }

        public void Clear()
        {
            Cancel();
            undo.Clear();
            redo.Clear();
            Notify();
        }

        private void Notify()
        {
            Raise(nameof(CanUndo));
            Raise(nameof(CanRedo));
            Raise(nameof(IsEditing));
        }
    }
}
