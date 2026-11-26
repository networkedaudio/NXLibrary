# NXLibrary

.NET 10 client and monitoring example for Clear-Com Arcadia's REST API and Socket.IO status stream. This is not an official, version-stable public SDK. Socket.IO carries status/control data, **not intercom audio**.

## Run safely

Credentials can be supplied through `ARCADIA_USERNAME` and `ARCADIA_PASSWORD`. If the username is unset, empty or whitespace, startup prompts for **both username and password** after device selection, ignoring any existing password variable. The username prompt shows `Username [admin]:`; press Enter to use `admin`, or type another username. If only the password is missing or empty, it prompts just for the password. Interactive password input is hidden (including support for Backspace); redirected input is read as lines without echoing. An empty password or end-of-input produces an explicit error without connecting. Prompted credentials are not saved.

With `ARCADIA_URL` unset, startup searches for mDNS advertisements for about **four seconds**, then presents a numbered list and these choices:

- Select a discovered device by number.
- **M** (or **0**): enter an IP address or hostname, optionally with a port or HTTP(S) scheme (for example `arcadia.local`, `192.0.2.10:8080`, or `https://arcadia.local`). Bare addresses default to HTTP; IPv6 with a port uses brackets.
- **R**: repeat the search.
- **Q**: exit without connecting. Blank manual input returns to the menu.

For unattended use, set `ARCADIA_URL` to bypass discovery and the picker, and set both credential variables to avoid login prompts. Existing URL-based startup is preserved. Credentials are resolved after selecting a device; discovery never sends them.

The scan uses the firmware's `_http._tcp.local.` and `_https._tcp.local.` advertisements through Zeroconf. Candidates are identified by the Arcadia prefixes `CC-ARC` and `CC_ARC`, Avalon prefix `CC-AVL`, Atlas prefix `CC-ATL`, the older `CC-NEP-` name (see `firmware\applications\NeptuneApp\src\core\config.cpp`), or an advertised name containing `Arcadia` or `Avalon`, case-insensitively. These names are **hints, not authenticated product identification**. Renamed devices may require manual entry. Duplicate HTTP/HTTPS advertisements for the same IP appear once; HTTP is preferred for compatibility with the original example, or HTTPS is used if that is the only advertisement. Enter an explicit HTTPS URL to override this choice.

Arcadia may also advertise `_cc-hn-ivr._udp.local.`. The firmware identifies this as the HelixNet IVR service on UDP port 6001 (`firmware\applications\common\discovery\Services.h`), not the REST API. Discovery uses the accompanying web advertisement and its advertised TCP port; it does not turn the UDP service into a web endpoint.

mDNS normally works only on the local multicast network.

No credentials or JWTs should be committed or logged. Use HTTPS with a trusted device certificate where available; certificate validation is not disabled. HTTP sends credentials and tokens without transport encryption.

```powershell
dotnet run --project .\NXLibrary.csproj -- --help
dotnet run --project .\NXLibrary.csproj
```

After connection, a read-only information menu offers host identity/firmware versions, device live status, channels/connections, rolesets, keysets, audio interfaces and their ports, discovered endpoints, device capabilities, link-group limits and API version. Select **1-11** to fetch and display fresh, indented JSON from the device; the menu reappears after each request. This preserves firmware-specific fields rather than assuming one hardware model. Unsupported routes, permission failures and malformed JSON are reported without closing the menu. Information may include credentials, license data, and network and configuration details; redact it before sharing.

Live subscriptions continue in the background while the menu is open. **Q**, end-of-input or Ctrl+C disconnects and clears cached state. For redirected input, provide menu selections as lines; end-of-input now exits rather than monitoring indefinitely. The console example never joins channels, changes roles, exports backups, or executes operational controls automatically. Do not test write operations on a production show configuration.

## Connection and state

Keyset snapshots accept `interlockGroup` as either a JSON Boolean or integer `0`/`1`: the firmware schema specifies a Boolean, but observed Arcadia responses use numeric `0`. This compatibility conversion is scoped to that field; other values fail explicitly. Key edits preserve the original wire representation in the saved settings.

Per-key `minimumVolume` and `maximumVolume` use `double`, accommodating both integer limits and the fractional dB values supported by the firmware schema (for example `-24.1` and `12.1`). This changes those public model properties from `int` to `double`; consumers requiring integers must explicitly handle fractional values rather than truncate them silently.

```csharp
await ArcadiaConnection.InitializeAsync(url, username, password, cancellationToken);
try
{
    // Read CurrentState.State and subscribe to the existing typed events.
}
finally
{
    await ArcadiaConnection.DisconnectAsync();
}
```

- Authentication uses `POST /auth/token` with Basic authentication and a JSON token response. A REST 401 reauthenticates and retries the rejected request once; other failures are not retried. In particular, a timeout or ambiguous write failure is never automatically replayed.
- HTTP errors throw `ArcadiaRequestException` (an `HttpRequestException`) with status information and an inspectable `ResponseBody` for non-authentication API errors. Bodies are excluded from exception messages/automatic logs; inspect and redact them explicitly. Malformed response contracts throw JSON/data exceptions. Background processing errors are written to diagnostics/stderr and raised through `ArcadiaConnection.BackgroundError`. Never put tokens in diagnostic output.
- The Socket.IO library owns the Engine.IO v3 handshake. On every firmware `init` event, the client starts the live topics and reconciles REST snapshots before processing queued changes. It keeps and disposes its socket explicitly.
- `ArcadiaConnection.LiveEventReceived` exposes decoded, cloned first-argument JSON payloads, including discovery, GPIO, license flags and event-log notifications not represented by a typed cache. Socket.IO argument arrays must not be confused with bundled firmware payload arrays.
- Snapshot refreshes and streaming dispatch are serialized. Live endpoint updates use the supplied `endpointId` and JSON property `path`; removals use `gids`. Complete snapshots reconcile deleted records and label indices.
- Presence and license allocation are separate. Wireless readings do not require nonzero RSSI. The firmware may bundle updates and keep only the latest value for a resource/path every 250 ms: this stream is not a lossless history of every key press.
- The original **single-device, static state API** is retained unchanged. Do not initialize multiple devices concurrently through `ArcadiaConnection`, mutate public cache objects, or synchronously block an event handler waiting for disconnect/reinitialization. Copy state needed by long-running event handlers and keep callbacks short. For multiple devices, use the independent instance API below.

### Independent multi-device REST API

`ArcadiaAPI.Connection.ArcadiaDeviceClient : IDisposable` exposes:

```csharp
public ArcadiaDeviceClient(string origin, string username, string password,
    HttpMessageHandler? handler = null);
public Task<ArcadiaDeviceSnapshot> GetSnapshotAsync(CancellationToken cancellationToken = default);
public Task<JsonElement> GetHostAsync(CancellationToken cancellationToken = default);
public Task<JsonElement> GetDevicesAsync(CancellationToken cancellationToken = default);
public Task<JsonElement> GetInterfacesAsync(CancellationToken cancellationToken = default);
public Task<JsonElement> GetPortsAsync(CancellationToken cancellationToken = default);
public Task<JsonElement> GetEndpointsAsync(CancellationToken cancellationToken = default);
public Task SetMembershipAsync(ArcadiaAPI.DataClasses.Ports.Root port,
    ArcadiaAPI.DataClasses.Channel channel, bool joined, CancellationToken cancellationToken = default);
public void Dispose();
```

Construction does not connect. Each instance owns its HTTP client, credentials and token; it never reads or updates `ArcadiaConnection`, `State` or static entities. Authentication is lazy `POST /auth/token` with UTF-8 Basic credentials. Requests use Bearer authentication; a 401 refreshes credentials and retries exactly once, including the original membership payload. Other errors and ambiguous writes are not retried. Redirects are disabled on standard HTTP handlers; injected custom handlers must not follow redirects or log secrets. The instance owns and disposes the supplied handler. Dispose after outstanding operations complete. HTTPS certificate validation remains enabled.

`ArcadiaDeviceSnapshot` (also in `ArcadiaAPI.Connection`) has get-only properties:

- `IReadOnlyList<ArcadiaAPI.DataClasses.Ports.Root> Ports`
- `IReadOnlyList<ArcadiaAPI.DataClasses.Channel> Channels`
- `IReadOnlyList<ArcadiaAPI.DataClasses.Connections.Root> Connections`
- `System.Text.Json.JsonElement Interfaces`

Every call reads `/api/2/devices/interfaces/ports`, `/api/1/connections`, `/api/2/connections/liveStatus`, then `/api/1/devices/interfaces`. The four reads are not a server-side atomic transaction. Arrays, null entries and required identities are validated; malformed data throws `JsonException` without publishing partial state. Each returned snapshot is detached from other calls/devices. Collection wrappers are read-only, but the existing DTOs remain mutable. `Interfaces` is cloned JSON that remains usable after response/client disposal, retaining firmware-specific fields. Empty arrays are valid.

#### Ethernet, IVC and AES67 information

The five additional read methods are available on each independent client and on the static `Features.DeviceInformation` class. They return detached raw JSON, preserving unknown firmware fields; the host must be an object and collection results arrays of objects, otherwise a `JsonException` is thrown. Empty collections are valid. Reads are separate requests, not an atomic snapshot. They use these runtime-registered routes in `E:\\Development\\cc-clearcom-latest\\firmware\\web\\server\\init.ts`:

| Method | GET route | Information |
|---|---|---|
| `GetHostAsync` | `/api/1/devices/0` | Host device record; `device_settings.network` and `device_liveStatus` where supplied. Device zero resolves to the local host. |
| `GetDevicesAsync` | `/api/1/devices` | All device records and their network settings/status. |
| `GetDevicesV2Async` (independent client) | `/api/2/devices` | Version 2 device records and reported network settings/status. |
| `GetInterfacesAsync` | `/api/1/devices/interfaces` | Audio interfaces, not the host Ethernet interfaces. |
| `GetPortsAsync` | `/api/1/devices/interfaces/ports` | Audio ports, including IVC settings where supplied. |
| `GetEndpointsAsync` | `/api/1/devices/endpoints` | Endpoints, including panel IVC/AES67 network details where supplied. |

Host network entries can identify `admin`, `ivc`, `aes67`, `aes67Secondary`, `danteprim`, and `dantesec`; settings and reported live addresses are different observations. Endpoint `liveStatus.network.ivc` and `liveStatus.network.aes67` may identify panel interfaces, but fields vary with endpoint and firmware. Do not equate `device_masterPort`, panel IP addresses, or the admin interface with an IVP server address. The inspected firmware does not register a dedicated AES67-panel or IVP-server REST read route; missing fields are unknown. Port IDs can be packed or relative, so use the full resource identity and device/interface context. Network and endpoint responses can contain authentication data; never log or publish raw results without redaction and appropriate access control. These APIs do not configure network settings or capture audio.

Membership POSTs use exactly `port.res + "/join"` or `"/leave"`, with `new ChannelChanges(port.gid, channel.gid, channel.type, channel.id).root`. Resource paths must match `/api/1/devices/{digits}/interfaces/{digits}/ports/{digits}` in full; external URLs, traversal, encoded paths, query strings, fragments and trailing newlines are rejected before authentication. GIDs/type must be nonempty and channel ID positive. Pass a port and channel obtained from the same device's snapshot; these mutable legacy DTOs do not carry a verifiable client identity. Writes do not optimistically modify snapshots; read again for confirmed state. HTTP failures throw `ArcadiaRequestException` with `StatusCode`, but this instance API intentionally omits response bodies, secrets and automatic logs.

`ArcadiaAPI.Discovery.ArcadiaDiscovery.FindAsync(CancellationToken cancellationToken = default)` is public and returns `Task<IReadOnlyList<DiscoveredArcadia>>`. `DiscoveredArcadia` is a public sealed record with positional `string Name, string Address, string Url`. Discovery recognizes Arcadia (`CC-ARC`, `CC_ARC`, `CC-NEP-`, or `Arcadia`), Avalon (`CC-AVL` or `Avalon`), and Atlas (`CC-ATL`) names case-insensitively, emits IPv4 web endpoints only and preserves the existing scan timeout, cancellation and deduplication behavior. Manual origin entry still accepts IPv6.

#### Dante interface identity: verified firmware contract

The exact REST route is **`GET /api/1/devices/interfaces`**, not an invented `/interfaces/liveStatus` route. Repository documentation `HCILibrary\\Documents\\arcadia_clearcom_api.json` defines `/1/devices/interfaces` as returning all interfaces. In the source checkout `E:\\cc-clearcom`, `ccm_ui\\app\\modules\\@shared\\api\\audioInterfaceFactory.ts` uses `/api/1/devices/:deviceId/interfaces/:interfaceId`; its unparameterized `query` fetches all interfaces. Its `IAudioInterface`/`IAudioInterfaceLiveStatus`/`IDanteStatus` definitions locate identity at each array entry's:

- `audioInterface_liveStatus.danteStatus.deviceName`
- `audioInterface_liveStatus.danteStatus.hardwareName`

Interface identity fields are `audioInterface_id` (global interface ID), `device_id_Device` (parent device ID), `audioInterface_hwIndex`, `audioInterfaceType`, `audioInterfaceType_shortName`, `audioInterfaceType_longName`, and `res`. Join a port to its interface using `port.audioInterface_id_AudioInterface == interface.audioInterface_id` and `port.device_id == interface.device_id_Device`; do not confuse `audioInterface_hwIndex` with a global ID.

`port.port_settings.associatedDanteChannel` is **zero-based**: `common\\rest\\request_schemas\\ports_post_add.schema.json` allows 0-63, and `ccm_ui\\src\\app\\setup\\resources\\add-resource\\add-dante-port\\add-dante-port.component.ts` stores `value: i` while displaying `Channel (i + 1)`. The Dante settings panel also displays `associatedDanteChannel + 1`. Convert to a one-based channel label only at the mapping/display boundary. A missing association is unknown, not channel zero. `port_hwIndex` is documented only as an internal hardware index; it is not proven equivalent to Dante channel association, so do not silently substitute it where mapping is ambiguous.

Each authentication/API HTTP request has a 15-second timeout; a four-request snapshot plus authentication/retry can take longer overall. Supply a cancellation token with a deadline to bound the entire polling/add operation.

`danteStatus` is optional.

Offline validation (no apps/devices):

```powershell
dotnet build .\NXLibrary.csproj
dotnet test .\Tests\ArcadiaAPI.Tests\ArcadiaAPI.Tests.csproj
```

### Await writes

Existing control method names are retained, but former `void`/`async void` setters now return tasks. **Await them** so rejected changes are observable. Reconnection is awaitable too. Use `GetAccessTokenAsync` rather than the removed synchronous HTML-scraping `GetAccessToken`. `Token` is read-only to callers.

Membership changes and gain updates use discovered port resources rather than a fixed device/interface layout. Key edits use a deep copy and preserve additional JSON key fields; a rejected write cannot change the cached keyset. Refresh or subsequent live updates establish confirmed device state. Wireless health represents unavailable observations as unknown, and RF arrays contain the one reported sample (or no samples), not fabricated duplicate diversity readings. Consumers must handle nullable presence/telemetry and shorter sample arrays.

## Firmware-backed extensions

The `Features` namespace contains capability discovery, role/keyset lifecycle, endpoint operational controls, GPIO configuration/events, and event-log retrieval/export. Inspect capabilities before issuing product-specific operations. A registered route does not imply that every endpoint type supports that operation; the server remains authoritative for capability, authorization and license checks. Variable firmware settings use JSON objects rather than an incomplete universal settings DTO.

| Class | Operations |
|---|---|
| `CapabilityDiscovery` | Device/interface/connection/link-group capabilities, API version, local device identities, host firmware identity |
| `RolesetOperations` | Create, clone (quantity 1-99, optional keyset reuse), delete |
| `SessionOperations` | List/read and create/update/delete confirmed roleset-owned sessions; assign a keyset through `settings.defaultRole` |
| `KeysetOperations` | Create type-specific keysets, delete, firmware-native reset |
| `EndpointOperations` | Role association/removal, remote microphone kill, call indication |
| `GpioOperations` | Read configuration/state, override/release host GPIO, label and input/output event CRUD |
| `EventLogOperations` | Filtered/paged reads and JSON export (not a binary download or log purge) |

For example, after connecting:

```csharp
var apiVersion = await CapabilityDiscovery.GetApiVersionAsync(cancellationToken);
var host = await CapabilityDiscovery.GetHostIdentityAsync(cancellationToken);
var capabilities = await CapabilityDiscovery.GetDevicesAsync("NEP-ARCADIA", cancellationToken);
var limits = await CapabilityDiscovery.GetLinkGroupAsync(cancellationToken);
```

These types are in `ArcadiaAPI.Features`; request records/enums are in `ArcadiaAPI.DataClasses`. The general `apiVersion` is not the installed software version. Read version fields in the host's live status; firmware's legacy `device_versionSW` field deliberately reports `0.9` and is unsuitable for compatibility checks.

### Operational safeguards

- Targeted mic-kill/call commands require a discovered endpoint GID and confirm that identity before sending. They do not rely on numeric endpoint lookup, which can fall back to all endpoints in this firmware. Broadcasts require the explicit all-endpoints methods. Targeted call indications are restricted to the FSII-BP type supported by the handler. Call indications are not SIP/IVC calls.
- GPIO overrides only control the contacted host: pass device ID `0`. Nonzero IDs are rejected because the firmware override handler ignores them. In contrast, GPIO event programming requires a concrete positive device ID, not the host alias.
- An association with an explicit null GID removes the association. A GPIO override with an explicit null `Enabled` releases the override. These meaningful nulls are retained in JSON, unlike omitted optional fields.
- Keyset reset uses the firmware's type-specific reset operation rather than synthesizing a FreeSpeak default configuration. Creating a roleset does not automatically create its sessions or keysets.
- Session operations confirm the roleset/session before writing, rather than allowing firmware to create a new roleset for an unknown owner. Supported session types are exposed by `SessionOperations.SupportedTypes`; a roleset has at most one of each. New sessions are non-addressable: enable `Addressable` in a later update to allocate a port. `defaultRole = -1` selects a default keyset on create only. HelixNet sessions require licensing, and PIN/password changes can be rejected if no login is stored.

Authoritative references (relative to the firmware checkout):

| Area | Source contract |
|---|---|
| Authentication and refresh | `common\rest\auth_api.json`, `firmware\web\server\auth.ts` |
| Registered routes and validators | `firmware\web\server\init.ts` |
| Request/response shapes | `common\rest\request_schemas`, `common\rest\response_schemas` |
| Arcadia capabilities | `firmware\web\server\routes\capabilitiesRoute.ts` (NEP/ARCADIA, not WBS limits) |
| Live subscriptions and reconnect | `firmware\web\server\routes\socketRoute.ts`, `ccm_ui\app\modules\@shared\util\websocketService.ts` |
| Event bundling and endpoint paths | `firmware\web\server\modules\ioModule.ts`, `firmware\web\server\modules\live-presence-module\livePresenceModule.ts` |

The older REST overview is useful background, but actual runtime registration, handler behavior and schemas take precedence. API versions are resource-specific: rolesets/keysets use v2; other registered routes accept a version parameter. Do not globally replace every v1 path with v2.

## Verification

```powershell
dotnet build .\ArcadiaAPI.slnx
dotnet test .\ArcadiaAPI.slnx
```

The xUnit project is registered in the solution and excluded from production compile/content globs. Tests use in-memory HTTP/socket fakes and firmware-shaped payloads, not a real unit. Before deployment, record the installed firmware and API versions, compare them with the source checkout, and perform a controlled hardware acceptance test: login, snapshot, reconnect/resubscribe, online/offline and removal updates, rejected writes, and the desired controls on a disposable configuration. Offline tests cannot prove deployed-firmware compatibility or physical audio/radio behavior.

## Git

The initial commit preserves the prototype with credentials externalized. Build output, Visual Studio state, local environment files, and session artifacts are ignored. This repository is local; no remote is configured and the firmware is not copied into it.
