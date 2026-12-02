using System;
using System.Collections.Generic;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Application.Network;
using FFXIVClientStructs.FFXIV.Client.Network;

namespace XIVoteck;

/// <summary>Keeps a rolling in-memory buffer of recent zone packets (both directions).</summary>
public sealed unsafe class PacketRecorder : IDisposable
{
    public sealed record Packet(long Index, DateTime Time, string Direction, ushort Opcode, uint TargetId, byte[] Data);

    // Bytes copied per packet, starting at the IPC header (0x10 bytes) for downstream packets.
    public const int DumpSize = 0x400;
    private static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(120);
    private const int MaxCount = 30000;

    private readonly Hook<PacketDispatcher.Delegates.OnReceivePacket> down;
    private readonly Hook<ZoneClient.Delegates.SendPacket> up;
    private readonly Queue<Packet> packets = new();
    private readonly object gate = new();
    private readonly IPluginLog log;
    private long nextIndex;

    public PacketRecorder(IGameInteropProvider interop, IPluginLog log)
    {
        this.log = log;
        this.down = interop.HookFromAddress<PacketDispatcher.Delegates.OnReceivePacket>(
            (nint)PacketDispatcher.StaticVirtualTablePointer->OnReceivePacket, this.OnReceiveDetour);
        this.up = interop.HookFromAddress<ZoneClient.Delegates.SendPacket>(
            (nint)ZoneClient.MemberFunctionPointers.SendPacket, this.OnSendDetour);
        this.down.Enable();
        this.up.Enable();
    }

    public List<Packet> Snapshot(DateTime from, DateTime to)
    {
        lock (this.gate)
        {
            var list = new List<Packet>();
            foreach (var p in this.packets)
                if (p.Time >= from && p.Time <= to) list.Add(p);
            return list;
        }
    }

    private void OnReceiveDetour(PacketDispatcher* thisPtr, uint targetId, nint packet)
    {
        try
        {
            this.Record("down", *(ushort*)(packet + 2), targetId, packet);
        }
        catch (Exception e)
        {
            this.log.Error(e, "recv record failed");
        }

        this.down.Original(thisPtr, targetId, packet);
    }

    private bool OnSendDetour(ZoneClient* thisPtr, nint packet, uint a3, uint a4, bool a5)
    {
        try
        {
            this.Record("up", *(ushort*)packet, 0, packet);
        }
        catch (Exception e)
        {
            this.log.Error(e, "send record failed");
        }

        return this.up.Original(thisPtr, packet, a3, a4, a5);
    }

    /// <summary>
    /// Fired for downstream ActorControl-style packets with category 0x6D (DirectorUpdate) whose
    /// command is 0x400000xx. Args are param1..param6 (param1 = director id, param2 = command).
    /// Detected by content rather than opcode, so it survives opcode reshuffles between patches.
    /// </summary>
    public event Action<uint[]>? DirectorUpdate;

    /// <summary>Keep the rolling packet history (developer mode). When off, packets are only parsed.</summary>
    public bool KeepHistory
    {
        get => this.keepHistory;
        set
        {
            this.keepHistory = value;
            if (!value) lock (this.gate) this.packets.Clear();
        }
    }

    private bool keepHistory;

    private void Record(string dir, ushort opcode, uint targetId, nint packet)
    {
        // ReadProcessMemory-backed read: never faults if the buffer ends before DumpSize.
        // Without history only the DirectorUpdate header (IPC header + category + 6 params) is needed.
        var data = ReadSafe(packet, this.keepHistory ? DumpSize : 0x30);
        if (dir == "down" && data.Length >= 0x30 && BitConverter.ToUInt16(data, 0x10) == 0x6D)
        {
            var args = new uint[6];
            for (var i = 0; i < 6; i++) args[i] = BitConverter.ToUInt32(data, 0x14 + (i * 4));
            if ((args[1] & 0xFFFFFF00) == 0x40000000) this.DirectorUpdate?.Invoke(args);
        }

        if (!this.keepHistory) return;

        var now = DateTime.Now;
        lock (this.gate)
        {
            this.packets.Enqueue(new Packet(++this.nextIndex, now, dir, opcode, targetId, data));
            while (this.packets.Count > MaxCount || (this.packets.Count > 0 && now - this.packets.Peek().Time > MaxAge))
                this.packets.Dequeue();
        }
    }

    public static byte[] ReadSafe(nint address, int size)
    {
        if (address == 0) return [];
        if (Dalamud.SafeMemory.ReadBytes(address, size, out var bytes)) return bytes;
        // Fall back to progressively smaller reads near the end of a mapped region.
        for (var s = size / 2; s >= 0x20; s /= 2)
            if (Dalamud.SafeMemory.ReadBytes(address, s, out bytes)) return bytes;
        return [];
    }

    public void Dispose()
    {
        this.down.Dispose();
        this.up.Dispose();
    }
}
