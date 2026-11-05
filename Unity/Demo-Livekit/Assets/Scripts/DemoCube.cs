using UnityEngine;
using UnityEngine.InputSystem;

//Cubo per la demo: ruota e cambia colore, così nello streaming si vede che l'immagine è dal vivo.
//Un click o un tap inverte la rotazione e salta a un altro colore.
public class DemoCube : MonoBehaviour {

    private const float RotationSpeed = 90f;
    private const float ColorCycleSeconds = 8f;

    private Material _material;
    private float _direction = 1f;
    private float _hue;

    //Si crea da solo all'avvio: non serve modificare la scena
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Spawn() {
        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = "DemoCube";
        cube.transform.position = new Vector3(0f, 1f, -6f);
        cube.transform.localScale = Vector3.one * 1.5f;
        cube.AddComponent<DemoCube>();
    }

    private void Awake() {
        //Il materiale sta in Resources così la build include lo shader URP
        var meshRenderer = GetComponent<MeshRenderer>();
        var material = Resources.Load<Material>("DemoCube");
        if (material != null) meshRenderer.sharedMaterial = material;
        _material = meshRenderer.material;
    }

    private void Update() {
        if (Pointer.current != null && Pointer.current.press.wasPressedThisFrame) {
            _direction = -_direction;
            _hue += 0.33f;
        }

        transform.Rotate(new Vector3(0.4f, 1f, 0.2f), RotationSpeed * _direction * Time.deltaTime);

        _hue = Mathf.Repeat(_hue + Time.deltaTime / ColorCycleSeconds, 1f);
        _material.color = Color.HSVToRGB(_hue, 0.7f, 1f);
    }

    private void OnDestroy() {
        Destroy(_material);
    }
}
