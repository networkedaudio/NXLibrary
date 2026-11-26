using ArcadiaAPI.CurrentState;
using ArcadiaAPI.DataFormats;
using ArcadiaAPI.DataClasses;
using ArcadiaAPI.Connection;
using System.Text.Json;

namespace ArcadiaAPI
{
    public class LevelEventArgs
    {
        public string RoleGID;
        public int NewLevel;
        public Enums.InputOutput Direction;
        public DateTime EventTime;
    }

    public class Ports
    {
        public static async Task UpdateAsync(CancellationToken cancellationToken = default)
        {
            var response = await ArcadiaConnection.Get("api/2/devices/interfaces/ports", cancellationToken);
            ProcessLiveUpdate(response.Content!);
        }

        internal static void ProcessLiveUpdate(string json)
        {
            var ports = JsonSerializer.Deserialize<List<DataClasses.Ports.Root>>(json)
                ?? throw new JsonException("Expected a ports array.");
            if (ports.Any(p => string.IsNullOrWhiteSpace(p.gid) || p.port_label == null))
                throw new JsonException("Every port requires a GID and label.");
            foreach (var port in ports)
            {
                if (State.PortGIDToPort.TryGetValue(port.gid, out var previous) &&
                    port.port_settings != null && previous.port_settings != null)
                {
                    if (previous.port_settings.inputGain != port.port_settings.inputGain)
                        LevelChanged(port.gid, Enums.InputOutput.Input, port.port_settings.inputGain);
                    if (previous.port_settings.outputGain != port.port_settings.outputGain)
                        LevelChanged(port.gid, Enums.InputOutput.Output, port.port_settings.outputGain);
                }
            }
            State.Reconcile(State.PortGIDToPort, ports.Select(p => KeyValuePair.Create(p.gid, p)));
            State.Reconcile(State.PortGIDToID, ports.Select(p => KeyValuePair.Create(p.gid, p.port_id)));
            State.Reconcile(State.PortGIDToLabel, ports.Select(p => KeyValuePair.Create(p.gid, p.port_label)));
            State.Reconcile(State.PortLabelToGID, ports.GroupBy(p => p.port_label).Select(g => KeyValuePair.Create(g.Key, g.Last().gid)));
            var dante = ports.Where(p => string.Equals(p.port_config_type, "dante", StringComparison.OrdinalIgnoreCase)).ToList();
            State.Reconcile(State.PortDeviceIDToPortSettings, dante.GroupBy(p => p.port_hwIndex + 1).Select(g => KeyValuePair.Create(g.Key, g.Last())));
            State.Reconcile(State.OperatorPorts, dante.Where(p => !p.port_label.Contains("phone", StringComparison.OrdinalIgnoreCase))
                .Select(p => KeyValuePair.Create(p.gid, p.port_label)));
        }

        private static void LevelChanged(string gid, Enums.InputOutput direction, int value) =>
            ArcadiaConnection.LivePortEvents.OnLevelChanged(new LevelEventArgs
            { RoleGID = gid, NewLevel = value, Direction = direction, EventTime = DateTime.Now });

        public static async Task SetInputLevel(InputLevel input)
        {
            ArgumentNullException.ThrowIfNull(input);
            ValidateGain(input.inputGain, nameof(input));
            await ArcadiaConnection.Put(PortPath(input.res, nameof(input)), input);
        }

        public static async Task SetOutputLevel(OutputLevel output)
        {
            ArgumentNullException.ThrowIfNull(output);
            ValidateGain(output.outputGain, nameof(output));
            await ArcadiaConnection.Put(PortPath(output.res, nameof(output)), output);
        }

        private static readonly System.Text.RegularExpressions.Regex PortRes =
            new(@"^/api/1/devices/[0-9]+/interfaces/[0-9]+/ports/[0-9]+$");

        // ports_put_update: with a portId in the URL portRoute.update targets exactly that port (the body res is
        // permitted and ignored), so the device comes from res rather than a hard-coded batch URL.
        private static string PortPath(string res, string paramName)
        {
            if (string.IsNullOrWhiteSpace(res) || !PortRes.IsMatch(res))
                throw new ArgumentException("res must be a port resource '/api/1/devices/{d}/interfaces/{i}/ports/{p}'.", paramName);
            return res.TrimStart('/');
        }

        private static void ValidateGain(int gain, string paramName)
        {
            if (gain < -45 || gain > 15)
                throw new ArgumentOutOfRangeException(paramName, gain, "Port gain must be between -45 and 15 dB.");
        }
    }
}
