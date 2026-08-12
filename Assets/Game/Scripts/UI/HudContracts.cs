using UnityEngine;

namespace HanRiverRPG
{
    /// <summary>
    /// Optional, deliberately small contract between gameplay code and the runtime HUD.
    /// A player presenter can implement this interface without making the HUD depend on
    /// a concrete PlayerCombat or stats implementation.
    /// </summary>
    public interface IPlayerHudDataSource
    {
        string HudDisplayName { get; }
        int HudLevel { get; }

        float HudCurrentHp { get; }
        float HudMaxHp { get; }
        float HudCurrentMp { get; }
        float HudMaxMp { get; }

        bool TryGetSkillHudState(GameActionId action, out SkillHudState state);
    }

    /// <summary>
    /// Presentation-only information for one hotbar slot.
    /// Cooldown values are expressed in seconds.
    /// </summary>
    public struct SkillHudState
    {
        public string DisplayName;
        public Sprite Icon;
        public float CooldownRemaining;
        public float CooldownDuration;
        public bool IsUnlocked;
        public bool HasEnoughResource;

        public float CooldownNormalized
        {
            get
            {
                if (CooldownDuration <= 0f)
                {
                    return 0f;
                }

                return Mathf.Clamp01(CooldownRemaining / CooldownDuration);
            }
        }

        public static SkillHudState Ready(string displayName, Sprite icon = null)
        {
            return new SkillHudState
            {
                DisplayName = displayName,
                Icon = icon,
                CooldownRemaining = 0f,
                CooldownDuration = 0f,
                IsUnlocked = true,
                HasEnoughResource = true
            };
        }
    }
}
