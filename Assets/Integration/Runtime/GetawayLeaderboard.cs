using System;
using System.Collections.Generic;
using UnityEngine;

namespace Getaway.Integration
{
    [Serializable]
    public sealed class GetawayLeaderboardEntry
    {
        public string PlayerName;
        public int Points;
    }

    [Serializable]
    sealed class GetawayLeaderboardSave
    {
        public List<GetawayLeaderboardEntry> Entries = new List<GetawayLeaderboardEntry>();
    }

    /// <summary>Stores the ten highest local scores so the board works offline and over LAN.</summary>
    public static class GetawayLeaderboard
    {
        const string SaveKey = "Getaway.Leaderboard.v1";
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
            return entries;
        }

        /// <returns>1-based rank if the score enters the top ten; otherwise 0.</returns>
        public static int RecordScore(string playerName, int points)
        {
            if (points <= 0) return 0;

            var entries = LoadTopScores();
            var entry = new GetawayLeaderboardEntry
            {
                PlayerName = string.IsNullOrWhiteSpace(playerName) ? "Player" : playerName.Trim(),
                Points = points
            };
            entries.Add(entry);
            entries.Sort((a, b) => b.Points.CompareTo(a.Points));

            int rank = entries.IndexOf(entry) + 1;
            if (entries.Count > MaxEntries) entries.RemoveRange(MaxEntries, entries.Count - MaxEntries);

            PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(new GetawayLeaderboardSave { Entries = entries }));
            PlayerPrefs.Save();
            return rank <= MaxEntries ? rank : 0;
        }
    }
}
