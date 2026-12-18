using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using BlenderProperties.Core;

namespace PropertyEditor.Demo
{
    /// <summary>
    /// 用于演示结构化数据属性的简单值类型。
    /// </summary>
    public struct MyStruct
    {
        public int X { get; set; }
        public int Y { get; set; }
        public int Z { get; set; }
        public int R { get; set; }
        public string Tag { get; set; }
    }

    /// <summary>
    /// 用于演示嵌套对象属性的引用类型。
    /// </summary>
    public class MyClass
    {
        public int X { get; set; }
        public int Y { get; set; }
        public int Z { get; set; }
        public int R { get; set; }
        public string Tag { get; set; }
        public SubMyClass SubClass { get; set; } = new SubMyClass();
    }

    /// <summary>
    /// MyClass 的嵌套对象示例。
    /// </summary>
    public class SubMyClass
    {
        public int X { get; set; }
        public int Y { get; set; }
        public int Z { get; set; }
        public int R { get; set; }
        public string Tag { get; set; }
    }

    /// <summary>
    /// Demo 使用的 Cube 数据模型，展示常见属性类型和编辑器配置。
    /// </summary>
    public sealed class CubeModel : INotifyPropertyChanged
    {
        private VectorValue location = new VectorValue(0, 0, 0);
        private VectorValue rotation = new VectorValue(0, 0, 0);
        private VectorValue scale = new VectorValue(1, 1, 1);
        private string rotationMode = "XYZ Euler";
        private bool visible = true;
        private double mass = 1.0;
        private MyStruct myStruct = new MyStruct();
        private MyClass myClass = new MyClass();
        private ColorValue color = new ColorValue(0x4E, 0x8F, 0xC8);

        public event PropertyChangedEventHandler PropertyChanged;

        [PropertyLayout(
            "Transform",
            0,
            Category = "object",
            Unit = "m",
            Step = 0.1,
            Precision = 3,
            TrimZeros = true,
            Decorate = true)]
        public VectorValue Location
        {
            get => location;
            set
            {
                if (location.Equals(value))
                {
                    return;
                }

                location = value;
                OnChanged();
            }
        }

        [PropertyLayout(
            "Transform",
            1,
            Category = "object",
            Unit = "°",
            Step = 1,
            Precision = 1,
            Decorate = true)]
        public VectorValue Rotation
        {
            get => rotation;
            set
            {
                if (rotation.Equals(value))
                {
                    return;
                }

                rotation = value;
                OnChanged();
            }
        }

        [PropertyLayout(
            "Transform",
            2,
            Category = "object",
            Step = 0.01,
            Precision = 3,
            Decorate = true)]
        public VectorValue Scale
        {
            get => scale;
            set
            {
                if (scale.Equals(value))
                {
                    return;
                }

                scale = value;
                OnChanged();
            }
        }

        [PropertyLayout(
            "Transform",
            3,
            Category = "object",
            Decorate = true)]
        public string RotationMode
        {
            get => rotationMode;
            set
            {
                if (rotationMode == value)
                {
                    return;
                }

                rotationMode = value;
                OnChanged();
            }
        }

        [PropertyLayout(
            "Visibility",
            0,
            Category = "object",
            Decorate = true)]
        public bool Visible
        {
            get => visible;
            set
            {
                if (visible == value)
                {
                    return;
                }

                visible = value;
                OnChanged();
            }
        }

        public MyStruct StructVal
        {
            get => myStruct;
            set
            {
                if (myStruct.Equals(value))
                {
                    return;
                }

                myStruct = value;
                OnChanged();
            }
        }

        public MyClass ClassVal
        {
            get => myClass;
            set
            {
                if (myClass.Equals(value))
                {
                    return;
                }

                myClass = value;
                OnChanged();
            }
        }

        [PropertyLayout(
            "Custom Properties",
            0,
            Category = "object",
            Unit = "kg",
            Step = 0.1,
            Precision = 2,
            Decorate = true)]
        public double Mass
        {
            get => mass;
            set
            {
                if (Math.Abs(mass - value) < 0.00001)
                {
                    return;
                }

                mass = value;
                OnChanged();
            }
        }

        [PropertyLayout(
            "Custom Properties",
            1,
            Category = "object",
            EditorKey = "color",
            Decorate = true)]
        public ColorValue Color
        {
            get => color;
            set
            {
                if (color.Equals(value))
                {
                    return;
                }

                color = value;
                OnChanged();
            }
        }

        [PropertyLayout("Custom Properties", 2, Category = "object")]
        public string AssetTag { get; set; } = "Cube_001";

        private void OnChanged(
            [CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(
                this,
                new PropertyChangedEventArgs(name));
        }
    }
}
