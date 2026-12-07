using UnityEngine;
using System.Collections;

public class CardVisual : MonoBehaviour
{
    private Card hiddenCard;
    private Animator animator;

    public Transform parentAfterFlip;

    void Awake()
    {
        animator = GetComponent<Animator>();
    }

    public void SetHiddenCard(Card card)
    {
        hiddenCard = card;
    }

    private bool isFlipping;

    public void FlipToFront(Card card)
    {
        // Blackjack can ask the same card to flip twice (reveal, then end of round),
        // which used to spawn two face-up copies
        if (isFlipping)
            return;
        isFlipping = true;

        hiddenCard = card;

        if (animator != null)
        {
            animator.SetTrigger("Flip");
        }

        StartCoroutine(ReplaceWithFrontPrefab(1.2f));
    }

    private IEnumerator ReplaceWithFrontPrefab(float delay)
    {
        yield return new WaitForSeconds(delay);

        string prefabName = $"Card_{hiddenCard.FaceName}_{hiddenCard.suit}";
        GameObject cardPrefab = Resources.Load<GameObject>("Cards/Sprites/" + prefabName);

        if (cardPrefab != null)
        {
            GameObject newCard = Instantiate(cardPrefab, transform.parent);
            newCard.transform.SetSiblingIndex(transform.GetSiblingIndex());
            newCard.transform.localScale = transform.localScale;
        }
        else
        {
            Debug.LogWarning("Missing card prefab: " + prefabName);
        }

        Destroy(gameObject);
    }
}
