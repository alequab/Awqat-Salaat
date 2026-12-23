using System.Globalization;

namespace AwqatSalaat.Helpers
{
    public static class DecimalParser
    {
        /// <summary>
        /// Parses a number typed by the user, such as a latitude. Both 41.0082 and 41,0082 are accepted in all languages:
        /// a thousands separator makes no sense here, and treating it as one turns 41,0082 into 410082.
        /// </summary>
        public static bool TryParse(string text, out decimal number)
            => decimal.TryParse(text?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out number);
    }
}
