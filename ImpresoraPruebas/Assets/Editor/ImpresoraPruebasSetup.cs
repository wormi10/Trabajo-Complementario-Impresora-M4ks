using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.UI;
using Unity.MLAgents;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Actuators;
using Unity.InferenceEngine;

/// <summary>
/// Construye en 1 clic una única Prusa MK4S completamente configurada para pruebas visuales:
/// - 4 ArticulationBody con límites verificados
/// - Punta de boquilla visible (4 mm)
/// - Modelo .onnx ya asignado en modo Inference Only
/// - Material 'Material.mat' asignado al cordón continuo de PLA
/// - Guía transparente (Ghost Path) + muestra_cubo.gcode listo para Play
/// </summary>
public static class ImpresoraPruebasSetup
{
    private const string ModelFolder = "Assets/Models/PrusaMK4S/";
    private const string OnnxPath = "Assets/Models/PrusaMK4SController.onnx";
    private const string MatPath = "Assets/Material.mat";

    [MenuItem("Tools/Prusa MK4S/Crear Impresora Lista para Pruebas")]
    public static void CreateReadyPrinter()
    {
        GameObject existing = GameObject.Find("PrusaMK4S_Pruebas");
        if (existing != null) Object.DestroyImmediate(existing);

        // Suelo limpio si no existe
        if (GameObject.Find("Suelo") == null)
        {
            GameObject plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
            plane.name = "Suelo";
            plane.transform.position = Vector3.zero;
            plane.transform.localScale = new Vector3(0.5f, 1f, 0.5f);
        }

        GameObject root = new GameObject("PrusaMK4S_Pruebas");

        // 1. Base fija
        GameObject baseObj = InstantiateModel("01_Base_Fija.obj", root.transform);
        if (baseObj == null) return;
        ArticulationBody baseAb = baseObj.AddComponent<ArticulationBody>();
        baseAb.immovable = true;
        baseAb.useGravity = false;

        // 2. Cama Y (recorrido completo bajo la boquilla: -0.18 .. +0.18)
        GameObject bedObj = InstantiateModel("02_Cama_Y.obj", baseObj.transform);
        if (bedObj == null) return;
        ArticulationBody bedAb = ConfigurePrismatic(bedObj, Vector3.zero, -0.18f, 0.18f, 1.0f, 8.0f);

        // 3. Puente Z (límites verificados: -0.025 .. +0.165)
        GameObject bridgeObj = InstantiateModel("03_Puente_Z.obj", baseObj.transform);
        if (bridgeObj == null) return;
        ArticulationBody bridgeAb = ConfigurePrismatic(bridgeObj, new Vector3(0f, 0f, 90f), -0.025f, 0.165f, 1.1f, 10.0f);

        // 4. Cabezal X (límites verificados: -0.125 .. +0.105)
        GameObject headObj = InstantiateModel("04_Cabezal_X.obj", bridgeObj.transform);
        if (headObj == null) return;
        ArticulationBody headAb = ConfigurePrismatic(headObj, new Vector3(0f, -90f, 0f), -0.125f, 0.105f, 0.45f, 6.0f);

        // 5. Punta exacta de la boquilla con esfera visual de 4 mm
        GameObject nozzleTip = new GameObject("NozzleTip");
        nozzleTip.transform.SetParent(headObj.transform, false);
        nozzleTip.transform.localPosition = new Vector3(-0.0587f, 0.1018f, 0.0157f);

        GameObject tipBall = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        tipBall.name = "TipVisual";
        Object.DestroyImmediate(tipBall.GetComponent<Collider>());
        tipBall.transform.SetParent(nozzleTip.transform, false);
        tipBall.transform.localPosition = Vector3.zero;
        tipBall.transform.localScale = Vector3.one * 0.004f;

        // 6. Meta visual (hija de la cama)
        GameObject targetPoint = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        targetPoint.name = "TargetPoint";
        Object.DestroyImmediate(targetPoint.GetComponent<Collider>());
        targetPoint.transform.SetParent(bedObj.transform, false);
        targetPoint.transform.localPosition = new Vector3(0.061f, 0.080f, 0.0f);
        targetPoint.transform.localScale = Vector3.one * 0.006f;

        // 7. BehaviorParameters con tu modelo .onnx ya cargado en Inference Only
        BehaviorParameters bp = root.AddComponent<BehaviorParameters>();
        bp.BehaviorName = "PrusaMK4SController";
        bp.BrainParameters.VectorObservationSize = 10;
        bp.BrainParameters.NumStackedVectorObservations = 1;
        bp.BrainParameters.ActionSpec = ActionSpec.MakeContinuous(3);
        bp.BehaviorType = BehaviorType.InferenceOnly;

        ModelAsset onnxModel = AssetDatabase.LoadAssetAtPath<ModelAsset>(OnnxPath);
        if (onnxModel != null) bp.Model = onnxModel;
        else Debug.LogWarning("No se pudo asignar automáticamente el .onnx; arrastra Assets/Models/PrusaMK4SController.onnx a Model.");

        // 8. PrusaAgent configurado para pruebas visuales con Material.mat y muestra_cubo.gcode
        PrusaAgent agent = root.AddComponent<PrusaAgent>();
        agent.MaxStep = 0; // Sin corte por límite de pasos en pruebas visuales
        agent.bedYBody = bedAb;
        agent.bridgeZBody = bridgeAb;
        agent.headXBody = headAb;
        agent.nozzleTip = nozzleTip.transform;
        agent.targetPoint = targetPoint.transform;
        agent.speedScale = 0.35f;
        agent.reachDistance = 0.015f;
        agent.printMode = PrusaAgent.PrintMode.Espera;
        agent.gcodeFileName = "muestra_cubo.gcode";
        agent.depositFilament = true;
        agent.showGhostPath = true;

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (mat != null)
        {
            agent.filamentMaterial = mat;
            tipBall.GetComponent<Renderer>().sharedMaterial = mat;
        }

        // 9. DecisionRequester
        DecisionRequester dr = root.AddComponent<DecisionRequester>();
        dr.DecisionPeriod = 2;
        dr.TakeActionsBetweenDecisions = true;

        // 10. Encuadrar la cámara principal mirando a la impresora
        if (Camera.main != null)
        {
            Camera.main.transform.position = new Vector3(0.45f, 0.35f, 0.45f);
            Camera.main.transform.LookAt(new Vector3(0.02f, 0.14f, 0.0f));
        }

        Selection.activeGameObject = root;
        EditorGUIUtility.PingObject(root);
        Debug.Log("¡ImpresoraPruebas lista! Pulsa Play para ver la impresión con Material.mat y muestra_cubo.gcode.");
    }

    private static GameObject InstantiateModel(string fileName, Transform parent)
    {
        string path = ModelFolder + fileName;
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            Debug.LogError("No se encontró el modelo: " + path);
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

    private static ArticulationBody ConfigurePrismatic(
        GameObject obj, Vector3 anchorEuler, float lower, float upper, float mass, float damping)
    {
        ArticulationBody ab = obj.AddComponent<ArticulationBody>();
        ab.jointType = ArticulationJointType.PrismaticJoint;
        ab.linearLockX = ArticulationDofLock.LimitedMotion;
        ab.linearLockY = ArticulationDofLock.LockedMotion;
        ab.linearLockZ = ArticulationDofLock.LockedMotion;
        ab.anchorPosition = Vector3.zero;
        ab.anchorRotation = Quaternion.Euler(anchorEuler);
        ab.parentAnchorPosition = Vector3.zero;
        ab.parentAnchorRotation = Quaternion.Euler(anchorEuler);
        ab.mass = mass;
        ab.useGravity = false;
        ab.linearDamping = 0.05f;

        ArticulationDrive drive = ab.xDrive;
        drive.lowerLimit = lower;
        drive.upperLimit = upper;
        drive.stiffness = 0f;
        drive.damping = damping;
        drive.forceLimit = 100f;
        ab.xDrive = drive;
        return ab;
    }

    /// <summary>
    /// Crea un Canvas World Space orientado automáticamente hacia CamaraPantalla,
    /// con una cuadrícula rústica 8x8 de botones clicables y la botonera inferior (Imprimir, Limpiar, Random).
    /// </summary>
    [MenuItem("Tools/Prusa MK4S/Crear Cuadricula 8x8 en Pantalla")]
    public static void CreateMonitorButtonPanel()
    {
        GameObject pantalla = GameObject.Find("Pantalla");
        if (pantalla == null)
        {
            Debug.LogError("No se encontró el objeto 'Pantalla' en la escena.");
            return;
        }

        ControlMonitorDibujo ctrl = Object.FindFirstObjectByType<ControlMonitorDibujo>();
        if (ctrl == null)
        {
            Debug.LogError("No se encontró 'ControlMonitorDibujo' en la escena.");
            return;
        }

        // Eliminar Canvas_Monitor anterior (sea hijo de Pantalla o de Monitor)
        GameObject oldCanvas = GameObject.Find("Canvas_Monitor");
        if (oldCanvas != null) Object.DestroyImmediate(oldCanvas);

        Transform pt = pantalla.transform;
        Transform monitorParent = pt.parent != null ? pt.parent : pt;

        // Asegurar que la impresora arranca parada (PrintMode.Espera)
        if (ctrl.prusaAgent != null)
        {
            ctrl.prusaAgent.printMode = PrusaAgent.PrintMode.Espera;
            EditorUtility.SetDirty(ctrl.prusaAgent);
        }

        // Crear Canvas World Space como hijo de Monitor (escala uniforme sin deformaciones)
        GameObject canvasObj = new GameObject("Canvas_Monitor");
        canvasObj.transform.SetParent(monitorParent, true);

        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = ctrl.camaraPantalla;
        var raycaster = canvasObj.AddComponent<GraphicRaycaster>();
        raycaster.ignoreReversedGraphics = false;

        RectTransform rt = canvasObj.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(280f, 185f); // 0.28 m x 0.185 m -> encaja exacto en Pantalla (0.30 x 0.20 m)
        if (ctrl.camaraPantalla != null)
        {
            // En Unity UI, un Canvas mirando a la cámara tiene exactamente la misma rotación que la cámara
            rt.rotation = ctrl.camaraPantalla.transform.rotation;
            rt.position = pt.position - ctrl.camaraPantalla.transform.forward * (pt.lossyScale.y * 0.5f + 0.004f);
        }
        else
        {
            rt.position = pt.position + pt.up * (pt.lossyScale.y * 0.5f + 0.004f);
            rt.rotation = Quaternion.LookRotation(pt.up, Vector3.up);
        }
        rt.localScale = Vector3.one * 0.001f;

        // Fondo oscuro del monitor
        GameObject panelObj = new GameObject("PanelMonitor");
        panelObj.transform.SetParent(canvasObj.transform, false);
        Image panelImg = panelObj.AddComponent<Image>();
        panelImg.color = new Color(0.06f, 0.08f, 0.11f, 0.98f);
        panelImg.raycastTarget = false;
        RectTransform panelRt = panelObj.GetComponent<RectTransform>();
        panelRt.anchorMin = Vector2.zero;
        panelRt.anchorMax = Vector2.one;
        panelRt.offsetMin = Vector2.zero;
        panelRt.offsetMax = Vector2.zero;

        // 1) Cuadrícula rústica 8x8 bien visible en la parte superior
        GameObject gridObj = new GameObject("Cuadricula_8x8");
        gridObj.transform.SetParent(panelObj.transform, false);
        RectTransform gridRt = gridObj.AddComponent<RectTransform>();
        gridRt.anchorMin = new Vector2(0.5f, 1f);
        gridRt.anchorMax = new Vector2(0.5f, 1f);
        gridRt.pivot = new Vector2(0.5f, 1f);
        gridRt.anchoredPosition = new Vector2(0f, -6f);
        gridRt.sizeDelta = new Vector2(142f, 142f);

        GridLayoutGroup grid = gridObj.AddComponent<GridLayoutGroup>();
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = 8;
        grid.cellSize = new Vector2(16f, 16f);
        grid.spacing = new Vector2(2f, 2f);
        grid.childAlignment = TextAnchor.MiddleCenter;

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        for (int r = 0; r < 8; r++)
        {
            for (int c = 0; c < 8; c++)
            {
                GameObject cellObj = new GameObject($"Celda_{r}_{c}");
                cellObj.transform.SetParent(gridObj.transform, false);
                Image cImg = cellObj.AddComponent<Image>();
                cImg.color = new Color(0.32f, 0.37f, 0.45f, 1f);
                cellObj.AddComponent<Button>();

                GameObject cTxtObj = new GameObject("Num");
                cTxtObj.transform.SetParent(cellObj.transform, false);
                Text cTxt = cTxtObj.AddComponent<Text>();
                cTxt.text = "";
                cTxt.alignment = TextAnchor.MiddleCenter;
                cTxt.fontSize = 10;
                cTxt.color = Color.black;
                cTxt.font = font;
                RectTransform ctrt = cTxtObj.GetComponent<RectTransform>();
                ctrt.anchorMin = Vector2.zero;
                ctrt.anchorMax = Vector2.one;
                ctrt.offsetMin = Vector2.zero;
                ctrt.offsetMax = Vector2.zero;
            }
        }

        // 2) Botonera inferior dentro de la misma Pantalla (Imprimir, Limpiar, Random)
        GameObject barObj = new GameObject("BarraBotones");
        barObj.transform.SetParent(panelObj.transform, false);
        RectTransform barRt = barObj.AddComponent<RectTransform>();
        barRt.anchorMin = new Vector2(0f, 0f);
        barRt.anchorMax = new Vector2(1f, 0f);
        barRt.pivot = new Vector2(0.5f, 0f);
        barRt.anchoredPosition = new Vector2(0f, 5f);
        barRt.sizeDelta = new Vector2(-12f, 28f);

        HorizontalLayoutGroup hlg = barObj.AddComponent<HorizontalLayoutGroup>();
        hlg.spacing = 6f;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = true;
        hlg.childForceExpandHeight = true;

        CreateMonitorButton(barObj.transform, "Btn_Mon_Imprimir", "Imprimir", new Color(0.15f, 0.65f, 0.30f), null, ctrl, nameof(ControlMonitorDibujo.ImprimirEnRobot));
        CreateMonitorButton(barObj.transform, "Btn_Mon_Limpiar",  "Limpiar",  new Color(0.75f, 0.25f, 0.25f), null, ctrl, nameof(ControlMonitorDibujo.LimpiarPuntos));
        CreateMonitorButton(barObj.transform, "Btn_Mon_Random",   "Random",   new Color(0.20f, 0.45f, 0.80f), null, ctrl, nameof(ControlMonitorDibujo.IniciarRandomModerado));

        Selection.activeGameObject = canvasObj;
        EditorGUIUtility.PingObject(canvasObj);
        Debug.Log("¡Cuadrícula 8x8 + botonera creada y orientada hacia CamaraPantalla!");
    }

    private static void CreateMonitorButton(
        Transform parent, string name, string label, Color color,
        UnityEngine.Events.UnityAction dummy, ControlMonitorDibujo target, string methodName)
    {
        GameObject btnObj = new GameObject(name);
        btnObj.transform.SetParent(parent, false);
        Image img = btnObj.AddComponent<Image>();
        img.color = color;
        Button btn = btnObj.AddComponent<Button>();

        // Enlazar evento persistente en el Inspector
        var method = typeof(ControlMonitorDibujo).GetMethod(methodName);
        if (method != null)
        {
            var action = System.Delegate.CreateDelegate(typeof(UnityEngine.Events.UnityAction), target, method) as UnityEngine.Events.UnityAction;
            UnityEventTools.AddPersistentListener(btn.onClick, action);
        }

        GameObject txtObj = new GameObject("Text");
        txtObj.transform.SetParent(btnObj.transform, false);
        Text txt = txtObj.AddComponent<Text>();
        txt.text = label;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.fontSize = 18;
        txt.color = Color.white;
        txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        RectTransform trt = txtObj.GetComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;
    }
}
