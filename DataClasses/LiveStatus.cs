using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ArcadiaAPI.DataClasses
{
    class LiveStatusDTO
    {
        // Root myDeserializedClass = JsonConvert.DeserializeObject<List<Root>>(myJsonResponse);
        public class AdditionalInfo
        {
            public int code { get; set; }
            public string status { get; set; }
            public string codeText { get; set; }
        }

        public class Aes67Rootfs
        {
            public string current { get; set; }
            public string expected { get; set; }
            public bool ok { get; set; }
        }

        public class Aes67Rtl
        {
            public string current { get; set; }
            public string expected { get; set; }
            public bool ok { get; set; }
        }

        public class Aes67Uboot
        {
            public string current { get; set; }
            public string expected { get; set; }
            public bool ok { get; set; }
        }

        public class FanStatus
        {
            public string Name { get; set; }
            public bool FaultDetected { get; set; }
            public int RPM { get; set; }
            public int SpeedPercentageOfMax { get; set; }
            public int OverdriveLevel { get; set; }
        }

        public class Firmware
        {
            public string current { get; set; }
            public bool ok { get; set; }
        }

        public class Hardware
        {
            public string current { get; set; }
            public bool ok { get; set; }
        }

        public class LicensedPort
        {
            public int id { get; set; }
            public string ownerGid { get; set; }
        }

        public class Licenses
        {
            public bool licenseFound { get; set; }
            public bool panelLicensed { get; set; }
            public bool wirelessBeltpackLicensed { get; set; }
            public bool rebootRequiredToActivate { get; set; }
            public string excessLicensedItem { get; set; }
            public List<LicensedPort> licensedPorts { get; set; }
            public bool helixnetLicensed { get; set; }
            public bool lqLicensed { get; set; }
        }

        public class LiveStatus
        {
            public int power { get; set; }
            public Versions versions { get; set; }
            public Licenses licenses { get; set; }
            public int datetime { get; set; }
            public SyncSource syncSource { get; set; }
            public List<FanStatus> fanStatus { get; set; }
            public List<TemperatureSensor> temperatureSensors { get; set; }
            public Snapshot snapshot { get; set; }
            public int danteState { get; set; }
            public List<Network> network { get; set; }
            public string aesState { get; set; }
            public PtpStatus ptpStatus { get; set; }
            public string status { get; set; }
            public List<AdditionalInfo> additionalInfo { get; set; }
        }

        public class Network
        {
            public string @interface { get; set; }
            public string ip { get; set; }
            public string mask { get; set; }
            public string mac { get; set; }
            public bool lan_up { get; set; }
            public int networkInterfaceError { get; set; }
        }

        public class PtpStatus
        {
            public string masterId { get; set; }
            public string localId { get; set; }
            public string roleStatus { get; set; }
            public string lockStatus { get; set; }
            public int masterPriority1 { get; set; }
            public int masterPriority2 { get; set; }
            public int localPriority1 { get; set; }
            public int localPriority2 { get; set; }
            public int meanPathDelay { get; set; }
            public int offsetFromMaster { get; set; }
        }

        public class Root
        {
            public LiveStatus liveStatus { get; set; }
        }

        public class Snapshot
        {
            public string progress { get; set; }
            public int percentComplete { get; set; }
        }

        public class SyncSource
        {
            public string source { get; set; }
            public bool warning { get; set; }
        }

        public class TemperatureSensor
        {
            public string sensorName { get; set; }
            public int temperatureCentigrade { get; set; }
            public bool overTempDetected { get; set; }
            public int overTempThreshold { get; set; }
        }

        public class UBoot
        {
            public string current { get; set; }
            public bool ok { get; set; }
        }

        public class UBootSpl
        {
            public string current { get; set; }
            public bool ok { get; set; }
        }

        public class Versions
        {
            public Hardware hardware { get; set; }
            public UBoot uBoot { get; set; }
            public UBootSpl uBootSpl { get; set; }
            public Firmware firmware { get; set; }
            public Aes67Rootfs aes67Rootfs { get; set; }
            public Aes67Uboot aes67Uboot { get; set; }
            public Aes67Rtl aes67Rtl { get; set; }
        }


    }
}
