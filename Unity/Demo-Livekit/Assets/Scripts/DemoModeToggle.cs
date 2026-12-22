using LiveKitHost;
using UnityEngine;
using UnityEngine.InputSystem;

//Solo demo: alterna AR e VR con il tasto A del controller destro (M da tastiera nell'editor).
//Nell'app reale il cambio si fa chiamando StreamCompositor.SetMode.
public class DemoModeToggle : MonoBehaviour {

    private InputAction _toggle;
    private StreamCompositor _compositor;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Spawn() {
        new GameObject("DemoModeToggle").AddComponent<DemoModeToggle>();
    }

    private void Awake() {
        _toggle = new InputAction("ToggleMode", InputActionType.Button);
        _toggle.AddBinding("<XRController>{RightHand}/primaryButton");
        _toggle.AddBinding("<Keyboard>/m");
        _toggle.performed += _ => Toggle();
        _toggle.Enable();
    }

    private void Toggle() {
        if (_compositor == null) _compositor = FindAnyObjectByType<StreamCompositor>();
        if (_compositor == null) return;
        _compositor.SetMode(_compositor.Mode == HeadsetMode.AR ? HeadsetMode.VR : HeadsetMode.AR);
    }

    private void OnDestroy() {
        _toggle?.Dispose();
    }
}
