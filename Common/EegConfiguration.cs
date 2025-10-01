using System.Configuration;
using System.Globalization;

namespace Common
{
    public static class EegConfiguration
    {
        public static double StressSpikeThreshold => 
            double.Parse(ConfigurationManager.AppSettings["StressSpikeThreshold"] ?? "0.25", CultureInfo.InvariantCulture);

        public static double RelaxationSpikeThreshold => 
            double.Parse(ConfigurationManager.AppSettings["RelaxationSpikeThreshold"] ?? "0.25", CultureInfo.InvariantCulture);
        
        public static double BatteryLowThreshold => 
            double.Parse(ConfigurationManager.AppSettings["BatteryLowThreshold"] ?? "20", CultureInfo.InvariantCulture);

        public static int ContactQualityMin => 
            int.Parse(ConfigurationManager.AppSettings["ContactQualityMin"] ?? "30", CultureInfo.InvariantCulture);

        public static int TimestampSkewMaxMs => 
            int.Parse(ConfigurationManager.AppSettings["TimestampSkewMaxMs"] ?? "4000", CultureInfo.InvariantCulture);

        public static double ChannelOutOfBandPct => 
            double.Parse(ConfigurationManager.AppSettings["ChannelOutOfBandPct"] ?? "25", CultureInfo.InvariantCulture);

        public static string StoragePath => 
            ConfigurationManager.AppSettings["StoragePath"] ?? "Data";

        public static string SchemaVersion => 
            ConfigurationManager.AppSettings["SchemaVersion"] ?? "1.0";
    }
}
