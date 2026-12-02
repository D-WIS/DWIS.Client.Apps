using DWIS.API.DTO;
using System.Globalization;

namespace DWIS.BlackBoard.SignalValidity
{
    /// <summary>
    /// UI state of one signal line in the validity table.
    /// </summary>
    public class SignalRow
    {
        public SignalRow(NodeIdentifier signal)
        {
            Signal = signal;
        }

        public NodeIdentifier Signal { get; }

        /// <summary>Validity variable found with the IsValidBy query, null if none.</summary>
        public NodeIdentifier? ValidityVariable { get; set; }

        public object? Value { get; set; }

        public DateTime? ValueTime { get; set; }

        /// <summary>Current validity flag read on the blackboard, null if unknown.</summary>
        public bool? IsValid { get; set; }

        /// <summary>True: value refreshed every second. False (default): refreshed on demand.</summary>
        public bool Continuous { get; set; }

        /// <summary>True while the validity flag is being written.</summary>
        public bool Writing { get; set; }

        public string ValueText => FormatValue(Value);

        public static string FormatValue(object? value)
        {
            return value switch
            {
                null => "—",
                double d => double.IsNaN(d) ? "NaN" : d.ToString("G6", CultureInfo.InvariantCulture),
                float f => f.ToString("G6", CultureInfo.InvariantCulture),
                IFormattable fo => fo.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString() ?? "—"
            };
        }

        /// <summary>Converts a blackboard value to a boolean, null if not possible.</summary>
        public static bool? ToBool(object? value)
        {
            switch (value)
            {
                case null: return null;
                case bool b: return b;
                case string s:
                    if (bool.TryParse(s, out bool bs)) return bs;
                    if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double ds)) return ds != 0;
                    return null;
                case IConvertible c:
                    try { return Convert.ToDouble(c, CultureInfo.InvariantCulture) != 0; }
                    catch { return null; }
                default: return null;
            }
        }

        /// <summary>Converts a blackboard value to a number for charting, null if not numeric.</summary>
        public static double? ToDouble(object? value)
        {
            switch (value)
            {
                case null: return null;
                case bool b: return b ? 1 : 0;
                case string s:
                    return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double ds) ? ds : null;
                case IConvertible c:
                    try { return Convert.ToDouble(c, CultureInfo.InvariantCulture); }
                    catch { return null; }
                default: return null;
            }
        }
    }
}
