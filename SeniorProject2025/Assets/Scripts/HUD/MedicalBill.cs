using UnityEngine;
using System.Collections;


public class MedicalBill : MonoBehaviour
{
    public GameObject medicalBill;
    public PlayerData playerData;
    public Animator anim;
    public FPShooting fPShooting;
    public FPController fPController;
    public const int BaseFee = 150;

    /// <summary>What the bill costs you right now (Sergeants pay half).</summary>
    public static int Fee => Ranks.MedicalBillCost(BaseFee);

    // Detective perk: half price. The bill's "$150" text is updated to match.
    void OnEnable() => RefreshFee();

    public void RefreshFee()
    {
        int fee = Ranks.MedicalBillCost(BaseFee);
        if (fee == BaseFee)
            return;
        GameObject root = medicalBill != null ? medicalBill : gameObject;
        foreach (TMPro.TMP_Text t in root.GetComponentsInChildren<TMPro.TMP_Text>(true))
            if (t.text.Contains("$" + BaseFee) || t.text.Contains("- " + BaseFee))
                t.text = t.text.Replace(BaseFee.ToString(), fee.ToString());
    }

    public void PayFee()
    {
        playerData.SpendCredits(Ranks.MedicalBillCost(BaseFee));

        Cursor.visible = false;
        Cursor.lockState = CursorLockMode.Locked;

        fPController.enabled = true;
        fPShooting.enabled = true;

        anim.SetBool("PlayAnim", true);
        StartCoroutine(ResetAnim()); 
    }

    public IEnumerator ResetAnim()
    {
        yield return new WaitForSeconds(0.05f);
        anim.SetBool("PlayAnim", false);
        medicalBill.SetActive(false);
    }
}
