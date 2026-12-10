using UnityEngine;

public class PlayerMap : MonoBehaviour
{
    [Header("Map")]
    public GameObject map;
    public GameObject miniMap;
    public bool isMapOpen;
    [Header("Canvas' / UI / HUD")]
    public GameObject playerHUD;
    public GameObject carHUD;
    public GameObject mapToggleText;
    public GameObject playerMapMarker;
    
    [Header("Script Grabs")]
    public EnterCarScript enterCarScript;

    private static readonly Vector3 OpenMarkerScale = new Vector3(24f, 24f, 24f);
    private static readonly Vector3 ClosedMarkerScale = new Vector3(12.4f, 12.4f, 12.4f);

    private Animator markerAnimator;
    private SpriteRenderer markerSprite;

    void Awake()
    {
        LocalPlayer.Register(this);
    }

    void Start()
    {
        map.SetActive(false);
        markerAnimator = playerMapMarker.GetComponent<Animator>();
        markerSprite = playerMapMarker.GetComponent<SpriteRenderer>();
    }

    void Update()
    {
        OpenMap();
    }

    // Note: this re-applies the HUD state every frame on purpose. Other scripts (crime
    // completion, respawn) hide the player HUD and rely on this to bring it back.
    public void OpenMap()
    {
        if ((GameInput.Down(GameAction.Map) && !ChatBox.BlocksKeys))
            isMapOpen = !isMapOpen;

        if (isMapOpen)
        {
            map.SetActive(true);
            carHUD.SetActive(false);
            playerHUD.SetActive(false);
            miniMap.SetActive(false);
            mapToggleText.SetActive(true);

            markerAnimator.enabled = true;
            playerMapMarker.transform.localScale = OpenMarkerScale;
        }
        else
        {
            map.SetActive(false);
            // The pause menu and the full-screen cards cover where the minimap is, so hide it under them
            bool covered = PauseMenu.IsPausedNow || ProgressScreen.IsOpen || OfficersScreen.IsOpen || StationScreen.IsOpen;
            miniMap.SetActive(!covered);
            mapToggleText.SetActive(false);

            markerAnimator.enabled = false;
            markerSprite.color = Color.white;
            playerMapMarker.transform.localScale = ClosedMarkerScale;

            if (enterCarScript.isInCar)
                carHUD.SetActive(true);
            else
                playerHUD.SetActive(true);
        }
    }
}
