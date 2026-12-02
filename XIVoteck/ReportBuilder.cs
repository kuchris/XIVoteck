using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace XIVoteck;

public static class ReportBuilder
{
    private sealed record Needle(string Label, string Kind, byte[] Bytes);

    public static (string Text, int Hits) Build(PendingReport p, List<PacketRecorder.Packet> packets, List<Plugin.GameEvent> events)
    {
        var sb = new StringBuilder();
        sb.AppendLine("XIVoteck vote probe report");
        sb.AppendLine($"Trigger time: {p.Time:yyyy-MM-dd HH:mm:ss.fff}");
        sb.AppendLine("NOTE: contains party members' names and IDs. Remove them before sharing publicly.");
        sb.AppendLine();

        sb.AppendLine("== Triggers ==");
        foreach (var r in p.Reasons) sb.AppendLine("  " + r);
        sb.AppendLine();

        sb.AppendLine("== Vote UI values at trigger ==");
        foreach (var a in p.AddonValues) sb.AppendLine("  " + a);
        sb.AppendLine();

        sb.AppendLine("== Party at trigger ==");
        foreach (var m in p.Party)
            sb.AppendLine($"  {(m.IsSelf ? "*" : " ")} {m.Name} @ {m.World}  contentId=0x{m.ContentId:X16}  entityId=0x{m.EntityId:X8}");
        sb.AppendLine();

        var needles = BuildNeedles(p.Party);

        // ---- scan: packets near the trigger ----
        var nearFrom = p.Time.AddSeconds(-5);
        var nearTo = p.Time.AddSeconds(5);
        var near = packets.Where(x => x.Time >= nearFrom && x.Time <= nearTo).ToList();
        var hits = 0;

        sb.AppendLine("== SCAN: party IDs / names found in packets within ±5s of trigger ==");
        sb.AppendLine("   (look for a packet that contains the target AND another member who is not you)");
        foreach (var pk in near)
        {
            var found = FindAll(pk.Data, needles);
            if (found.Count == 0) continue;
            hits += found.Count;
            sb.AppendLine($"  #{pk.Index} {pk.Time:HH:mm:ss.fff} {pk.Direction} op=0x{pk.Opcode:X4} target=0x{pk.TargetId:X8}:");
            foreach (var f in found) sb.AppendLine($"      +0x{f.Offset:X3} {f.Needle.Kind} of {f.Needle.Label}");
        }

        sb.AppendLine();

        sb.AppendLine("== SCAN: party IDs / names found in vote agents ==");
        foreach (var (label, list) in new[] { ("at trigger", p.AgentsAtTrigger), ("+3s", p.AgentsAfter) })
        foreach (var ag in list)
        {
            var found = FindAll(ag.Bytes, needles);
            sb.AppendLine($"  [{label}] {ag.Name} active={ag.Active}: {(found.Count == 0 ? "no matches" : "")}");
            foreach (var f in found) sb.AppendLine($"      +0x{f.Offset:X3} {f.Needle.Kind} of {f.Needle.Label}");
        }

        sb.AppendLine();

        // ---- opcode overview: which opcodes only appear near the trigger ----
        var before = packets.Where(x => x.Time < nearFrom).GroupBy(x => (x.Direction, x.Opcode)).ToDictionary(g => g.Key, g => g.Count());
        sb.AppendLine("== Opcodes seen within ±5s that did NOT appear in the 55s before (strong candidates) ==");
        foreach (var g in near.GroupBy(x => (x.Direction, x.Opcode)).Where(g => !before.ContainsKey(g.Key)))
            sb.AppendLine($"  {g.Key.Direction} op=0x{g.Key.Opcode:X4} count={g.Count()} first=#{g.First().Index}");
        sb.AppendLine();

        sb.AppendLine("== Events (addon / log message / chat) from 60s before trigger ==");
        foreach (var e in events)
            sb.AppendLine($"  {e.Time:HH:mm:ss.fff} [{e.Kind}] {e.Text}");
        sb.AppendLine();

        sb.AppendLine("== Vote agents raw memory ==");
        foreach (var (label, list) in new[] { ("at trigger", p.AgentsAtTrigger), ("+3s", p.AgentsAfter) })
        foreach (var ag in list)
        {
            sb.AppendLine($"  [{label}] {ag.Name} active={ag.Active}");
            HexDump(sb, ag.Bytes, ag.Bytes.Length);
        }

        sb.AppendLine();

        sb.AppendLine("== Packets within ±5s of trigger (raw, first 0x200 bytes; downstream starts with 0x10-byte IPC header) ==");
        foreach (var pk in near)
        {
            sb.AppendLine($"  #{pk.Index} {pk.Time:HH:mm:ss.fff} {pk.Direction} op=0x{pk.Opcode:X4} target=0x{pk.TargetId:X8}");
            HexDump(sb, pk.Data, 0x200);
        }

        sb.AppendLine();
        sb.AppendLine("== All packet headers in the 60s window ==");
        foreach (var pk in packets)
            sb.AppendLine($"  #{pk.Index} {pk.Time:HH:mm:ss.fff} {pk.Direction} op=0x{pk.Opcode:X4} target=0x{pk.TargetId:X8}");

        return (sb.ToString(), hits);
    }

    private static List<Needle> BuildNeedles(List<PartyEntry> party)
    {
        var list = new List<Needle>();
        foreach (var m in party)
        {
            var label = m.IsSelf ? $"{m.Name} (YOU)" : m.Name;
            if (m.ContentId != 0) list.Add(new Needle(label, "contentId", BitConverter.GetBytes(m.ContentId)));
            if (m.EntityId != 0 && m.EntityId != 0xE0000000) list.Add(new Needle(label, "entityId", BitConverter.GetBytes(m.EntityId)));
            if (!string.IsNullOrEmpty(m.Name)) list.Add(new Needle(label, "name", Encoding.UTF8.GetBytes(m.Name)));
        }

        return list;
    }

    private static List<(int Offset, Needle Needle)> FindAll(byte[] hay, List<Needle> needles)
    {
        var res = new List<(int, Needle)>();
        foreach (var n in needles)
        {
            var span = hay.AsSpan();
            var start = 0;
            while (start < hay.Length)
            {
                var idx = span[start..].IndexOf(n.Bytes);
                if (idx < 0) break;
                res.Add((start + idx, n));
                start += idx + 1;
            }
        }

        return res.OrderBy(r => r.Item1).ToList();
    }

    private static void HexDump(StringBuilder sb, byte[] data, int max)
    {
        var len = Math.Min(data.Length, max);
        for (var i = 0; i < len; i += 16)
        {
            var row = data.AsSpan(i, Math.Min(16, len - i));
            var hex = string.Join(" ", row.ToArray().Select(b => b.ToString("X2")));
            var ascii = new string(row.ToArray().Select(b => b is >= 0x20 and < 0x7F ? (char)b : '.').ToArray());
            sb.AppendLine($"      {i:X4}: {hex,-47}  {ascii}");
        }
    }
}
