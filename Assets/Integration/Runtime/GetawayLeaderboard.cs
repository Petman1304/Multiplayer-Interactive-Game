using System;
using System.Collections.Generic;
using UnityEngine;

namespace Getaway.Integration
{
    [Serializable]
    public sealed class GetawayLeaderboardEntry
    {
        public string TeamName;
        public int Points;
    }

    [Serializable]
    sealed class GetawayLeaderboardSave
    {
        public List<GetawayLeaderboardEntry> Entries = new List<GetawayLeaderboardEntry>();
    }

    /// <summary>Stores the ten highest local crew-pair scores so the board works offline and over LAN.</summary>
    public static class GetawayLeaderboard
    {
        const string SaveKey = "Getaway.Leaderboard.Pairs.v2";
        const string LegacySaveKey = "Getaway.Leaderboard.v1";
        public const int MaxEntries = 10;

        public static List<GetawayLeaderboardEntry> LoadTopScores()
        {
            string json = PlayerPrefs.GetString(SaveKey, string.Empty);
            if (string.IsNullOrEmpty(json)) return new List<GetawayLeaderboardEntry>();

            var save = JsonUtility.FromJson<GetawayLeaderboardSave>(json);
            var entries = save != null && save.Entries != null
                ? save.Entries
                : new List<GetawayLeaderboardEntry>();
            entries.RemoveAll(entry => entry == null);
            entries.Sort((a, b) => b.Points.CompareTo(a.Points));
            if (entries.Count > MaxEntries)
            {
                entries.RemoveRange(MaxEntries, entries.Count - MaxEntries);
                Save(entries);
            }
            return entries;
        }

        /// <returns>1-based rank if the score enters the top ten; otherwise 0.</returns>
        public static int RecordScore(string teamName, int points)
        {
            if (points <= 0) return 0;

            var entries = LoadTopScores();
            teamName = string.IsNullOrWhiteSpace(teamName) ? "Crew" : teamName.Trim();
            var entry = new GetawayLeaderboardEntry { TeamName = teamName, Points = points };
            entries.Add(entry);
            entries.Sort((a, b) => b.Points.CompareTo(a.Points));

            int rank = entries.IndexOf(entry) + 1;
            if (entries.Count > MaxEntries) entries.RemoveRange(MaxEntries, entries.Count - MaxEntries);

            Save(entries);
            return rank <= MaxEntries ? rank : 0;
        }

        static void Save(List<GetawayLeaderboardEntry> entries)
        {
            PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(new GetawayLeaderboardSave { Entries = entries }));
            PlayerPrefs.Save();
        }

        public static void Reset()
        {
            PlayerPrefs.DeleteKey(SaveKey);
            PlayerPrefs.DeleteKey(LegacySaveKey);
            PlayerPrefs.Save();
        }
    }
}
