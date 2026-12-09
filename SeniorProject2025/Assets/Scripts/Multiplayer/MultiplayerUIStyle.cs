using TMPro;
using UnityEngine;

/// <summary>
/// The game's own UI look (button sprites, colours and fonts) for the co-op UI that's built in code.
/// Lives at Resources/Multiplayer/MultiplayerUIStyle so the menu, toasts and nameplates can load it
/// in any scene. Edit that asset in the Inspector to restyle the co-op UI.
/// </summary>
[CreateAssetMenu(menuName = "Clocked In/Multiplayer UI Style", fileName = "MultiplayerUIStyle")]
public class MultiplayerUIStyle : ScriptableObject
{
    [Header("Buttons (same as the main menu buttons)")]
    public Sprite buttonSprite;
    public Sprite buttonHighlightSprite;
    public Color buttonColor = new Color(1f, 0.23f, 0f, 1f);
    public Color buttonTextColor = Color.white;

    [Header("Fonts")]
    [Tooltip("Buttons, labels, room codes, nameplates (needs digits)")]
    public TMP_FontAsset mainFont;
    [Tooltip("Big titles only (this font has no digits)")]
    public TMP_FontAsset titleFont;

    [Header("Panels")]
    public Color panelColor = new Color(0.05f, 0.07f, 0.12f, 0.94f);
    public Color accentColor = new Color(1f, 0.23f, 0f, 1f);

    [Header("Sounds")]
    [Tooltip("Picking up a cash pile in co-op")]
    public AudioClip cashPickupSound;

    [Header("Crime stopped results")]
    public AudioClip resultsWin;      // the card arrives
    public AudioClip resultsBigWin;   // ...for a tier 3 or 4 crime
    public AudioClip resultsTick;     // each row, and the numbers counting up
    public AudioClip resultsXP;       // XP starts counting
    public AudioClip resultsCash;     // credits land
    public AudioClip resultsLevelUp;  // the XP bar rolls over
    public AudioClip resultsClose;    // CONTINUE

    [Header("Races (models for the elf/goblin and orc players)")]
    public GameObject raceElfModel;
    public GameObject raceOrcModel;

    private static MultiplayerUIStyle cached;

    /// <summary>The style asset, or a plain built-in fallback if it's missing.</summary>
    public static MultiplayerUIStyle Current
    {
        get
        {
            if (cached == null)
            {
                cached = Resources.Load<MultiplayerUIStyle>("Multiplayer/MultiplayerUIStyle");
                if (cached == null)
                    cached = CreateInstance<MultiplayerUIStyle>();
            }
            return cached;
        }
    }
}
