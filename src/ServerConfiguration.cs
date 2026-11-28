using System.Runtime.CompilerServices;
using System.Threading;
using HarmonyLib;

namespace PiercingCrossbows;

internal readonly struct SettingsValues
{
    internal static readonly SettingsValues Vanilla = new(false, false, 1f, 0, 1f, false);

    internal readonly bool Enabled;
    internal readonly bool ReloadWhileRunning;
    internal readonly float ReloadSpeedMultiplier;
    internal readonly int PierceAmount;
    internal readonly float PierceDamageMultiplier;
    internal readonly bool DebugLogging;

    internal SettingsValues(bool enabled, bool reloadWhileRunning, float reloadSpeedMultiplier,
        int pierceAmount, float pierceDamageMultiplier, bool debugLogging)
    {
        Enabled = enabled;
        ReloadWhileRunning = reloadWhileRunning;
        ReloadSpeedMultiplier = reloadSpeedMultiplier;
        PierceAmount = pierceAmount;
        PierceDamageMultiplier = pierceDamageMultiplier;
        DebugLogging = debugLogging;
    }
}

internal static class ServerConfiguration
{
    private const int ProtocolVersion = 1;
    private const int SnapshotBytes = sizeof(int) * 2 + sizeof(float) * 2 + sizeof(bool) * 3;
    private const string HelloRpc = Plugin.Guid + ".Hello";
    private const string SettingsRpc = Plugin.Guid + ".Settings";
    private const string RejectionRpc = Plugin.Guid + ".VersionError";

    private sealed class CompatibleClient { }

    private static ConditionalWeakTable<ZRpc, CompatibleClient> compatibleClients = new();
    private static ZNet clientNetwork;
    private static ZRpc serverConnection;
    private static SettingsValues? serverValues;
    private static int dirty;

    internal static SettingsValues Effective(Configuration local)
    {
        var network = ZNet.instance;
        if (ReferenceEquals(network, null))
            return local.ReadLocal();

        if (network.IsServer())
            return Plugin.ServerSyncReady || !ZNet.IsOpenServer() ? local.ReadLocal() : SettingsValues.Vanilla;

        return ReferenceEquals(clientNetwork, network) && serverValues.HasValue
            ? serverValues.Value : SettingsValues.Vanilla;
    }

    internal static void Install(Harmony harmony)
    {
        Patch("OnNewConnection", prefix: nameof(RegisterConnection), args: new[] { typeof(ZNetPeer) });
        Patch("RPC_PeerInfo", prefix: nameof(RequireCompatibleClient), args: new[] { typeof(ZRpc), typeof(ZPackage) });
        Patch("SendPeerInfo", prefix: nameof(SendInitialSettings), args: new[] { typeof(ZRpc), typeof(string) });
        Patch(nameof(ZNet.Disconnect), postfix: nameof(AfterDisconnect), args: new[] { typeof(ZNetPeer) });
        Patch("OnDestroy", postfix: nameof(AfterNetworkDestroyed), args: System.Type.EmptyTypes);

        void Patch(string method, System.Type[] args, string prefix = null, string postfix = null)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ZNet), method, args),
                prefix: prefix == null ? null : new HarmonyMethod(typeof(ServerConfiguration), prefix),
                postfix: postfix == null ? null : new HarmonyMethod(typeof(ServerConfiguration), postfix));
        }
    }

    private static void RegisterConnection(ZNet __instance, ZNetPeer peer)
    {
        if (!Plugin.ServerSyncReady)
            return;

        if (__instance.IsServer())
        {
            peer.m_rpc.Register<int>(HelloRpc, ReceiveHello);
            return;
        }

        if (!peer.m_server)
            return;

        clientNetwork = __instance;
        serverConnection = peer.m_rpc;
        serverValues = null;
        Plugin.Settings.ShowServerSettings(null);
        peer.m_rpc.Register<ZPackage>(SettingsRpc, ReceiveSettings);
        peer.m_rpc.Register<string>(RejectionRpc, ReceiveRejection);
        // The vanilla ServerHandshake follows this on the same ordered connection.
        peer.m_rpc.Invoke(HelloRpc, ProtocolVersion);
    }

    private static void ReceiveHello(ZRpc rpc, int protocol)
    {
        if (!Plugin.ServerSyncReady)
            return;

        if (protocol == ProtocolVersion)
            compatibleClients.GetValue(rpc, _ => new CompatibleClient());
        else
            compatibleClients.Remove(rpc);
    }

    private static bool RequireCompatibleClient(ZNet __instance, ZRpc rpc)
    {
        if (!Plugin.ServerSyncReady || !__instance.IsServer() || compatibleClients.TryGetValue(rpc, out _))
            return true;

        string message = $"This server requires a compatible PiercingCrossbows build (server {PluginVersion.Value}).";
        Plugin.Log.LogWarning(message + " Rejected a client before world entry.");
        rpc.Invoke(RejectionRpc, message);
        rpc.Invoke("Error", (int)ZNet.ConnectionStatus.ErrorVersion);
        return false;
    }

    private static void SendInitialSettings(ZNet __instance, ZRpc rpc)
    {
        // In the server's PeerInfo path this runs only after vanilla access and password checks.
        if (Plugin.ServerSyncReady && __instance.IsServer() && compatibleClients.TryGetValue(rpc, out _))
            rpc.Invoke(SettingsRpc, Encode(Plugin.Settings.ReadLocal()));
    }

    private static void ReceiveSettings(ZRpc rpc, ZPackage payload)
    {
        if (!IsCurrentServer(rpc))
            return;

        if (!TryDecode(payload, out var received))
        {
            Plugin.Log.LogWarning("Ignored an incompatible PiercingCrossbows settings packet.");
            return;
        }

        serverValues = received;
        Plugin.Settings.ShowServerSettings(received);
        if (Plugin.DebugEnabled)
            Plugin.Log.LogDebug("Applied the server's PiercingCrossbows settings.");
    }

    private static void ReceiveRejection(ZRpc rpc, string message)
    {
        if (IsCurrentServer(rpc))
            Plugin.Log.LogWarning(message);
    }

    private static bool IsCurrentServer(ZRpc rpc) => Plugin.ServerSyncReady
        && ReferenceEquals(serverConnection, rpc)
        && ReferenceEquals(clientNetwork, ZNet.instance);

    private static void AfterDisconnect(ZNetPeer peer)
    {
        if (ReferenceEquals(peer.m_rpc, serverConnection))
            ClearClient();
    }

    private static void AfterNetworkDestroyed(ZNet __instance)
    {
        if (ReferenceEquals(__instance, clientNetwork))
            ClearClient();
    }

    private static void ClearClient()
    {
        bool wasRemote = serverValues.HasValue;
        clientNetwork = null;
        serverConnection = null;
        serverValues = null;
        if (wasRemote)
            Plugin.Settings?.ShowServerSettings(null);
    }

    internal static void Stop()
    {
        ClearClient();
        compatibleClients = new ConditionalWeakTable<ZRpc, CompatibleClient>();
        Interlocked.Exchange(ref dirty, 0);
    }

    internal static void MarkChanged() => Interlocked.Exchange(ref dirty, 1);

    internal static void PublishChanges()
    {
        if (Volatile.Read(ref dirty) == 0 || Interlocked.Exchange(ref dirty, 0) == 0)
            return;

        var network = ZNet.instance;
        if (!Plugin.ServerSyncReady || ReferenceEquals(network, null) || !network.IsServer())
            return;

        ZPackage packet = null;
        foreach (var peer in network.GetPeers())
        {
            if (!peer.IsReady() || !compatibleClients.TryGetValue(peer.m_rpc, out _))
                continue;

            packet ??= Encode(Plugin.Settings.ReadLocal());
            peer.m_rpc.Invoke(SettingsRpc, packet);
        }
    }

    private static ZPackage Encode(SettingsValues values)
    {
        var packet = new ZPackage();
        packet.Write(ProtocolVersion);
        packet.Write(values.Enabled);
        packet.Write(values.ReloadWhileRunning);
        packet.Write(values.ReloadSpeedMultiplier);
        packet.Write(values.PierceAmount);
        packet.Write(values.PierceDamageMultiplier);
        packet.Write(values.DebugLogging);
        return packet;
    }

    private static bool TryDecode(ZPackage packet, out SettingsValues values)
    {
        values = default;
        if (packet == null || packet.Size() - packet.GetPos() != SnapshotBytes || packet.ReadInt() != ProtocolVersion)
            return false;

        var received = new SettingsValues(packet.ReadBool(), packet.ReadBool(), packet.ReadSingle(),
            packet.ReadInt(), packet.ReadSingle(), packet.ReadBool());
        if (received.PierceAmount < -1 || received.ReloadSpeedMultiplier <= 0f
            || received.PierceDamageMultiplier < 0f || !Configuration.IsFinite(received.ReloadSpeedMultiplier)
            || !Configuration.IsFinite(received.PierceDamageMultiplier))
            return false;

        values = received;
        return true;
    }
}
