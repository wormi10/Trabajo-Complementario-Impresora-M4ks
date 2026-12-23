using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;
using UnityEngine.InputSystem;

public class PrusaAgent : Agent
{
    public enum PrintMode
    {
        Espera,
        Aleatorio,
        CuadradoConRelleno,
        Circulo,
        Triangulo,
        Estrella,
        ArchivoGCode,
        DibujoPantalla
    }

    [Header("1. Referencias físicas")]
    public ArticulationBody bedYBody;     // Cama (Unity X)
    public ArticulationBody bridgeZBody;  // Puente (Unity Y)
    public ArticulationBody headXBody;    // Cabezal (Unity Z)

    [Header("2. Boquilla y Meta")]
    public Transform nozzleTip;
    public Transform targetPoint;

    [Header("3. Parámetros dinámicos")]
    public float maxForceX = 20f;
    public float maxForceY = 30f;
    public float maxForceZ = 35f;
    [Range(0.005f, 0.12f)]
    [Tooltip("Velocidad máxima real tipo motor paso a paso (0.025 = 25 mm/s)")]
    public float maxPrintSpeed = 0.025f;
    [Tooltip("Tiempo de espera en segundos sobre cada punto antes de pasar al siguiente")]
    public float dwellTimePerPoint = 0.5f;
    [Range(0.1f, 1.0f)]
    public float speedScale = 1.0f;
    public float minBedMass = 0.8f;
    public float maxBedMass = 2.0f;
    public float reachDistance = 0.006f;

    [Header("4. Selector de Figuras, Relleno y G-Code")]
    public PrintMode printMode = PrintMode.Espera;
    [Tooltip("Nombre del archivo dentro de Assets/StreamingAssets/ o ruta completa a cualquier .gcode")]
    public string gcodeFileName = "muestra_cubo.gcode";
    public int maxGCodeWaypoints = 500;
    [Range(0.015f, 0.042f)]
    public float figureRadius = 0.035f;   // 35 mm radio -> pieza de 70x70 mm
    [Range(1, 8)]
    public int layers = 4;                // Número de capas en Z (modos geométricos)
    public float layerHeight = 0.008f;    // Altura visual entre capas (8 mm)
    [Range(2, 10)]
    public int infillLines = 5;           // Líneas de relleno zigzag en CuadradoConRelleno

    [Header("5. Cordón continuo de PLA y Guía Transparente (Ghost Path)")]
    [Tooltip("Arrastra aquí tu material 'Material' (Assets/Material.mat)")]
    public Material filamentMaterial;
    public bool depositFilament = true;
    [Tooltip("Si está activo, también deja cordón de PLA en modo Aleatorio")]
    public bool extrudeInRandomMode = true;
    public float filamentDiameter = 0.0045f; // Grosor del cordón continuo (4.5 mm visual)
    public float segmentMinLength = 0.0025f; // Longitud mínima de cada tramo continuo
    public bool showGhostPath = true;
    public Color ghostPathColor = new Color(0.2f, 0.85f, 1.0f, 0.35f);

    // Centro 100% alcanzable sobre la superficie de la cama MK52 (PadDibujo está en Y = 0.077)
    private readonly Vector3 bedCenterLocal = new Vector3(0.086f, 0.082f, 0.0f);
    private readonly Vector3 figureCenterLocal = new Vector3(0.061f, 0.083f, 0.0f);

    private List<PrintWaypoint> waypoints = new List<PrintWaypoint>();
    private List<PrintWaypoint> customScreenWaypoints = new List<PrintWaypoint>();
    private int waypointIndex = 0;
    private float prevDistance;
    private float dwellTimer = 0f;

    // Contenedor del cordón continuo de PLA, línea guía y chorro de extrusión en boquilla
    private Transform filamentContainer;
    private LineRenderer ghostLine;
    private GameObject nozzleExtrudeGlow;
    private Material activeFilamentMat;
    private Vector3 lastBeadLocalPos;
    private bool hasLastBead;

    public override void Initialize()
    {
        if (bedYBody != null)
        {
            GameObject cont = new GameObject("PrintedPLA_Continuous");
            cont.transform.SetParent(bedYBody.transform, false);
            filamentContainer = cont.transform;

            // Guía transparente (ghost path) pegada a la cama
            GameObject ghostObj = new GameObject("GhostPath");
            ghostObj.transform.SetParent(bedYBody.transform, false);
            ghostLine = ghostObj.AddComponent<LineRenderer>();
            ghostLine.useWorldSpace = false; // Coordenadas locales de la cama -> se mueve con ella!
            ghostLine.startWidth = 0.0018f;
            ghostLine.endWidth = 0.0018f;
            ghostLine.material = new Material(Shader.Find("Sprites/Default"));
            ghostLine.startColor = ghostPathColor;
            ghostLine.endColor = ghostPathColor;
        }

        if (filamentMaterial != null)
        {
            activeFilamentMat = filamentMaterial;
        }
        else
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            activeFilamentMat = new Material(sh);
            activeFilamentMat.color = new Color(0.15f, 0.85f, 0.25f);
        }

        // Pequeño hilo visual en la punta de la boquilla que se enciende solo cuando extruye
        if (nozzleTip != null)
        {
            nozzleExtrudeGlow = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            nozzleExtrudeGlow.name = "ExtrusionStream";
            Destroy(nozzleExtrudeGlow.GetComponent<Collider>());
            nozzleExtrudeGlow.transform.SetParent(nozzleTip, false);
            nozzleExtrudeGlow.transform.localPosition = new Vector3(0f, -0.003f, 0f);
            nozzleExtrudeGlow.transform.localScale = new Vector3(filamentDiameter * 0.85f, 0.0035f, filamentDiameter * 0.85f);
            nozzleExtrudeGlow.GetComponent<Renderer>().sharedMaterial = activeFilamentMat;
            nozzleExtrudeGlow.SetActive(false);
        }
    }

    // 1) REINICIO DE EPISODIO
    public override void OnEpisodeBegin()
    {
        bedYBody.mass = Random.Range(minBedMass, maxBedMass);

        ResetJoint(bedYBody, -0.12f);
        ResetJoint(bridgeZBody, 0.02f);
        ResetJoint(headXBody, 0f);

        ClearFilament();
        BuildWaypointsForMode();
        UpdateGhostPath();
        waypointIndex = 0;
        dwellTimer = 0f;

        if (printMode == PrintMode.Espera)
        {
            targetPoint.localPosition = figureCenterLocal;
        }
        else if (printMode == PrintMode.Aleatorio)
        {
            SetRandomTarget();
        }
        else if (waypoints.Count > 0)
        {
            targetPoint.localPosition = waypoints[0].localPosOnBed;
        }

        prevDistance = Vector3.Distance(nozzleTip.position, targetPoint.position);
    }

    private void SetAxisVelocityDrive(ArticulationBody body, float targetVel, float forceLimit)
    {
        if (body == null) return;
        body.jointFriction = 0f;
        var drive = body.xDrive;
        drive.stiffness = 0f;
        drive.damping = 200f;
        drive.forceLimit = forceLimit;
        drive.targetVelocity = targetVel;
        body.xDrive = drive;
    }

    private void ResetJoint(ArticulationBody body, float pos)
    {
        body.jointPosition = new ArticulationReducedSpace(pos);
        body.jointVelocity = new ArticulationReducedSpace(0f);
        body.jointForce    = new ArticulationReducedSpace(0f);
        SetAxisVelocityDrive(body, 0f, 35f);
    }

    private void SetRandomTarget()
    {
        // Random moderado: siempre bien dentro del área segura de la cama y separado >= 3 cm del punto anterior
        Vector3 prev = targetPoint.localPosition;
        Vector3 candidate = bedCenterLocal;
        for (int tries = 0; tries < 10; tries++)
        {
            candidate = bedCenterLocal + new Vector3(
                Random.Range(-0.055f, 0.015f),
                Random.Range(0.002f, 0.045f),
                Random.Range(-0.055f, 0.055f)
            );
            if (Vector3.Distance(candidate, prev) >= 0.03f) break;
        }
        targetPoint.localPosition = candidate;
    }

    // GENERADOR DE TRAYECTORIAS (GEOMÉTRICAS O DESDE ARCHIVO .GCODE REAL)
    private void BuildWaypointsForMode()
    {
        waypoints.Clear();
        if (printMode == PrintMode.Espera || printMode == PrintMode.Aleatorio) return;

        if (printMode == PrintMode.DibujoPantalla)
        {
            waypoints = new List<PrintWaypoint>(customScreenWaypoints);
            return;
        }

        if (printMode == PrintMode.ArchivoGCode)
        {
            string fullPath = Path.IsPathRooted(gcodeFileName)
                ? gcodeFileName
                : Path.Combine(Application.streamingAssetsPath, gcodeFileName);

            waypoints = GCodeParser.LoadAndFit(
                fullPath,
                figureCenterLocal,
                maxRadiusMeters: figureRadius,
                maxHeightMeters: 0.065f,
                minStepMeters: 0.004f,
                maxWaypoints: maxGCodeWaypoints
            );
            return;
        }

        float r = figureRadius;

        for (int layer = 0; layer < layers; layer++)
        {
            float y = figureCenterLocal.y + layer * layerHeight;

            if (printMode == PrintMode.CuadradoConRelleno)
            {
                Vector3[] sq =
                {
                    new Vector3(figureCenterLocal.x - r, y, figureCenterLocal.z - r),
                    new Vector3(figureCenterLocal.x + r, y, figureCenterLocal.z - r),
                    new Vector3(figureCenterLocal.x + r, y, figureCenterLocal.z + r),
                    new Vector3(figureCenterLocal.x - r, y, figureCenterLocal.z + r)
                };
                AddClosedPolygon(sq, 3);

                float inner = r * 0.85f;
                bool flipAxis = (layer % 2 == 1);
                for (int i = 0; i < infillLines; i++)
                {
                    float t = (infillLines == 1) ? 0.5f : (float)i / (infillLines - 1);
                    float offset = Mathf.Lerp(-inner, inner, t);
                    float a = (i % 2 == 0) ? -inner : inner;
                    float b = -a;

                    Vector3 p1 = flipAxis
                        ? new Vector3(figureCenterLocal.x + a, y, figureCenterLocal.z + offset)
                        : new Vector3(figureCenterLocal.x + offset, y, figureCenterLocal.z + a);
                    Vector3 p2 = flipAxis
                        ? new Vector3(figureCenterLocal.x + b, y, figureCenterLocal.z + offset)
                        : new Vector3(figureCenterLocal.x + offset, y, figureCenterLocal.z + b);

                    waypoints.Add(new PrintWaypoint(p1, i > 0));
                    waypoints.Add(new PrintWaypoint(p2, true));
                }
            }
            else if (printMode == PrintMode.Circulo)
            {
                int segs = 20;
                for (int i = 0; i <= segs; i++)
                {
                    float ang = 2f * Mathf.PI * i / segs;
                    Vector3 pos = new Vector3(
                        figureCenterLocal.x + Mathf.Cos(ang) * r,
                        y,
                        figureCenterLocal.z + Mathf.Sin(ang) * r
                    );
                    waypoints.Add(new PrintWaypoint(pos, i > 0));
                }
            }
            else if (printMode == PrintMode.Triangulo)
            {
                Vector3[] tri = new Vector3[3];
                for (int i = 0; i < 3; i++)
                {
                    float ang = 2f * Mathf.PI * i / 3f;
                    tri[i] = new Vector3(
                        figureCenterLocal.x + Mathf.Cos(ang) * r,
                        y,
                        figureCenterLocal.z + Mathf.Sin(ang) * r
                    );
                }
                AddClosedPolygon(tri, 4);
            }
            else if (printMode == PrintMode.Estrella)
            {
                Vector3[] star = new Vector3[10];
                for (int i = 0; i < 10; i++)
                {
                    float ang = 2f * Mathf.PI * i / 10f;
                    float rad = (i % 2 == 0) ? r : r * 0.45f;
                    star[i] = new Vector3(
                        figureCenterLocal.x + Mathf.Cos(ang) * rad,
                        y,
                        figureCenterLocal.z + Mathf.Sin(ang) * rad
                    );
                }
                AddClosedPolygon(star, 2);
            }
        }
    }

    private void AddClosedPolygon(Vector3[] corners, int stepsPerEdge)
    {
        bool first = true;
        for (int i = 0; i < corners.Length; i++)
        {
            Vector3 a = corners[i];
            Vector3 b = corners[(i + 1) % corners.Length];
            for (int s = 0; s < stepsPerEdge; s++)
            {
                waypoints.Add(new PrintWaypoint(Vector3.Lerp(a, b, (float)s / stepsPerEdge), !first));
                first = false;
            }
        }
        waypoints.Add(new PrintWaypoint(corners[0], true));
    }

    private void UpdateGhostPath()
    {
        if (ghostLine == null) return;
        bool active = showGhostPath && printMode != PrintMode.Espera && printMode != PrintMode.Aleatorio && waypoints.Count > 1;
        ghostLine.enabled = active;
        if (!active) return;

        ghostLine.startColor = ghostPathColor;
        ghostLine.endColor = ghostPathColor;
        ghostLine.positionCount = waypoints.Count;
        for (int i = 0; i < waypoints.Count; i++)
            ghostLine.SetPosition(i, waypoints[i].localPosOnBed);
    }

    // 2) OBSERVACIONES (10 floats -> 100% compatible con tu .onnx ya entrenado)
    public override void CollectObservations(VectorSensor sensor)
    {
        Vector3 error = targetPoint.position - nozzleTip.position;
        sensor.AddObservation(error / 0.25f);
        sensor.AddObservation(headXBody.jointPosition[0] / 0.125f);
        // Compensa el desfase de anclaje X entre entreno impresora (-0.153 cama, +0.057 puente) e ImpresoraPruebas (0, 0)
        sensor.AddObservation((bedYBody.jointPosition[0] + 0.210f) / 0.18f);
        sensor.AddObservation(bridgeZBody.jointPosition[0] / 0.165f);
        sensor.AddObservation(Mathf.Clamp(headXBody.jointVelocity[0] / 0.1f, -1f, 1f));
        sensor.AddObservation(Mathf.Clamp(bedYBody.jointVelocity[0] / 0.1f, -1f, 1f));
        sensor.AddObservation(Mathf.Clamp(bridgeZBody.jointVelocity[0] / 0.1f, -1f, 1f));
        sensor.AddObservation((bedYBody.mass - minBedMass) / (maxBedMass - minBedMass));
    }

    // En modo Espera, frenar suavemente los 3 ejes a velocidad 0
    void FixedUpdate()
    {
        if (printMode == PrintMode.Espera)
        {
            SetAxisVelocityDrive(headXBody,   0f, maxForceX);
            SetAxisVelocityDrive(bedYBody,    0f, maxForceY);
            SetAxisVelocityDrive(bridgeZBody, 0f, maxForceZ);
            if (nozzleExtrudeGlow != null) nozzleExtrudeGlow.SetActive(false);
        }
    }

    // 3) ACCIONES (CONTROL DE VELOCIDAD PASO A PASO), CORDÓN CONTINUO DE PLA Y RECOMPENSA
    public override void OnActionReceived(ActionBuffers actions)
    {
        // En modo Espera el robot permanece quieto esperando órdenes desde la Pantalla
        if (printMode == PrintMode.Espera)
            return;

        float uX = Mathf.Clamp(actions.ContinuousActions[0], -1f, 1f);
        float uY = Mathf.Clamp(actions.ContinuousActions[1], -1f, 1f);
        float uZ = Mathf.Clamp(actions.ContinuousActions[2], -1f, 1f);

        // Control físico real por velocidad objetivo (nunca supera maxPrintSpeed)
        float vMax = Mathf.Max(0.005f, maxPrintSpeed);
        SetAxisVelocityDrive(headXBody,   uX * vMax,        maxForceX);
        SetAxisVelocityDrive(bedYBody,    uY * vMax,        maxForceY);
        SetAxisVelocityDrive(bridgeZBody, uZ * vMax * 0.8f, maxForceZ);

        // Depositar cordón continuo de PLA cuando está extruyendo
        bool shouldExtrude = false;
        if (depositFilament)
        {
            if (printMode == PrintMode.Aleatorio)
                shouldExtrude = extrudeInRandomMode;
            else if (waypointIndex < waypoints.Count)
                shouldExtrude = waypoints[waypointIndex].isExtruding;
        }

        if (nozzleExtrudeGlow != null)
            nozzleExtrudeGlow.SetActive(shouldExtrude);

        if (shouldExtrude)
            TryDepositContinuousBead();
        else
            hasLastBead = false; // Cortar extrusión en desplazamientos en vacío (travel)

        float distance = Vector3.Distance(nozzleTip.position, targetPoint.position);
        float progreso = (prevDistance - distance) * 5.0f;
        float cercania = Mathf.Exp(-distance / 0.04f) * 0.03f;
        AddReward(progreso + cercania - 0.002f);

        if (distance <= reachDistance)
        {
            // Frenar y mantener 1 segundo exacto sobre cada punto antes de avanzar al siguiente
            dwellTimer += Time.fixedDeltaTime * 2f; // DecisionPeriod = 2
            if (dwellTimer < dwellTimePerPoint)
            {
                prevDistance = distance;
                return;
            }
            dwellTimer = 0f;
            AddReward(2.0f);

            if (printMode == PrintMode.Aleatorio)
            {
                SetRandomTarget();
                prevDistance = Vector3.Distance(nozzleTip.position, targetPoint.position);
                return;
            }
            else
            {
                waypointIndex++;
                if (waypointIndex >= waypoints.Count)
                {
                    AddReward(3.0f);
                    // Al terminar un dibujo desde pantalla, quedarse parado mostrando la pieza
                    if (printMode == PrintMode.DibujoPantalla)
                    {
                        printMode = PrintMode.Espera;
                        return;
                    }
                    EndEpisode();
                    return;
                }
                targetPoint.localPosition = waypoints[waypointIndex].localPosOnBed;
                prevDistance = Vector3.Distance(nozzleTip.position, targetPoint.position);
                return;
            }
        }
        else
        {
            dwellTimer = 0f;
        }

        prevDistance = distance;
    }

    /// <summary>
    /// Crea un segmento cilíndrico continuo entre el último punto extruido y la punta actual
    /// de la boquilla, usando el material 'filamentMaterial' y anclado a la cama.
    /// </summary>
    private void TryDepositContinuousBead()
    {
        if (filamentContainer == null) return;
        Vector3 currLocal = bedYBody.transform.InverseTransformPoint(nozzleTip.position);

        // Garantizar que SOLO extruye cuando la punta está encima de la cama y SIEMPRE visible por encima de PadDibujo (Y=0.077)
        bool insideBed = currLocal.x >= -0.060f && currLocal.x <= 0.220f
                      && currLocal.z >= -0.140f && currLocal.z <= 0.140f
                      && currLocal.y >= 0.055f;
        if (!insideBed)
        {
            hasLastBead = false;
            return;
        }
        currLocal.y = Mathf.Max(currLocal.y, 0.0795f);

        if (!hasLastBead)
        {
            lastBeadLocalPos = currLocal;
            hasLastBead = true;
            return;
        }

        Vector3 diff = currLocal - lastBeadLocalPos;
        float len = diff.magnitude;
        if (len < segmentMinLength) return;

        // Evitar hilos largos si hubo un salto grande
        if (len > 0.025f)
        {
            lastBeadLocalPos = currLocal;
            return;
        }

        GameObject seg = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        Destroy(seg.GetComponent<Collider>());
        seg.transform.SetParent(filamentContainer, false);
        seg.transform.localPosition = (lastBeadLocalPos + currLocal) * 0.5f;
        seg.transform.localRotation = Quaternion.FromToRotation(Vector3.up, diff.normalized);
        // Capsule estándar mide 2 unidades de alto -> escalamos Y a (len + diámetro) / 2 para solapar suave
        seg.transform.localScale = new Vector3(filamentDiameter, (len + filamentDiameter) * 0.5f, filamentDiameter);

        var r = seg.GetComponent<Renderer>();
        r.sharedMaterial = filamentMaterial != null ? filamentMaterial : activeFilamentMat;

        lastBeadLocalPos = currLocal;
    }

    /// <summary>
    /// Recibe una figura dibujada desde el Monitor (Pantalla), cambia a modo DibujoPantalla
    /// y empieza a imprimirla inmediatamente sobre la cama.
    /// </summary>
    public void SetCustomWaypoints(List<PrintWaypoint> points)
    {
        customScreenWaypoints = new List<PrintWaypoint>(points);
        printMode = PrintMode.DibujoPantalla;
        ClearFilament();
        waypoints = new List<PrintWaypoint>(customScreenWaypoints);
        UpdateGhostPath();
        waypointIndex = 0;
        if (waypoints.Count > 0)
        {
            targetPoint.localPosition = waypoints[0].localPosOnBed;
            prevDistance = Vector3.Distance(nozzleTip.position, targetPoint.position);
        }
    }

    public void StartRandomModerado()
    {
        printMode = PrintMode.Aleatorio;
        ClearFilament();
        waypoints.Clear();
        UpdateGhostPath();
        SetRandomTarget();
        prevDistance = Vector3.Distance(nozzleTip.position, targetPoint.position);
    }

    public void DetenerYLimpiar()
    {
        printMode = PrintMode.Espera;
        ClearFilament();
        waypoints.Clear();
        UpdateGhostPath();
        ResetJoint(bedYBody, -0.12f);
        ResetJoint(bridgeZBody, 0.02f);
        ResetJoint(headXBody, 0f);
        targetPoint.localPosition = figureCenterLocal;
    }

    public Vector3 GetFigureCenterLocal() => figureCenterLocal;

    public void ClearPrintedPLA()
    {
        ClearFilament();
    }

    private void ClearFilament()
    {
        hasLastBead = false;
        if (filamentContainer == null) return;
        for (int i = filamentContainer.childCount - 1; i >= 0; i--)
            Destroy(filamentContainer.GetChild(i).gameObject);
    }

    // 4) CONTROL MANUAL (Behavior Type = Heuristic Only)
    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var cont = actionsOut.ContinuousActions;
        float x = 0f, y = 0f, z = 0f;
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) x -= 0.2f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed)  x += 0.2f;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed)    y -= 0.2f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed)  y += 0.2f;
            if (kb.eKey.isPressed) z += 0.2f;
            if (kb.qKey.isPressed) z -= 0.2f;
        }
        cont[0] = x;
        cont[1] = y;
        cont[2] = z;
    }
}
