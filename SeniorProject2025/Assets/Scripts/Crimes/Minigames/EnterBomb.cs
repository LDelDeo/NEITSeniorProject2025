using UnityEngine;

public class EnterBomb : MonoBehaviour
{
    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player"))
            return;

        // Don't pop the minigame up while driving past
        EnterCarScript car = LocalPlayer.Car;
        if (car != null && car.isInCar)
            return;

        Minigames minigames = Minigames.Find();
        if (minigames != null && (minigames.cutWireGame == null || !minigames.cutWireGame.IsOpen))
            minigames.cutWireGameStart(); // (not again while it's already up)
    }
}
