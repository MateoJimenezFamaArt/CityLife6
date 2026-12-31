using UnityEngine;

/// <summary>
/// Minimal on-screen prompt: "[E] Drive Twingo".
/// Uses OnGUI so it works with zero setup. Swap it for a TextMeshPro label later.
/// </summary>
public class InteractionPromptUI : MonoBehaviour
{
    [SerializeField] private PlayerInteractor interactor;
    [SerializeField] private string keyHint = "E";

    private void Awake()
    {
        if (interactor == null) interactor = GetComponentInParent<PlayerInteractor>();
    }

    private void OnGUI()
    {
        if (interactor == null || interactor.CurrentTarget == null) return;

        var rect = new Rect((Screen.width - 320f) / 2f, Screen.height * 0.75f, 320f, 36f);
        GUI.Box(rect, $"[{keyHint}] {interactor.CurrentTarget.InteractionPrompt}");
    }
}
