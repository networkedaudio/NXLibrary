using ArcadiaAPI.DataFormats;
using System.Text.Json;

namespace ArcadiaAPI.DataClasses
{
    public class KeyEntities
    {
        public Root root;

        internal KeyEntities(Enums.DeviceType deviceType)
        {
            if (deviceType != Enums.DeviceType.FSII_BP) throw new ArgumentOutOfRangeException(nameof(deviceType));
            root = new Root
            {
                type = deviceType.ToString().Replace("_", "-"),
                settings = new Settings { keysets = new List<Keysets.Keyset>() }
            };
            for (var index = 0; index < 5; index++)
                root.settings.keysets.Add(new Keyset
                {
                    keysetIndex = index,
                    entities = new List<Keysets.Entity>(),
                    activationState = Enums.TalkTypes.talk.ToString(),
                    talkBtnMode = (index == 4 ? Enums.TalkButtonMode.disabled : Enums.TalkButtonMode.latching).ToString(),
                    isReplyKey = index == 4
                });
        }

        internal KeyEntities(Keysets.Root existingKeyset)
        {
            ArgumentNullException.ThrowIfNull(existingKeyset);
            // JSON round-tripping clones nested collections and extension data, not just the key list.
            root = new Root
            {
                type = existingKeyset.type,
                settings = JsonSerializer.Deserialize<Keysets.Settings>(JsonSerializer.Serialize(existingKeyset.settings))
                    ?? throw new JsonException("Unable to clone the keyset settings.")
            };
        }

        public class Entity : Keysets.Entity { }
        public class Keyset : Keysets.Keyset { }
        public class Root
        {
            public string type { get; set; }
            public Keysets.Settings settings { get; set; }
        }
        public class Settings : Keysets.Settings { }
    }
}
