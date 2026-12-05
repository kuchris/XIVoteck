using System;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Network;

namespace XIVoteck;

/// <summary>
/// Watches incoming zone packets for DirectorUpdate messages (ActorControl category 0x6D) whose
/// command is 0x400000xx. Matched by content rather than opcode, so it survives opcode reshuffles
/// between patches. Only the first 0x30 bytes of each packet are read.
/// </summary>
public sealed unsafe class DirectorUpdateHook : IDisposable
{
    private const int HeaderSize = 0x30; // 0x10 IPC header + category + 6 params

    private readonly Hook<PacketDispatcher.Delegates.OnReceivePacket> hook;
    private readonly IPluginLog log;

    public DirectorUpdateHook(IGameInteropProvider interop, IPluginLog log)
    {
        this.log = log;
        this.hook = interop.HookFromAddress<PacketDispatcher.Delegates.OnReceivePacket>(
            (nint)PacketDispatcher.StaticVirtualTablePointer->OnReceivePacket, this.Detour);
        this.hook.Enable();
    }

    /// <summary>Args are param1..param6 (param1 = director id, param2 = command).</summary>
    public event Action<uint[]>? DirectorUpdate;

    private void Detour(PacketDispatcher* thisPtr, uint targetId, nint packet)
    {
        try
        {
            this.Inspect(packet);
        }
        catch (Exception e)
        {
            this.log.Error(e, "packet inspect failed");
        }

        this.hook.Original(thisPtr, targetId, packet);
    }

    private void Inspect(nint packet)
    {
        if (packet == 0) return;

        // ReadProcessMemory-backed read: never faults if the buffer is shorter than expected.
        if (!Dalamud.SafeMemory.ReadBytes(packet, HeaderSize, out var data) || data.Length < HeaderSize) return;
        if (BitConverter.ToUInt16(data, 0x10) != 0x6D) return;

        var args = new uint[6];
        for (var i = 0; i < 6; i++) args[i] = BitConverter.ToUInt32(data, 0x14 + (i * 4));
        if ((args[1] & 0xFFFFFF00) == 0x40000000) this.DirectorUpdate?.Invoke(args);
    }

    public void Dispose() => this.hook.Dispose();
}
