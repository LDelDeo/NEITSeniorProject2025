using TMPro;
using UnityEngine;

/// <summary>
/// Floating level and name, a thin health bar and (up close) money above a teammate's head. Built in code, faces the camera,
/// and only rewrites its text when the values change.
/// </summary>
public class PlayerNameplate : MonoBehaviour
{
    // Kept small and simple: name (with a quiet level tag), a thin health bar, and money only up close
    private const float BarWidth = 0.8f;
    private const float BarHeight = 0.05f;
    private const float HideDistance = 120f;
    private const float MoneyDistance = 25f;  // money only shows when you're near them
    private const float WorldScale = 0.85f;

    private static readonly Color HealthHigh = new Color(0.35f, 0.85f, 0.4f);
    private static readonly Color HealthLow = new Color(0.9f, 0.25f, 0.2f);
    private static readonly Color MoneyColor = new Color(0.75f, 0.95f, 0.75f, 0.9f);

    private NetworkPlayer player;

    private TextMeshPro nameText;
    private TextMeshPro moneyText;
    private TextMeshPro bountyText;
    private bool shownBounty;
    private SpriteRenderer barFill;
    private Transform barFillTransform;

    private string shownName;
    private int shownHealth = -1;
    private int shownMaxHealth = -1;
    private int shownCredits = -1;

    private Camera cachedCamera;
    private Transform visualRoot;

    public static PlayerNameplate Create(NetworkPlayer player)
    {
        // Not parented to the player: the plate shouldn't turn with the body
        GameObject go = new GameObject("Nameplate " + player.OwnerClientId);
        PlayerNameplate plate = go.AddComponent<PlayerNameplate>();
        plate.player = player;
        plate.Build();
        return plate;
    }

    private void Build()
    {
        visualRoot = new GameObject("Visual").transform;
        visualRoot.SetParent(transform, false);
        visualRoot.localScale = Vector3.one * WorldScale;

        nameText = MakeText("Name", 0.26f, 2.4f, FontStyles.Bold);
        nameText.color = player.SlotColor;

        // Health bar: thin, dark background, coloured fill that shrinks from the right
        SpriteRenderer bg = MakeBar("BarBackground", new Color(0f, 0f, 0f, 0.5f), 0);
        bg.transform.localPosition = new Vector3(-BarWidth * 0.5f - 0.015f, 0.1f, 0f);
        bg.transform.localScale = new Vector3(BarWidth + 0.03f, BarHeight + 0.03f, 1f);

        barFill = MakeBar("BarFill", HealthHigh, 1);
        barFillTransform = barFill.transform;
        barFillTransform.localPosition = new Vector3(-BarWidth * 0.5f, 0.1f, -0.001f);
        barFillTransform.localScale = new Vector3(BarWidth, BarHeight, 1f);

        moneyText = MakeText("Money", -0.04f, 1.7f, FontStyles.Normal);
        moneyText.color = MoneyColor;

        // Over the player with the most PvP kills: still the loudest thing, but not huge
        bountyText = MakeText("Bounty", 0.55f, 4.2f, FontStyles.Bold);
        bountyText.text = "BOUNTY";
        bountyText.color = new Color(1f, 0.12f, 0.08f);
        bountyText.outlineWidth = 0.22f;
        bountyText.gameObject.SetActive(false);
    }

    private TextMeshPro MakeText(string name, float y, float fontSize, FontStyles style)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(visualRoot, false);
        go.transform.localPosition = new Vector3(0f, y, 0f);

        TextMeshPro tmp = go.AddComponent<TextMeshPro>();
        TMP_FontAsset font = MultiplayerUIStyle.Current.mainFont;
        if (font != null)
            tmp.font = font;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.alignment = TextAlignmentOptions.Center;
        // Pivot in the middle so the text is centred on the plate, not offset to one side
        tmp.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.rectTransform.sizeDelta = new Vector2(4f, 0.5f);
        tmp.outlineWidth = 0.15f;
        tmp.outlineColor = new Color32(0, 0, 0, 170);
        return tmp;
    }

    private SpriteRenderer MakeBar(string name, Color color, int order)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(visualRoot, false);
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = RuntimeUI.WhiteSprite; // pivot is on the left edge, so scaling X shrinks to the left
        sr.color = color;
        sr.sortingOrder = order;
        sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        sr.receiveShadows = false;
        return sr;
    }

    void LateUpdate()
    {
        if (player == null)
        {
            Destroy(gameObject);
            return;
        }

        // Follows the head bone, so it stays centred over the head (the model's pivot isn't)
        transform.position = player.NameplatePosition;

        if (cachedCamera == null || !cachedCamera.isActiveAndEnabled)
            cachedCamera = Camera.main;
        if (cachedCamera == null)
            return;

        Vector3 toCamera = transform.position - cachedCamera.transform.position;
        bool inRange = toCamera.sqrMagnitude < HideDistance * HideDistance && GameSettings.On(GameSettings.Nameplates);
        if (visualRoot.gameObject.activeSelf != inRange)
            visualRoot.gameObject.SetActive(inRange);
        if (!inRange)
            return;

        // Billboard: same facing as the camera, so text is never mirrored
        transform.rotation = cachedCamera.transform.rotation;

        bool showMoney = toCamera.sqrMagnitude < MoneyDistance * MoneyDistance;
        if (moneyText.gameObject.activeSelf != showMoney)
            moneyText.gameObject.SetActive(showMoney);

        RefreshValues();
    }

    private void RefreshValues()
    {
        bool bounty = Bounty.Holder == player;
        if (bounty != shownBounty)
        {
            shownBounty = bounty;
            bountyText.gameObject.SetActive(bounty);
        }

        // The level as a small grey tag in front of the name
        string name = "<size=70%><color=#BBBBBB>LV " + player.Level.Value + "</color></size>  " + (player.IsDev.Value ? DevTag.Now + " " : "") + player.DisplayName;
        if (name != shownName)
        {
            shownName = name;
            nameText.text = name;
        }

        int health = player.Health.Value;
        int maxHealth = Mathf.Max(1, player.MaxHealth.Value);
        if (health != shownHealth || maxHealth != shownMaxHealth)
        {
            shownHealth = health;
            shownMaxHealth = maxHealth;
            float fraction = Mathf.Clamp01((float)health / maxHealth);
            barFillTransform.localScale = new Vector3(BarWidth * fraction, BarHeight, 1f);
            barFill.color = Color.Lerp(HealthLow, HealthHigh, fraction);
        }

        int credits = player.Credits.Value;
        if (credits != shownCredits)
        {
            shownCredits = credits;
            moneyText.text = "$" + credits.ToString("N0");
        }
    }
}
