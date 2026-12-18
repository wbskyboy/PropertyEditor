using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace BlenderProperties.Core
{
    /// <summary>
    /// 为模型对象提供属性变更通知和通用字段赋值辅助方法。
    /// </summary>
    public abstract class ObservableObject : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected internal void Raise([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        protected bool Set<T>(
            ref T field,
            T value,
            [CallerMemberName] string name = null)
        {
            if (System.Collections.Generic.EqualityComparer<T>.Default.Equals(field, value))
            {
                return false;
            }

            field = value;
            Raise(name);
            return true;
        }
    }
}
