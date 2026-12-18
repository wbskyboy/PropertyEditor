using System;
using System.Globalization;
using System.Linq;

namespace BlenderProperties.Core
{
    /// <summary>
    /// 表示 2 到 4 个分量的不可变向量值。
    /// </summary>
    public sealed class VectorValue : IEquatable<VectorValue>
    {
        private readonly double[] values;

        public int Count => values.Length;
        public double this[int index] => values[index];

        public VectorValue(params double[] values)
        {
            if (values == null || values.Length < 2 || values.Length > 4)
            {
                throw new ArgumentException("A vector needs 2–4 components.");
            }

            this.values = (double[])values.Clone();
        }

        public VectorValue With(int index, double value)
        {
            var copy = (double[])values.Clone();
            copy[index] = value;
            return new VectorValue(copy);
        }

        public bool Equals(VectorValue other)
        {
            return other != null && values.SequenceEqual(other.values);
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as VectorValue);
        }

        public override int GetHashCode()
        {
            return values.Aggregate(
                17,
                (hash, value) => unchecked(hash * 31 + value.GetHashCode()));
        }

        public override string ToString()
        {
            return string.Join(
                ", ",
                values.Select(value => value.ToString("G", CultureInfo.CurrentCulture)));
        }
    }

    /// <summary>
    /// 表示带透明度的 RGBA 颜色值。
    /// </summary>
    public struct ColorValue : IEquatable<ColorValue>
    {
        public byte A { get; }
        public byte R { get; }
        public byte G { get; }
        public byte B { get; }

        public ColorValue(byte r, byte g, byte b, byte a = 255)
        {
            R = r;
            G = g;
            B = b;
            A = a;
        }

        public bool Equals(ColorValue other)
        {
            return A == other.A
                && R == other.R
                && G == other.G
                && B == other.B;
        }

        public override bool Equals(object obj)
        {
            return obj is ColorValue && Equals((ColorValue)obj);
        }

        public override int GetHashCode()
        {
            return (A << 24) | (R << 16) | (G << 8) | B;
        }

        public override string ToString()
        {
            return $"#{R:X2}{G:X2}{B:X2}{A:X2}";
        }

        /// <summary>
        /// 解析 #RRGGBB 或 #RRGGBBAA 格式的颜色文本。
        /// </summary>
        public static bool TryParse(string text, out ColorValue value)
        {
            value = default(ColorValue);
            text = (text ?? "").Trim().TrimStart('#');

            uint raw;
            var validLength = text.Length == 6 || text.Length == 8;
            if (!validLength
                || !uint.TryParse(
                    text,
                    NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture,
                    out raw))
            {
                return false;
            }

            if (text.Length == 6)
            {
                raw = (raw << 8) | 255;
            }

            value = new ColorValue(
                (byte)(raw >> 24),
                (byte)(raw >> 16),
                (byte)(raw >> 8),
                (byte)raw);
            return true;
        }
    }

    /// <summary>
    /// 数值编辑器使用的范围、步长、精度和单位配置。
    /// </summary>
    public sealed class NumericOptions
    {
        public decimal? Minimum { get; set; }
        public decimal? Maximum { get; set; }
        public decimal Step { get; set; } = 0.1m;
        public int Precision { get; set; } = 3;
        public bool TrimZeros { get; set; } = true;
        public string Unit { get; set; } = "";

        public NumericOptions Clone()
        {
            return (NumericOptions)MemberwiseClone();
        }
    }

    /// <summary>
    /// 统一处理数值类型的识别、解析、步进和格式化。
    /// </summary>
    public static class NumericCodec
    {
        public static bool IsNumeric(Type type)
        {
            type = Nullable.GetUnderlyingType(type) ?? type;
            return type == typeof(byte)
                || type == typeof(sbyte)
                || type == typeof(short)
                || type == typeof(ushort)
                || type == typeof(int)
                || type == typeof(uint)
                || type == typeof(long)
                || type == typeof(ulong)
                || type == typeof(float)
                || type == typeof(double)
                || type == typeof(decimal);
        }

        public static bool IsIntegral(Type type)
        {
            return IsNumeric(type)
                && type != typeof(float)
                && type != typeof(double)
                && type != typeof(decimal);
        }

        /// <summary>
        /// 将文本解析为目标数值类型，并检查范围和整数约束。
        /// </summary>
        public static bool TryParse(
            string text,
            Type type,
            NumericOptions options,
            out object value,
            out string error)
        {
            value = null;
            error = null;
            text = (text ?? "").Trim();

            if (!string.IsNullOrEmpty(options.Unit)
                && text.EndsWith(options.Unit, StringComparison.Ordinal))
            {
                text = text.Substring(0, text.Length - options.Unit.Length).Trim();
            }

            type = Nullable.GetUnderlyingType(type) ?? type;

            try
            {
                if (type == typeof(double) || type == typeof(float))
                {
                    double number;
                    var parsed = double.TryParse(
                        text,
                        NumberStyles.Float,
                        CultureInfo.CurrentCulture,
                        out number);

                    if (!parsed)
                    {
                        parsed = double.TryParse(
                            text,
                            NumberStyles.Float,
                            CultureInfo.InvariantCulture,
                            out number);
                    }

                    if (!parsed || double.IsNaN(number) || double.IsInfinity(number))
                    {
                        throw new FormatException();
                    }

                    if (type == typeof(float))
                    {
                        var single = (float)number;
                        if (float.IsInfinity(single))
                        {
                            throw new OverflowException();
                        }

                        value = single;
                    }
                    else
                    {
                        value = number;
                    }

                    if (options.Minimum.HasValue
                        && number < (double)options.Minimum.Value
                        || options.Maximum.HasValue
                        && number > (double)options.Maximum.Value)
                    {
                        throw new ArgumentOutOfRangeException();
                    }
                }
                else
                {
                    decimal number;
                    var parsed = decimal.TryParse(
                        text,
                        NumberStyles.Float,
                        CultureInfo.CurrentCulture,
                        out number);

                    if (!parsed)
                    {
                        parsed = decimal.TryParse(
                            text,
                            NumberStyles.Float,
                            CultureInfo.InvariantCulture,
                            out number);
                    }

                    if (!parsed)
                    {
                        throw new FormatException();
                    }

                    if (IsIntegral(type) && decimal.Truncate(number) != number)
                    {
                        throw new FormatException();
                    }

                    if (options.Minimum.HasValue && number < options.Minimum.Value
                        || options.Maximum.HasValue && number > options.Maximum.Value)
                    {
                        throw new ArgumentOutOfRangeException();
                    }

                    value = Convert.ChangeType(number, type, CultureInfo.InvariantCulture);
                }

                return true;
            }
            catch (ArgumentOutOfRangeException)
            {
                error = "数值超出允许范围。";
            }
            catch (OverflowException)
            {
                error = "数值超出类型范围。";
            }
            catch (Exception ex) when (
                ex is FormatException || ex is InvalidCastException)
            {
                error = "请输入有效数值。";
            }

            return false;
        }

        /// <summary>
        /// 按步长调整数值，并将结果限制在配置的范围内。
        /// </summary>
        public static object Offset(
            object original,
            Type type,
            decimal delta,
            NumericOptions options)
        {
            type = Nullable.GetUnderlyingType(type) ?? type;

            if (type == typeof(float) || type == typeof(double))
            {
                var value = Convert.ToDouble(
                                original,
                                CultureInfo.InvariantCulture)
                            + (double)delta;

                if (options.Minimum.HasValue)
                {
                    value = Math.Max(value, (double)options.Minimum.Value);
                }

                if (options.Maximum.HasValue)
                {
                    value = Math.Min(value, (double)options.Maximum.Value);
                }

                return Convert.ChangeType(
                    value,
                    type,
                    CultureInfo.InvariantCulture);
            }

            var number = Convert.ToDecimal(
                             original,
                             CultureInfo.InvariantCulture)
                         + delta;

            if (IsIntegral(type))
            {
                number = decimal.Round(number, 0, MidpointRounding.AwayFromZero);
            }

            if (options.Minimum.HasValue)
            {
                number = Math.Max(number, options.Minimum.Value);
            }

            if (options.Maximum.HasValue)
            {
                number = Math.Min(number, options.Maximum.Value);
            }

            return Convert.ChangeType(number, type, CultureInfo.InvariantCulture);
        }

        public static string Format(object value, NumericOptions options)
        {
            if (value == null)
            {
                return "—";
            }

            var precision = Math.Max(0, Math.Min(12, options.Precision));
            var format = "0"
                + (precision == 0
                    ? ""
                    : "." + new string(
                        options.TrimZeros ? '#' : '0',
                        precision));

            return ((IFormattable)value).ToString(
                       format,
                       CultureInfo.CurrentCulture)
                   + options.Unit;
        }
    }
}
