using ArcadiaAPI.CurrentState;
using static ArcadiaAPI.DataFormats.Enums;
using System.Globalization;

namespace ArcadiaAPI.Utilities
{
    internal class Decoders
    {
        public static DataClasses.Keysets.Root? GetRoleFromLabel(string label)
        {
            ArgumentNullException.ThrowIfNull(label);
            return State.RoleIDToRole.Values.FirstOrDefault(role =>
                string.Equals(role.label?.Trim(), label.Trim(), StringComparison.Ordinal));
        }

        public static KeyDestinationType GetKeyDestinationFromGID(string dialcode, out int index)
        {
            index = -1;
            if (string.IsNullOrWhiteSpace(dialcode)) return KeyDestinationType.None;
            var parts = dialcode.Split('.');
            if (parts.Length != 5 || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var type) ||
                !Enum.IsDefined(typeof(KeyDestinationType), type) ||
                !int.TryParse(parts[4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsedIndex))
                return KeyDestinationType.None;
            index = parsedIndex;
            return (KeyDestinationType)type;
        }
    }
}
