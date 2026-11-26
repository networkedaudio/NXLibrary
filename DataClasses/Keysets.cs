using System.Text.Json;
using System.Text.Json.Serialization;
﻿using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ArcadiaAPI.DataClasses
{

    public class KeysetEventArgs
    { 
            public string RoleGID;
            public string EndpointGID;
            public DateTime EventTime;
        
    }
    public class Keysets
    {
        // Root myDeserializedClass = JsonConvert.DeserializeObject<List<Root>>(myJsonResponse);
        public class Entity
        {
            [JsonExtensionData]
            public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
            public string res { get; set; }
            public string gid { get; set; }
            public int type { get; set; }
        }

        public class Event
        {
            [JsonExtensionData]
            public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
            public string type { get; set; }
            public string value { get; set; }
            public List<object> connections { get; set; }
        }

        public class Gpio
        {
            [JsonExtensionData]
            public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
            public string type { get; set; }
            public int hwIndex { get; set; }
            public string label { get; set; }
            public List<Event> events { get; set; }
        }

        public class Keyset
        {
            [JsonExtensionData]
            public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
            public int keysetIndex { get; set; }
            public List<Entity> entities { get; set; }
            public string talkBtnMode { get; set; }
            [JsonConverter(typeof(InterlockGroupConverter))]
            public bool interlockGroup { get; set; }
            public string secondaryTalkAction { get; set; }
            public double minimumVolume { get; set; }
            public double maximumVolume { get; set; }
            public bool inUseTally { get; set; }
            public string usbFlasherMode { get; set; }
            public bool? stackedKeyEnabled { get; set; }
            public string stackedKeyLabel { get; set; }
            public string activationState { get; set; }
            public bool? isReplyKey { get; set; }
            public bool? isCallKey { get; set; }
        }

        public class Root
        {
            [JsonIgnore]
            internal JsonElement? OutboundSettings { get; set; }
            [JsonExtensionData]
            public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
            public int id { get; set; }
            public string type { get; set; }
            public string label { get; set; }
            public string description { get; set; }
            public bool isDefault { get; set; }
            public Settings settings { get; set; }
            public string res { get; set; }
        }

        public class Settings
        {
            [JsonExtensionData]
            public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }
            public List<Keyset> keysets { get; set; }
            public string displayBrightness { get; set; }
            public string keyBrightness { get; set; }
            public string screensaverMode { get; set; }
            public bool menuAccessEnabled { get; set; }
            public string allTalkBtnMode { get; set; }
            public string rmkBtnMode { get; set; }
            public double sidetoneGain { get; set; }
            public int headphoneLimit { get; set; }
            public int headphoneGain { get; set; }
            public string sidetoneControl { get; set; }
            public string headsetMicType { get; set; }
            public string micHeadroom { get; set; }
            public bool micContourFilterEnabled { get; set; }
            public string pgmLabel { get; set; }
            public int pgmGain { get; set; }
            public bool pgmVoxEnabled { get; set; }
            public bool pgmGpoTriggerEnabled { get; set; }
            public int pgmVoxOffDelayMs { get; set; }
            public int pgmIfbDimLevel { get; set; }
            public List<object> pgmAssignments { get; set; }
            public string saLabel { get; set; }
            public int saGain { get; set; }
            public bool saBtnLatchEnabled { get; set; }
            public bool saConnectionAssignModeEnabled { get; set; }
            public List<object> saConnectionAssignments { get; set; }
            public bool saPgmOutputEnabled { get; set; }
            public int hotMicGain { get; set; }
            public int loudspeakerDimLevel { get; set; }
            public List<Gpio> gpios { get; set; }
            public int programMinimumVolume { get; set; }
            public int programMaximumVolume { get; set; }
            public int mainMinimumVolume { get; set; }
            public int mainMaximumVolume { get; set; }
            public string loudspeakerMute { get; set; }
            public bool? unlatchOnShiftEnabled { get; set; }
            public string shiftPage { get; set; }
            public string headsetButtonMode { get; set; }
            public bool? rotateDisplayEnabled { get; set; }
            public bool? vibrateOnCallEnabled { get; set; }
            public List<object> groups { get; set; }
            public double? masterVolume { get; set; }
            public int? lineInVolume { get; set; }
            public int? portInputGain { get; set; }
            public int? portOutputGain { get; set; }
            public bool? micEchoCancellation { get; set; }
            public bool? masterVolumeOperation { get; set; }
            public string batteryAlarmMode { get; set; }
            public int? lowBatteryThreshold { get; set; }
            public string callAlertMode { get; set; }
            public string outOfRangeAlarm { get; set; }
            public int? displayDimTimeout { get; set; }
            public int? displayOffTimeout { get; set; }
            public int? listenAgainAutoDelete { get; set; }
            public int? listenAgainRecordTime { get; set; }
            public int? replyTalkAutoClear { get; set; }
            public string menuLevel { get; set; }
            public bool? latchingTalkKeys { get; set; }
            public bool? dimmedTallies { get; set; }
            public bool? partyLineDisplayMode { get; set; }
            public string menuKeyMode { get; set; }
            public bool? eavesdropping { get; set; }
            public int? headphoneLowLevelLimit { get; set; }
            public string micType { get; set; }
            public bool? useLocalSettings { get; set; }
            public string logicInput1 { get; set; }
            public string logicInput1ActionDestination { get; set; }
            public string logicInput1ActionType { get; set; }
            public string logicInput2 { get; set; }
            public string logicInput2ActionDestination { get; set; }
            public string logicInput2ActionType { get; set; }
            public bool? headphoneDetect { get; set; }
            public string gnMicType { get; set; }
            public bool? flashlight { get; set; }
            public bool? speaker { get; set; }
            public bool? replyButtonVibration { get; set; }
            public bool? blackoutMode { get; set; }
        }


    }

    public class PortInput
    {
    //    public class Root
    //    {
            public string type { get; set; }
            public Settings settings { get; set; }
     //   }

        public class Settings
        {
            public int portInputGain { get; set; }
        }


    }

    public class PortOutput
    {
 
            public string type { get; set; }
            public Settings settings { get; set; }
        
        public class Settings
        {
            public int portOutputGain { get; set; }
        }


    }
}
