using System.Collections.Generic;
using System.Linq;
using Dorfgemeinschaft.Groups;
using Dorfgemeinschaft.Plugin.Sandbox;
using UnityEngine;

namespace Dorfgemeinschaft.Plugin.Groups;

/// <summary>
/// Moves a group's progress into the running game and reads it back: the state of every reward
/// (<c>RewardLibrary</c>) and the level and counter of every challenge (<c>SessionQuestManager</c>),
/// the same values the game keeps in its own save files. Main thread only.
/// </summary>
internal static class ProgressBridge
{
    /// <summary>The game's state for a new player (the empty multiplayer profile); the group's progress is laid over it.</summary>
    public static GroupProgress? Baseline { get; private set; }

    /// <summary>Notes the new-player state once, as soon as the game has loaded the (empty) profile.</summary>
    public static void CaptureBaseline(string when)
    {
        if (Baseline != null)
        {
            return;
        }

        Baseline = Read(withDeferred: false);
        if (Baseline != null)
        {
            Plugin.Log.LogInfo($"Groups: new-player progress noted {when}: {Baseline.Rewards.Count} rewards, {Baseline.Challenges.Count} challenges.");
        }
    }

    /// <summary>The progress in the game now, with the rewards a running group game has unlocked; null if the game offers none.</summary>
    public static GroupProgress? Capture() => Read(withDeferred: true);

    /// <summary>
    /// Sets the game to exactly this progress, completed from the new-player state for everything
    /// it does not mention, as if the game had loaded it from its save files (but without the
    /// effects a level reached during a game shows). Returns null when it worked, else what failed.
    /// </summary>
    public static string? Apply(GroupProgress target)
    {
        CaptureBaseline("before the first game");
        if (Baseline == null)
        {
            return "the game's challenges and rewards could not be read";
        }

        var full = target.CompletedFrom(Baseline);
        foreach (var manager in Resources.FindObjectsOfTypeAll<SessionQuestManager>())
        {
            var quests = (manager.sessionQuests ?? new List<SessionQuest>()).Where(q => q != null).ToList();

            // A composite challenge hands its level down to its parts; the parts' own values come last.
            foreach (var quest in quests.Where(q => q.compositeParentQuest == null).Concat(quests.Where(q => q.compositeParentQuest != null)))
            {
                if (full.Challenges.TryGetValue((int)quest.id, out var value))
                {
                    // In the order of SessionQuest.LoadFromData; that also fires OnFulfillmentChanged, which a
                    // game still on screen would celebrate.
                    quest.SetCurrentProgress(value.Progress);
                    quest.SetCurrentLevelIndex(value.Level);
                    quest.isPinned = false;
                }
            }

            foreach (var quest in quests)
            {
                manager.UpdateSessionQuestData(quest, save: false);
            }

            manager.UpdateOrder();
        }

        foreach (var library in Resources.FindObjectsOfTypeAll<RewardLibrary>())
        {
            foreach (var reward in library.allRewards ?? new List<SessionQuestReward>())
            {
                if (reward != null && reward.id != null && full.Rewards.TryGetValue(reward.id, out var state))
                {
                    SetRewardState(library, reward, (RewardState)state);
                }
            }
        }

        SandboxState.DeferredRewards.Clear();
        var now = Read(withDeferred: false);
        if (now == null || !now.Equals(full))
        {
            return "the group's progress could not be set up in the game (" + Difference(full, now) + ")";
        }

        return null;
    }

    /// <summary>
    /// A reward unlocked during a group game takes effect at once, as in a game of one's own:
    /// raised to <paramref name="state"/> (never lowered: progress only grows). Returns false for a
    /// reward the game does not know or one that already had this state.
    /// </summary>
    public static bool Unlock(RewardLibrary library, string id, RewardState state)
    {
        var reward = (library.allRewards ?? new List<SessionQuestReward>()).FirstOrDefault(r => r != null && r.id == id);
        if (reward == null || state <= reward.state)
        {
            return false;
        }

        SetRewardState(library, reward, state);
        return true;
    }

    /// <summary>
    /// The cards of the game's rewards screen follow progress by themselves, but show or hide a
    /// challenge only when the game reports it fulfilled; after <see cref="Apply"/> they are told.
    /// </summary>
    public static void RefreshRewardsScreen()
    {
        var menu = MainMenuUi.Instance;
        var cards = menu != null && menu.challengeScreen != null ? menu.challengeScreen.displayBySessionQuest : null;
        if (cards == null)
        {
            return;
        }

        foreach (var card in cards.Values)
        {
            if (card != null)
            {
                card.UpdateFulfillment(null!);
            }
        }
    }

    /// <summary>
    /// Sets a reward's state where the game keeps it: on the reward (read live, e.g. by
    /// <c>QuestTileOption</c>) and in the library's saved states. Directly, not through
    /// <c>UpdateRewardState</c>: that would write the profile's file and tell the achievements.
    /// </summary>
    private static void SetRewardState(RewardLibrary library, SessionQuestReward reward, RewardState state)
    {
        reward.state = state;
        var saved = library.rewardData?.rewards;
        if (saved != null)
        {
            var entry = saved.FirstOrDefault(x => x.id == reward.id);
            if (entry == null)
            {
                saved.Add(new RewardData(reward.id, state));
            }
            else
            {
                entry.SetState(state);
            }
        }
    }

    private static GroupProgress? Read(bool withDeferred)
    {
        var libraries = Resources.FindObjectsOfTypeAll<RewardLibrary>();
        var managers = Resources.FindObjectsOfTypeAll<SessionQuestManager>();
        if (libraries.Length == 0 || managers.Length == 0)
        {
            return null;
        }

        var rewards = new Dictionary<string, int>(System.StringComparer.Ordinal);
        foreach (var library in libraries)
        {
            foreach (var reward in library.allRewards ?? new List<SessionQuestReward>())
            {
                var state = reward != null ? (int)reward.state : -1;
                if (reward != null && GroupProgress.IsRewardId(reward.id) && state >= 0 && state <= GroupProgress.RewardCompleted)
                {
                    rewards[reward.id] = state;
                }
            }
        }

        if (withDeferred)
        {
            foreach (var unlocked in SandboxState.DeferredRewards)
            {
                if (GroupProgress.IsRewardId(unlocked.Key) && unlocked.Value >= 0 && unlocked.Value <= GroupProgress.RewardCompleted)
                {
                    rewards[unlocked.Key] = rewards.TryGetValue(unlocked.Key, out var known) ? System.Math.Max(known, unlocked.Value) : unlocked.Value;
                }
            }
        }

        var challenges = new Dictionary<int, ChallengeProgress>();
        foreach (var manager in managers)
        {
            foreach (var quest in manager.sessionQuests ?? new List<SessionQuest>())
            {
                if (quest == null)
                {
                    continue;
                }

                var value = new ChallengeProgress(quest.CurrentLevelIndex, System.Math.Min(System.Math.Max(quest.currentProgress, 0), GroupProgress.MaxCounter));
                if (GroupProgress.IsChallenge((int)quest.id, value))
                {
                    challenges[(int)quest.id] = value;
                }
            }
        }

        if (rewards.Count > GroupProgress.MaxRewards || challenges.Count > GroupProgress.MaxChallenges)
        {
            return null;
        }

        return new GroupProgress(rewards, challenges);
    }

    private static string Difference(GroupProgress wanted, GroupProgress? actual)
    {
        if (actual == null)
        {
            return "nothing to read";
        }

        foreach (var entry in wanted.Challenges)
        {
            if (!actual.Challenges.TryGetValue(entry.Key, out var value) || value != entry.Value)
            {
                return $"challenge {entry.Key}: level {entry.Value.Level}/{entry.Value.Progress} wanted, {value.Level}/{value.Progress} set";
            }
        }

        foreach (var entry in wanted.Rewards)
        {
            if (!actual.Rewards.TryGetValue(entry.Key, out var value) || value != entry.Value)
            {
                return $"reward {entry.Key}: {entry.Value} wanted, {value} set";
            }
        }

        return "other entries";
    }
}
