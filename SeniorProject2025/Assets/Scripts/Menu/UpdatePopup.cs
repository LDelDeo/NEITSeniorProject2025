using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The Precinct Update announcement: the first time the main menu opens after launching the game, its
/// banner pops up over the menu with PATCH NOTES (a scrolling list of everything new) and CLOSE.
/// The banner and notes live in Resources/PrecinctUpdate (PrecinctUpdateBanner.png, PatchNotes.txt,
/// written in simple Markdown: #, ##, ### headings, "- " bullets, "> " notes, **bold**, ---).
/// </summary>
public class UpdatePopup : MonoBehaviour
{
    private static bool shownThisLaunch;

    private Canvas canvas;
    private GameObject card, notes;
    private ScrollRect scroll;
    private int openedFrame;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (shownThisLaunch || scene.name != MultiplayerSession.MenuScene || mode == LoadSceneMode.Additive)
            return;
        if (Resources.Load<Texture2D>("PrecinctUpdate/PrecinctUpdateBanner") == null)
            return;
        shownThisLaunch = true;
        new GameObject("UpdatePopup").AddComponent<UpdatePopup>();
    }

    private System.Collections.IEnumerator Start()
    {
        // After the menu has built and styled its own buttons
        yield return null;
        yield return null;
        Build();
        openedFrame = Time.frameCount;
    }

    private void Update()
    {
        if (canvas == null || Time.frameCount == openedFrame)
            return;
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (notes != null && notes.activeSelf) ShowNotes(false);
            else Close();
        }
    }

    private void Build()
    {
        RuntimeUI.EnsureEventSystem();
        canvas = RuntimeUI.CreateOverlayCanvas("UpdatePopupCanvas", 5000);
        canvas.transform.SetParent(transform, false);
        Vector2 mid = new Vector2(0.5f, 0.5f);

        Image dim = RuntimeUI.Panel("Dim", canvas.transform, mid, Vector2.zero, Vector2.zero, new Color(0.01f, 0.02f, 0.04f, 0.82f));
        RuntimeUI.Stretch(dim.rectTransform);
        dim.raycastTarget = true; // the menu underneath can't be clicked while this is up

        // The banner, with the two buttons under it
        card = RuntimeUI.Rect("Card", canvas.transform, mid, Vector2.zero, new Vector2(1120f, 800f)).gameObject;
        Texture2D tex = Resources.Load<Texture2D>("PrecinctUpdate/PrecinctUpdateBanner");
        Image banner = RuntimeUI.Panel("Banner", card.transform, mid, new Vector2(0f, 55f), new Vector2(1100f, 1100f * tex.height / tex.width), Color.white);
        banner.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
        banner.preserveAspect = true;
        Image frame = RuntimeUI.Panel("Stripe", card.transform, mid, new Vector2(0f, 55f - 1100f * tex.height / tex.width * 0.5f - 3f), new Vector2(1100f, 6f), MultiplayerUIStyle.Current.accentColor);
        frame.raycastTarget = false;

        Button patch = RuntimeUI.Button("PatchNotes", card.transform, "PATCH NOTES", mid, new Vector2(-200f, -330f), new Vector2(360f, 70f), () => ShowNotes(true));
        Button close = RuntimeUI.Button("Close", card.transform, "CLOSE", mid, new Vector2(200f, -330f), new Vector2(360f, 70f), Close);
        ButtonJuice.Add(patch);
        ButtonJuice.Add(close);

        BuildNotes(mid);
        notes.SetActive(false);
    }

    private void BuildNotes(Vector2 mid)
    {
        Image panel = RuntimeUI.Panel("PatchNotesPanel", canvas.transform, mid, Vector2.zero, new Vector2(1320f, 940f), RuntimeUI.PanelColor);
        notes = panel.gameObject;
        TextMeshProUGUI title = RuntimeUI.Text("Title", panel.transform, "PATCH NOTES", 46, mid, new Vector2(0f, 420f), new Vector2(1200f, 60f));
        title.fontStyle = FontStyles.Bold;
        RuntimeUI.Panel("Stripe", panel.transform, mid, new Vector2(0f, 382f), new Vector2(1240f, 4f), MultiplayerUIStyle.Current.accentColor).raycastTarget = false;

        const float width = 1200f;
        Image viewportImage = RuntimeUI.Panel("Viewport", panel.transform, mid, new Vector2(0f, -5f), new Vector2(width + 40f, 740f), new Color(0f, 0f, 0f, 0.25f));
        RectTransform viewport = viewportImage.rectTransform;
        viewport.gameObject.AddComponent<RectMask2D>();

        RectTransform content = RuntimeUI.Rect("Content", viewport, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(width, 0f));
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = new Vector2(24f, content.offsetMin.y);
        content.offsetMax = new Vector2(-34f, content.offsetMax.y);

        TextAsset source = Resources.Load<TextAsset>("PrecinctUpdate/PatchNotes");
        TextMeshProUGUI body = RuntimeUI.Text("Notes", content, source != null ? ToRichText(source.text) : "", 24, new Vector2(0.5f, 1f),
            Vector2.zero, new Vector2(width - 58f, 100f), TextAlignmentOptions.TopLeft);
        body.richText = true;
        body.textWrappingMode = TextWrappingModes.Normal;
        body.enableAutoSizing = false;
        body.fontSize = 24;
        body.lineSpacing = 4f;
        body.raycastTarget = false;
        RectTransform bodyRect = body.rectTransform;
        bodyRect.anchorMin = new Vector2(0f, 1f);
        bodyRect.anchorMax = new Vector2(1f, 1f);
        bodyRect.pivot = new Vector2(0.5f, 1f);
        bodyRect.offsetMin = new Vector2(0f, bodyRect.offsetMin.y);
        bodyRect.offsetMax = new Vector2(0f, bodyRect.offsetMax.y);
        float height = body.GetPreferredValues(body.text, width - 58f, 0f).y + 40f;
        bodyRect.sizeDelta = new Vector2(0f, height);
        bodyRect.anchoredPosition = new Vector2(0f, -16f);
        content.sizeDelta = new Vector2(content.sizeDelta.x, height + 32f);

        scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 45f;
        RuntimeUI.AddScrollbar(scroll, 14f);

        Button back = RuntimeUI.Button("Back", panel.transform, "BACK", mid, new Vector2(-200f, -420f), new Vector2(340f, 64f), () => ShowNotes(false));
        Button close = RuntimeUI.Button("Close", panel.transform, "CLOSE", mid, new Vector2(200f, -420f), new Vector2(340f, 64f), Close);
        ButtonJuice.Add(back);
        ButtonJuice.Add(close);
    }

    private void ShowNotes(bool show)
    {
        notes.SetActive(show);
        card.SetActive(!show);
        if (show && scroll != null)
            scroll.verticalNormalizedPosition = 1f; // from the top
    }

    private void Close()
    {
        Destroy(gameObject);
    }

    // ---------------------------------------------------------------- Markdown to TextMesh Pro

    private static readonly Regex Bold = new Regex(@"\*\*(.+?)\*\*");

    public static string ToRichText(string markdown)
    {
        string gold = ColorUtility.ToHtmlStringRGB(MultiplayerUIStyle.Current.accentColor);
        var sb = new StringBuilder();
        foreach (string raw in markdown.Replace("\r", "").Split('\n'))
        {
            string line = raw.TrimEnd().Replace("<", "‹").Replace(">", "›");
            string trimmed = line.TrimStart();
            if (trimmed.StartsWith("›")) trimmed = ">" + trimmed.Substring(1); // a "> " note
            trimmed = Bold.Replace(trimmed, "<b>$1</b>");

            if (trimmed == "---")
                sb.Append("<size=40%>\n</size>");
            else if (trimmed.StartsWith("### "))
                sb.Append("<size=115%><b>").Append(trimmed.Substring(4)).Append("</b></size>\n");
            else if (trimmed.StartsWith("## "))
                sb.Append("\n<size=140%><color=#").Append(gold).Append("><b>").Append(trimmed.Substring(3).ToUpperInvariant()).Append("</b></color></size>\n");
            else if (trimmed.StartsWith("# "))
                sb.Append("<size=175%><b>").Append(trimmed.Substring(2)).Append("</b></size>\n");
            else if (trimmed.StartsWith("- "))
                sb.Append("  •<indent=2.2%>").Append(trimmed.Substring(2)).Append("</indent>\n");
            else if (trimmed.StartsWith("> "))
                sb.Append("<i><color=#C8CDD6>").Append(trimmed.Substring(2)).Append("</color></i>\n");
            else
                sb.Append(trimmed).Append('\n');
        }
        return sb.ToString().Trim('\n');
    }
}
