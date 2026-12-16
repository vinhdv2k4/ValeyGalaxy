using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using UnityEngine;

/// <summary>
/// A Data/Monsters entry (Monster.parseMonsterInfo): health / damage / min coins / max coins / glider /
/// random-move duration / drops / resilience / jitteriness / chase distance / speed / miss chance /
/// mine monster / experience / display name.
/// </summary>
internal sealed class MonsterData
{
    internal readonly struct Drop
    {
        public readonly int ObjectId;
        public readonly float Chance;
        public Drop(int objectId, float chance) { ObjectId = objectId; Chance = chance; }
    }

    public string Name;
    public int Health, Damage, Resilience, Speed, Experience;
    /// <summary>moveTowardPlayerThreshold (tiles, -1 for always) and durationOfRandomMovements (ms).</summary>
    public int Threshold, RandomMoveDuration;
    public bool Glider, MineMonster;
    public double MissChance, Jitteriness;
    public Drop[] Drops = new Drop[0];

    private static Dictionary<string, MonsterData> all;

    internal static MonsterData For(string name)
    {
        all ??= Load();
        return name != null && all.TryGetValue(name, out var data) ? data : null;
    }

    private static Dictionary<string, MonsterData> Load()
    {
        var result = new Dictionary<string, MonsterData>();
        var asset = Resources.Load<TextAsset>("Data/Monsters");
        if (asset == null) return result;
        var raw = JsonConvert.DeserializeObject<Dictionary<string, string>>(asset.text);
        foreach (var pair in raw ?? new Dictionary<string, string>())
        {
            string[] fields = pair.Value.Split('/');
            if (fields.Length < 14) continue;
            int Int(int index) => int.TryParse(fields[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : 0;
            double Double(int index) => double.TryParse(fields[index], NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : 0;
            var drops = new List<Drop>();
            string[] dropFields = fields[6].Split(' ');
            for (int i = 0; i + 1 < dropFields.Length; i += 2)
                if (int.TryParse(dropFields[i], out int id) &&
                    float.TryParse(dropFields[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out float chance))
                    drops.Add(new Drop(id, chance));
            result[pair.Key] = new MonsterData
            {
                Name = pair.Key, Health = Int(0), Damage = Int(1), Glider = fields[4] == "true",
                RandomMoveDuration = Int(5), Drops = drops.ToArray(), Resilience = Int(7), Jitteriness = Double(8),
                Threshold = Int(9), Speed = Int(10), MissChance = Double(11), MineMonster = fields[12] == "true",
                Experience = Int(13)
            };
        }
        return result;
    }
}
