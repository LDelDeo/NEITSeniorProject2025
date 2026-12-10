using UnityEngine;

public class Minigames : MonoBehaviour
{
    // Minigames
    public GameObject writeTicketGame;
    public WireCut cutWireGame;

    // Player's Rigidbody
    public Rigidbody playerRigidbody;

    private static Minigames cached;

    // Crime prefabs are spawned at runtime, so they look the scene's minigame object up by name
    public static Minigames Find()
    {
        if (cached == null)
        {
            GameObject obj = GameObject.Find("Minigames");
            if (obj != null)
                cached = obj.GetComponent<Minigames>();
        }
        return cached;
    }

    public void WriteTicketGameStart()
    {
        TicketSkin.Ensure(writeTicketGame != null ? writeTicketGame.GetComponent<WriteTicket>() : null);
        writeTicketGame.SetActive(true);
        StopPlayer();
    }

    public void cutWireGameStart()
    {
        WireSkin.Ensure(cutWireGame);
        cutWireGame.StartMinigame();
        StopPlayer();
    }

    private void StopPlayer()
    {
        playerRigidbody.linearVelocity = Vector3.zero;
        playerRigidbody.angularVelocity = Vector3.zero;
    }
}
