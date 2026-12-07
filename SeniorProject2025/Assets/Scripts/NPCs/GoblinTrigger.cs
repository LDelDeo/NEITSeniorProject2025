using UnityEngine;

// Proximity trigger around a graffiti goblin: shows the handcuff prompt when the player is close
public class GoblinTrigger : MonoBehaviour
{
    public GoblinGraffitiEnemy goblinGraffitiEnemy;

    private void Start()
    {
        GetComponent<BoxCollider>().enabled = true;
    }

    private void OnTriggerEnter(Collider other)
    {
        // Goblin was shot (script removed) or already caught
        if (goblinGraffitiEnemy == null || goblinGraffitiEnemy.hasBeenCaught)
            return;

        if (other.CompareTag("Player"))
        {
            goblinGraffitiEnemy.canBeCuffed = true;

            if (goblinGraffitiEnemy.pressE != null)
                goblinGraffitiEnemy.pressE.text = "Press [E] to Handcuff";
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (goblinGraffitiEnemy == null || !other.CompareTag("Player"))
            return;

        if (goblinGraffitiEnemy.pressE != null)
            goblinGraffitiEnemy.pressE.text = "";

        goblinGraffitiEnemy.canBeCuffed = false;
    }
}
