using TMPro;
using UnityEngine;

/// <summary>
/// The illegally parked car. Walk up to it and press E to write the ticket (the HUD shows
/// "E WRITE TICKET" while you're next to it); it no longer pops up just from walking into it.
/// </summary>
public class IllegallyParkedCar : MonoBehaviour
{
    private bool inside;
    private GameObject prompt;

    /// <summary>The car whose ticket is being written (so the right one goes when two are out).</summary>
    public static IllegallyParkedCar Ticketing;

    public void ParkedCarGone()
    {
        Destroy(gameObject);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
            inside = true;
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
            inside = false;
    }

    private void Update()
    {
        Minigames minigames = inside ? Minigames.Find() : null;
        bool ticketOpen = minigames != null && minigames.writeTicketGame != null && minigames.writeTicketGame.activeInHierarchy;
        // Not while driving past, in a menu, or with the ticket already out
        bool show = inside && minigames != null && !ticketOpen && !LocalPlayer.IsInCar && !PauseMenu.IsPausedNow
                    && !CrimeStoppedCard.AnyOpen && LocalPlayer.Controller != null && LocalPlayer.Controller.enabled;

        if (show && prompt == null)
        {
            // Styled by the HUD like every other "E to" prompt
            Canvas c = RuntimeUI.CreateOverlayCanvas("TicketPromptCanvas", 12);
            c.transform.SetParent(transform, false);
            TextMeshProUGUI t = RuntimeUI.Text("Prompt", c.transform, "E to write ticket", 30, new Vector2(0.5f, 0.5f), new Vector2(0f, -150f), new Vector2(600f, 50f));
            prompt = t.gameObject;
        }
        if (prompt != null && prompt.activeSelf != show)
            prompt.SetActive(show);

        if (show && GameInput.Down(GameAction.Interact) && !ChatBox.BlocksKeys)
        {
            Ticketing = this;
            minigames.WriteTicketGameStart();
            if (prompt != null)
                prompt.SetActive(false);
        }
    }
}
