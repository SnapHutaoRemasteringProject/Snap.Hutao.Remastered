// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Google.Protobuf;
using Snap.Hutao.Remastered.Core.Protobuf;
using System.Collections.Immutable;

namespace Snap.Hutao.Remastered.Service.Yae.Quest;

/// <summary>
/// Extracts completed parent quest ids from <c>FinishedParentQuestNotify</c>.
///
/// The parser is field-number agnostic.  It discovers the id/child-list/state
/// fields from the game's stable relation:
///
///     childQuestId / 100 == parentQuestId
///
/// The <c>is_finished</c> bool is then the bool field whose true values
/// correlate with parents whose children are finished.
///
/// The optional <c>MainQuest.Id</c> set and chapter quest id set from the
/// project metadata are used as a tie-breaker and as a fallback when the id
/// relation changes, so a new game version only needs a new CmdID.
/// </summary>
public static class QuestParser
{
    private const int MaxDepth = 8;

    public static ImmutableArray<uint> ParseCompletedParentQuestIds(
        IReadOnlyList<ByteString> parentQuestListPackets,
        IReadOnlySet<uint>? knownParentQuestIds = null,
        IReadOnlySet<uint>? knownChapterQuestIds = null)
    {
        List<ProtoNode> parents = [];
        foreach (ByteString packet in parentQuestListPackets)
        {
            parents.AddRange(CollectPacketItems(packet));
        }

        (int parentIdField, int childListField, int childIdField) = DiscoverChildParentRelation(
            parents, knownParentQuestIds, knownChapterQuestIds);
        if (parentIdField is 0)
        {
            return [];
        }

        List<ProtoNode> childEntries = [];
        if (childListField is not 0)
        {
            foreach (ProtoNode parent in parents)
            {
                if (parent.Messages.TryGetValue(childListField, out List<ProtoNode>? childList))
                {
                    childEntries.AddRange(childList);
                }
            }
        }

        int childStateField = childIdField is 0 ? 0 : DiscoverStateField(childEntries, childIdField);
        int finishedField = DiscoverFinishedField(
            parents, parentIdField, childListField, childStateField, knownParentQuestIds);
        if (finishedField is 0)
        {
            return [];
        }

        HashSet<uint> completedParents = [];
        foreach (ProtoNode parent in parents)
        {
            uint parentId = FirstUInt(parent.Varints, parentIdField);
            if (parentId is 0)
            {
                continue;
            }

            if (FirstUInt(parent.Varints, finishedField) is not 0)
            {
                completedParents.Add(parentId);
            }
        }

        return [.. completedParents.Order()];
    }

    private static List<ProtoNode> CollectPacketItems(ByteString bytes)
    {
        ProtoNode root = ParseNode(bytes, 0);
        return [.. root.Messages.Values.SelectMany(static list => list)];
    }

    private static (int ParentIdField, int ChildListField, int ChildIdField) DiscoverChildParentRelation(
        List<ProtoNode> parents,
        IReadOnlySet<uint>? knownParentQuestIds,
        IReadOnlySet<uint>? knownChapterQuestIds)
    {
        Dictionary<(int ParentField, int ChildListField, int ChildIdField), RelationCandidate> candidates = [];
        int parentsWithChildren = 0;

        for (int index = 0; index < parents.Count; index++)
        {
            ProtoNode parent = parents[index];
            if (parent.Messages.Count is 0)
            {
                continue;
            }

            parentsWithChildren++;
            foreach ((int parentField, List<ulong> parentValues) in parent.Varints)
            {
                foreach (ulong parentValue in parentValues)
                {
                    if (parentValue is 0 || parentValue > uint.MaxValue)
                    {
                        continue;
                    }

                    uint parentValue32 = (uint)parentValue;
                    bool parentInMetadata = knownParentQuestIds?.Contains(parentValue32) == true;

                    foreach ((int childListField, List<ProtoNode> children) in parent.Messages)
                    {
                        foreach (ProtoNode child in children)
                        {
                            foreach ((int childField, List<ulong> childValues) in child.Varints)
                            {
                                foreach (ulong childValue in childValues)
                                {
                                    if (childValue is 0 || childValue > uint.MaxValue)
                                    {
                                        continue;
                                    }

                                    if (childValue / 100 != parentValue)
                                    {
                                        continue;
                                    }

                                    (int, int, int) key = (parentField, childListField, childField);
                                    if (!candidates.TryGetValue(key, out RelationCandidate? candidate))
                                    {
                                        candidate = new();
                                        candidates[key] = candidate;
                                    }

                                    candidate.Parents.Add(index);
                                    candidate.RelationHits++;

                                    if (parentInMetadata)
                                    {
                                        candidate.MetadataHits++;
                                    }

                                    uint childValue32 = (uint)childValue;
                                    if (knownParentQuestIds?.Contains(childValue32 / 100) == true)
                                    {
                                        candidate.MetadataHits++;
                                    }

                                    if (knownChapterQuestIds?.Contains(childValue32) == true)
                                    {
                                        candidate.MetadataHits++;
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        if (parentsWithChildren >= 2)
        {
            KeyValuePair<(int ParentField, int ChildListField, int ChildIdField), RelationCandidate> best = candidates
                .OrderByDescending(static pair => pair.Value.Parents.Count)
                .ThenByDescending(static pair => pair.Value.MetadataHits)
                .ThenByDescending(static pair => pair.Value.RelationHits)
                .FirstOrDefault();

            if (best.Value is not null &&
                best.Value.Parents.Count >= 2 &&
                best.Value.Parents.Count >= parentsWithChildren * 0.8)
            {
                return best.Key;
            }
        }

        // Metadata fallback: the relation may be broken by a new id encoding,
        // but MainQuest/Chapter still knows which values are quest ids.
        if (knownParentQuestIds is not { Count: > 0 })
        {
            return (0, 0, 0);
        }

        Dictionary<int, int> parentFieldHits = [];
        foreach (ProtoNode parent in parents)
        {
            foreach ((int field, List<ulong> values) in parent.Varints)
            {
                foreach (ulong value in values)
                {
                    if (value is > 0 and <= uint.MaxValue && knownParentQuestIds.Contains((uint)value))
                    {
                        parentFieldHits[field] = parentFieldHits.GetValueOrDefault(field) + 1;
                    }
                }
            }
        }

        KeyValuePair<int, int> bestParentField = parentFieldHits
            .Where(static pair => pair.Value >= 2)
            .OrderByDescending(static pair => pair.Value)
            .FirstOrDefault();

        if (bestParentField.Value is 0)
        {
            return (0, 0, 0);
        }

        Dictionary<(int ChildListField, int ChildIdField), int> childFieldHits = [];
        foreach (ProtoNode parent in parents)
        {
            foreach ((int childListField, List<ProtoNode> children) in parent.Messages)
            {
                foreach (ProtoNode child in children)
                {
                    foreach ((int childIdField, List<ulong> values) in child.Varints)
                    {
                        foreach (ulong value in values)
                        {
                            if (value is 0 or > uint.MaxValue)
                            {
                                continue;
                            }

                            uint value32 = (uint)value;
                            if (knownParentQuestIds.Contains(value32 / 100) ||
                                knownChapterQuestIds?.Contains(value32) == true)
                            {
                                (int, int) key = (childListField, childIdField);
                                childFieldHits[key] = childFieldHits.GetValueOrDefault(key) + 1;
                            }
                        }
                    }
                }
            }
        }

        KeyValuePair<(int ChildListField, int ChildIdField), int> bestChildField = childFieldHits
            .Where(static pair => pair.Value >= 2)
            .OrderByDescending(static pair => pair.Value)
            .FirstOrDefault();

        if (bestChildField.Value is 0)
        {
            return (bestParentField.Key, 0, 0);
        }

        return (bestParentField.Key, bestChildField.Key.ChildListField, bestChildField.Key.ChildIdField);
    }

    private sealed class RelationCandidate
    {
        public HashSet<int> Parents { get; } = [];

        public int RelationHits { get; set; }

        public int MetadataHits { get; set; }
    }

    private static int DiscoverStateField(List<ProtoNode> entries, int idField)
    {
        if (entries.Count is 0)
        {
            return 0;
        }

        Dictionary<int, int> inRange = [];
        HashSet<int> allSmall = [];
        HashSet<int> rejected = [];

        foreach (ProtoNode entry in entries)
        {
            foreach ((int field, List<ulong> values) in entry.Varints)
            {
                if (field == idField)
                {
                    continue;
                }

                foreach (ulong value in values)
                {
                    if (value > 4)
                    {
                        rejected.Add(field);
                        allSmall.Remove(field);
                        continue;
                    }

                    if (!rejected.Contains(field))
                    {
                        allSmall.Add(field);
                    }

                    if (value is >= 2 and <= 4)
                    {
                        inRange[field] = inRange.GetValueOrDefault(field) + 1;
                    }
                }
            }
        }

        int bestField = 0;
        int bestCount = 1;
        foreach ((int field, int count) in inRange)
        {
            if (!allSmall.Contains(field) || count <= bestCount)
            {
                continue;
            }

            bestField = field;
            bestCount = count;
        }

        return bestField;
    }

    private static int DiscoverFinishedField(
        List<ProtoNode> parents,
        int parentIdField,
        int childListField,
        int childStateField,
        IReadOnlySet<uint>? knownParentQuestIds)
    {
        if (parentIdField is 0)
        {
            return 0;
        }

        HashSet<int> boolCandidates = [];
        HashSet<int> rejected = [];
        foreach (ProtoNode parent in parents)
        {
            foreach ((int field, List<ulong> values) in parent.Varints)
            {
                if (field == parentIdField)
                {
                    continue;
                }

                if (values.All(static value => value <= 1))
                {
                    if (!rejected.Contains(field))
                    {
                        boolCandidates.Add(field);
                    }
                }
                else
                {
                    rejected.Add(field);
                    boolCandidates.Remove(field);
                }
            }
        }

        if (boolCandidates.Count is 0)
        {
            return 0;
        }

        if (childListField is 0 || childStateField is 0)
        {
            return DiscoverFinishedFieldByTrueRatio(parents, parentIdField, boolCandidates, knownParentQuestIds);
        }

        int bestField = 0;
        double bestScore = 0;

        foreach (int candidate in boolCandidates)
        {
            double trueSum = 0, falseSum = 0;
            int trueCount = 0, falseCount = 0;

            foreach (ProtoNode parent in parents)
            {
                if (!parent.Messages.TryGetValue(childListField, out List<ProtoNode>? childList))
                {
                    continue;
                }

                List<ProtoNode> children = [.. childList.Where(child => child.Varints.ContainsKey(childStateField))];
                if (children.Count is 0)
                {
                    continue;
                }

                double finished = 0;
                foreach (ProtoNode child in children)
                {
                    if (FirstUInt(child.Varints, childStateField) is 3)
                    {
                        finished++;
                    }
                }

                double ratio = finished / children.Count;
                if (FirstUInt(parent.Varints, candidate) is not 0)
                {
                    trueSum += ratio;
                    trueCount++;
                }
                else
                {
                    falseSum += ratio;
                    falseCount++;
                }
            }

            if (trueCount is 0)
            {
                continue;
            }

            double trueAverage = trueSum / trueCount;
            double falseAverage = falseCount > 0 ? falseSum / falseCount : 0;
            double score = trueAverage - falseAverage;

            if (score > bestScore)
            {
                bestScore = score;
                bestField = candidate;
            }
        }

        return bestScore >= 0.2 ? bestField : 0;
    }

    private static int DiscoverFinishedFieldByTrueRatio(
        List<ProtoNode> parents,
        int parentIdField,
        HashSet<int> boolCandidates,
        IReadOnlySet<uint>? knownParentQuestIds)
    {
        int bestField = 0;
        double bestRatio = 0;

        foreach (int candidate in boolCandidates)
        {
            int total = 0;
            int trueCount = 0;

            foreach (ProtoNode parent in parents)
            {
                uint parentId = FirstUInt(parent.Varints, parentIdField);
                if (parentId is 0)
                {
                    continue;
                }

                if (knownParentQuestIds is { Count: > 0 } && !knownParentQuestIds.Contains(parentId))
                {
                    continue;
                }

                total++;
                if (FirstUInt(parent.Varints, candidate) is not 0)
                {
                    trueCount++;
                }
            }

            if (total is 0 || trueCount is 0)
            {
                continue;
            }

            double ratio = (double)trueCount / total;
            if (ratio > bestRatio)
            {
                bestRatio = ratio;
                bestField = candidate;
            }
        }

        return bestRatio >= 0.5 ? bestField : 0;
    }

    private static uint FirstUInt(Dictionary<int, List<ulong>> values, int field)
    {
        if (field is 0 || !values.TryGetValue(field, out List<ulong>? list) || list.Count is 0)
        {
            return 0;
        }

        ulong value = list[0];
        return value > uint.MaxValue ? 0 : (uint)value;
    }

    private static ProtoNode ParseNode(ByteString bytes, int depth)
    {
        ProtoNode node = new();
        using CodedInputStream stream = bytes.CreateCodedInput();

        while (stream.TryReadTag(out uint tag))
        {
            int field = WireFormat.GetTagFieldNumber(tag);
            switch (WireFormat.GetTagWireType(tag))
            {
                case WireFormat.WireType.Varint:
                    {
                        ulong value = stream.ReadUInt64();
                        if (!node.Varints.TryGetValue(field, out List<ulong>? list))
                        {
                            list = [];
                            node.Varints[field] = list;
                        }

                        list.Add(value);
                        break;
                    }

                case WireFormat.WireType.LengthDelimited:
                    {
                        ByteString payload = stream.ReadBytes();
                        if (depth < MaxDepth && TryParseNode(payload, depth + 1, out ProtoNode? child))
                        {
                            if (!node.Messages.TryGetValue(field, out List<ProtoNode>? list))
                            {
                                list = [];
                                node.Messages[field] = list;
                            }

                            list.Add(child);
                        }

                        break;
                    }

                case WireFormat.WireType.Fixed32:
                    _ = stream.ReadFixed32();
                    break;

                case WireFormat.WireType.Fixed64:
                    _ = stream.ReadFixed64();
                    break;

                default:
                    stream.SkipLastField();
                    break;
            }
        }

        return node;
    }

    private static bool TryParseNode(ByteString bytes, int depth, [NotNullWhen(true)] out ProtoNode? node)
    {
        try
        {
            node = ParseNode(bytes, depth);
            return node.Varints.Count > 0 || node.Messages.Count > 0;
        }
        catch (InvalidProtocolBufferException)
        {
            node = default;
            return false;
        }
    }

    private sealed class ProtoNode
    {
        public Dictionary<int, List<ulong>> Varints { get; } = [];
        public Dictionary<int, List<ProtoNode>> Messages { get; } = [];
    }
}
