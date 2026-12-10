using UnityEngine;
using UnityEngine.UI;

public class WriteTicket : MonoBehaviour
{
    public RawImage drawArea;
    public int brushSize = 5;
    public Color brushColor = Color.black;

    private Texture2D texture;
    private RectTransform drawRect;
    private Color[] blankPixels;
    private Vector2Int? lastBrushPos;

    public FPController fPController;
    public FPShooting fPShooting;
    public GameObject ticketPanel;

    private const int TextureSize = 512;

    /// <summary>Something has been drawn since the last clear (the new ticket needs a signature).</summary>
    public bool HasInk { get; private set; }

    void Start()
    {
        EnsureTexture();
        if (drawRect == null)
        {
            drawRect = drawArea.rectTransform;
            drawArea.texture = texture;
        }
    }

    private void EnsureTexture()
    {
        if (texture != null)
            return;
        // Create a blank white texture
        texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false);
        blankPixels = new Color[TextureSize * TextureSize];
        for (int i = 0; i < blankPixels.Length; i++)
            blankPixels[i] = Color.white;
        ClearCanvas();
    }

    /// <summary>Draw on another area instead (the code-built ticket, <see cref="TicketSkin"/>).</summary>
    public void UseDrawArea(RawImage area)
    {
        EnsureTexture();
        drawArea = area;
        drawRect = area.rectTransform;
        area.texture = texture;
    }

    void OnEnable()
    {
        lastBrushPos = null;
    }

    void Update()
    {
        // Keep the player frozen and the cursor free while the ticket is open
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        fPController.enabled = false;
        fPShooting.enabled = false;

        if (!Input.GetMouseButton(0) || drawRect == null || texture == null)
        {
            lastBrushPos = null;
            return;
        }

        RectTransformUtility.ScreenPointToLocalPointInRectangle(drawRect, Input.mousePosition, null, out Vector2 localPos);

        // Convert to texture space
        Rect rect = drawRect.rect;
        int texX = Mathf.RoundToInt((localPos.x + rect.width / 2f) / rect.width * texture.width);
        int texY = Mathf.RoundToInt((localPos.y + rect.height / 2f) / rect.height * texture.height);
        Vector2Int current = new Vector2Int(texX, texY);

        // Fill the gap from last frame so fast strokes draw a line instead of dots
        if (lastBrushPos.HasValue)
            DrawLine(lastBrushPos.Value, current);
        else
            DrawCircle(texX, texY);

        lastBrushPos = current;
        texture.Apply();
    }

    void DrawLine(Vector2Int from, Vector2Int to)
    {
        float distance = Vector2Int.Distance(from, to);
        int steps = Mathf.Max(1, Mathf.CeilToInt(distance / Mathf.Max(1, brushSize * 0.5f)));
        for (int i = 1; i <= steps; i++)
        {
            Vector2 p = Vector2.Lerp(from, to, i / (float)steps);
            DrawCircle(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.y));
        }
    }

    void DrawCircle(int x, int y)
    {
        int radiusSq = brushSize * brushSize;
        for (int i = -brushSize; i <= brushSize; i++)
        {
            for (int j = -brushSize; j <= brushSize; j++)
            {
                if (i * i + j * j > radiusSq)
                    continue;

                int px = x + i;
                int py = y + j;
                if (px >= 0 && px < texture.width && py >= 0 && py < texture.height)
                {
                    texture.SetPixel(px, py, brushColor);
                    HasInk = true;
                }
            }
        }
    }

    public void ClearCanvas()
    {
        HasInk = false;
        if (texture == null)
            return;
        texture.SetPixels(blankPixels);
        texture.Apply();
        lastBrushPos = null;
    }

    public void TicketWrote()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        fPController.enabled = true;
        fPShooting.enabled = true;

        ClearCanvas();
        ticketPanel.SetActive(false);

        // The car you walked up to (not just the first one found: there can be two out, or a teammate's)
        IllegallyParkedCar parkedCar = IllegallyParkedCar.Ticketing != null ? IllegallyParkedCar.Ticketing : FindFirstObjectByType<IllegallyParkedCar>();
        IllegallyParkedCar.Ticketing = null;

        CrimeCompletion crimeCompletion = FindFirstObjectByType<CrimeCompletion>();
        crimeCompletion.CrimeStopped(crimeCompletion.tierOneXP, crimeCompletion.tierOneCredits, false, 1, parkedCar != null ? parkedCar.gameObject : null);

        SteamAchievementsManager.Unlock("tierOneCrime");
        CrimeUtils.IncrementTier1Completed();

        if (parkedCar != null)
            parkedCar.ParkedCarGone();
    }
}
