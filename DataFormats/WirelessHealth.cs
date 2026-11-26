using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ArcadiaAPI.DataFormats
{

    public class WirelessHealth
    {
        // Unknown is appended so the existing Lithium/AA numeric values stay compatible.
        public enum BatteryType
        {
            Lithium,
            AA,
            Unknown
        }

        // Null means the source did not report the metric; it is never defaulted to a healthy-looking value.
        public int? BatteryLevel;
        public DateTime ReceivedDateTime;
        public int[] Rssi = Array.Empty<int>();
        public int? LinkQuality;
        public int PeripheralType;
        public int PeripheralPort;
        public bool? IsOnline;
        public int? CFer;
        public int[] Fer = Array.Empty<int>();
        public int BeltpackId;
        public BatteryType Battery = BatteryType.Unknown;
        public int? AABatteryRegion;


        public string ToCSV()
        {
            // Firmware publishes one RF sample; absent diversity samples and unknown metrics remain empty.
            static string Sample(int[]? samples, int index) => samples != null && index < samples.Length
                ? samples[index].ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
            return string.Join(",", BatteryLevel, AABatteryRegion, Battery == BatteryType.Unknown ? "" : Battery.ToString(), BeltpackId,
                Sample(Fer, 0), Sample(Fer, 1), CFer, 0, IsOnline, 0, PeripheralPort, PeripheralType,
                Sample(Rssi, 0), Sample(Rssi, 1), ReceivedDateTime.Ticks);
        }
    }
}
