using UnityEngine;
using TMPro;

public class EnterCasinoGame : MonoBehaviour
{
    [Header("Text")]
    public TMP_Text gameName;
    public GameObject pressEToPlay;

    [Header("Values")]
    public string nameOfGame;
    public string gameScene;

    [Header("Booleans")]
    public bool isInGameTrigger = false;
    private bool isLoading = false;

    private static readonly System.Collections.Generic.List<EnterCasinoGame> all = new System.Collections.Generic.List<EnterCasinoGame>();
    private bool fitted;

    void OnEnable() { all.Add(this); }
    void OnDisable() { all.Remove(this); }

    void Start()
    {
        gameName.text = nameOfGame;
        // The name read backwards from the front of some machines, and "Slots" lost its last letter
        // to wrapping: keep it on one line and turn it to whoever is looking
        gameName.textWrappingMode = TextWrappingModes.NoWrap;
        gameName.overflowMode = TextOverflowModes.Overflow;
        if (pressEToPlay != null)
            pressEToPlay.SetActive(false);
    }

    void LateUpdate()
    {
        Camera cam = Camera.main;
        if (cam == null || gameName == null)
            return;
        if (!fitted)
            FitBetweenNeighbours();
        Vector3 away = gameName.transform.position - cam.transform.position;
        away.y = 0f;
        if (away.sqrMagnitude > 0.01f && away.sqrMagnitude < 2500f)
            gameName.transform.rotation = Quaternion.LookRotation(away, Vector3.up);
    }

    // The slot machines stand close together and their names ran into each other: shrink a name
    // until it fits in the gap to the nearest machine
    private void FitBetweenNeighbours()
    {
        fitted = true;
        float nearest = float.MaxValue;
        foreach (EnterCasinoGame other in all)
            if (other != this)
                nearest = Mathf.Min(nearest, Vector3.Distance(other.transform.position, transform.position));
        if (nearest == float.MaxValue)
            return;
        gameName.ForceMeshUpdate();
        float width = gameName.textBounds.size.x * gameName.transform.lossyScale.x;
        float room = nearest * 0.65f;
        if (width > room && width > 0.0001f)
            gameName.transform.localScale *= room / width;
    }

    void Update()
    {
        // isLoading stops a second E press from starting the scene load twice
        if (isInGameTrigger && !isLoading && (GameInput.Down(GameAction.Interact) && !ChatBox.BlocksKeys))
        {
            // Stays false if the load was blocked (online co-op), so E works again later
            isLoading = SceneHelper.SaveAndLoadScene(gameScene);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            if (pressEToPlay != null) pressEToPlay.SetActive(true);
            isInGameTrigger = true;
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            if (pressEToPlay != null) pressEToPlay.SetActive(false);
            isInGameTrigger = false;
        }
    }
}

