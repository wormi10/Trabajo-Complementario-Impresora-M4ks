using UnityEditor;
using UnityEngine;

/// <summary>
/// Coloca únicamente los objetos 3D de la impresora Prusa MK4S y el punto de meta,
/// sin scripts, sin físicas ni componentes de ML-Agents, para que tú los configures desde cero.
/// Uso en Unity: menú superior Tools -> Prusa MK4S -> Colocar Solo Objetos
/// </summary>
public static class PrusaMK4SSceneBuilder
{
    private const string ModelFolder = "Assets/Models/PrusaMK4S/";

    [MenuItem("Tools/Prusa MK4S/Colocar Solo Objetos")]
    public static void BuildObjectsOnly()
    {
        GameObject existing = GameObject.Find("PrusaMK4S");
        if (existing != null) Object.DestroyImmediate(existing);

        GameObject oldTwin = GameObject.Find("PrusaMK4S_DigitalTwin");
        if (oldTwin != null) Object.DestroyImmediate(oldTwin);

        // Raíz vacía del robot
        GameObject root = new GameObject("PrusaMK4S");

        // 4 subconjuntos 3D alineados en la jerarquía natural del robot
        GameObject baseObj   = InstantiateModel("01_Base_Fija.obj", root.transform);
        if (baseObj == null) return;

        GameObject bedObj    = InstantiateModel("02_Cama_Y.obj", baseObj.transform);
        GameObject bridgeObj = InstantiateModel("03_Puente_Z.obj", baseObj.transform);
        if (bedObj == null || bridgeObj == null) return;

        GameObject headObj   = InstantiateModel("04_Cabezal_X.obj", bridgeObj.transform);
        if (headObj == null) return;

        // Referencia vacía en la punta de la boquilla (sin componentes)
        GameObject nozzleTip = new GameObject("NozzleTip");
        nozzleTip.transform.SetParent(headObj.transform, false);
        nozzleTip.transform.localPosition = new Vector3(-0.0587f, 0.1018f, 0.0157f);

        // Esfera pequeña de meta sobre la cama (sin scripts ni física)
        GameObject targetPoint = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        targetPoint.name = "TargetPoint";
        targetPoint.transform.SetParent(bedObj.transform, false);
        targetPoint.transform.localPosition = new Vector3(0.086f, 0.081f, 0.0f);
        targetPoint.transform.localScale = Vector3.one * 0.008f; // 8 mm
        Object.DestroyImmediate(targetPoint.GetComponent<Collider>());

        Selection.activeGameObject = root;
        EditorGUIUtility.PingObject(root);
        Debug.Log("Listo: solo los objetos 3D de la impresora y TargetPoint colocados, sin scripts ni físicas.");
    }

    private static GameObject InstantiateModel(string fileName, Transform parent)
    {
        string path = ModelFolder + fileName;
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            Debug.LogError("No se encontró el modelo en: " + path);
            return null;
        }
        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        inst.name = fileName.Replace(".obj", "");
        inst.transform.SetParent(parent, false);
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.identity;
        inst.transform.localScale = Vector3.one;
        return inst;
    }
}
