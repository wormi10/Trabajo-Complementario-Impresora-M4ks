using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Controla las 3 cámaras y una cuadrícula rústica 8x8 de botones sobre Monitor -> Pantalla.
/// Cada clic en una casilla añade ese punto 2D en orden; al pulsar Imprimir, el robot
/// recorre esos puntos sobre la cama depositando PLA.
/// </summary>
public class ControlMonitorDibujo : MonoBehaviour
{
    [Header("1. Cámaras")]
    public Camera camaraImpresora;
    public Camera camaraImpresora2;
    public Camera camaraPantalla;

    [Header("2. Robot")]
    public PrusaAgent prusaAgent;

    [Header("3. Configuración de la Cuadrícula 8x8")]
    public int gridSize = 8;
    public float bedDrawRadius = 0.036f;
    [Range(1, 6)]
    public int capasAImprimir = 1; // 1 = dibujo 2D plano sobre la cama
    public float alturaEntreCapas = 0.007f;
    public bool invertirEjeX = false;
    public bool invertirEjeZ = false;

    [Header("Colores de Celdas")]
    public Color colorCeldaLibre = new Color(0.18f, 0.21f, 0.26f, 0.95f);
    public Color colorCeldaActiva = new Color(0.15f, 0.80f, 0.35f, 1.0f);

    private Camera[] camaras;
    private int camIndex = 0;

    private readonly List<Vector2Int> selectedCells = new List<Vector2Int>();
    private readonly List<Image> allCellImages = new List<Image>();
    private readonly List<Text> allCellTexts = new List<Text>();

    void Start()
    {
        var list = new List<Camera>();
        if (camaraImpresora != null) list.Add(camaraImpresora);
        if (camaraImpresora2 != null) list.Add(camaraImpresora2);
        if (camaraPantalla != null) list.Add(camaraPantalla);
        camaras = list.ToArray();

        // Buscar automáticamente las 64 celdas generadas dentro de Canvas_Monitor
        RegistrarCeldasDeCuadricula();
        ActivarCamara(0);
    }

    private void RegistrarCeldasDeCuadricula()
    {
        allCellImages.Clear();
        allCellTexts.Clear();

        GameObject gridObj = GameObject.Find("Cuadricula_8x8");
        if (gridObj == null) return;

        for (int i = 0; i < gridObj.transform.childCount; i++)
        {
            Transform cell = gridObj.transform.GetChild(i);
            Button btn = cell.GetComponent<Button>();
            Image img = cell.GetComponent<Image>();
            Text txt = cell.GetComponentInChildren<Text>();
            if (btn == null || img == null) continue;

            int col = i % gridSize;
            int row = i / gridSize;
            img.color = colorCeldaLibre;
            if (txt != null) txt.text = "";

            allCellImages.Add(img);
            allCellTexts.Add(txt);

            btn.onClick.RemoveAllListeners();
            int capturedCol = col;
            int capturedRow = row;
            Image capturedImg = img;
            Text capturedTxt = txt;
            btn.onClick.AddListener(() => OnCellClicked(capturedCol, capturedRow, capturedImg, capturedTxt));
        }
    }

    private void OnCellClicked(int col, int row, Image img, Text txt)
    {
        Vector2Int coord = new Vector2Int(col, row);
        selectedCells.Add(coord);
        img.color = colorCeldaActiva;
        if (txt != null) txt.text = selectedCells.Count.ToString();
    }

    /// <summary>Conectar a Btn_Camara -> OnClick()</summary>
    public void CambiarCamara()
    {
        if (camaras == null || camaras.Length == 0) return;
        camIndex = (camIndex + 1) % camaras.Length;
        ActivarCamara(camIndex);
    }

    private void ActivarCamara(int idx)
    {
        for (int i = 0; i < camaras.Length; i++)
        {
            bool active = (i == idx);
            camaras[i].enabled = active;
            var al = camaras[i].GetComponent<AudioListener>();
            if (al != null) al.enabled = active;
        }
    }

    private void IrACamaraImpresora()
    {
        if (camaraImpresora == null || camaras == null) return;
        for (int i = 0; i < camaras.Length; i++)
        {
            if (camaras[i] == camaraImpresora)
            {
                camIndex = i;
                ActivarCamara(camIndex);
                break;
            }
        }
    }

    /// <summary>Conectar a Btn_Limpiar / Btn_Mon_Limpiar -> OnClick()</summary>
    public void LimpiarPuntos()
    {
        selectedCells.Clear();
        for (int i = 0; i < allCellImages.Count; i++)
        {
            if (allCellImages[i] != null) allCellImages[i].color = colorCeldaLibre;
            if (i < allCellTexts.Count && allCellTexts[i] != null) allCellTexts[i].text = "";
        }
        if (prusaAgent != null) prusaAgent.DetenerYLimpiar();
    }

    /// <summary>Conectar a Btn_Mon_Random -> OnClick()</summary>
    public void IniciarRandomModerado()
    {
        LimpiarPuntos();
        if (prusaAgent != null) prusaAgent.StartRandomModerado();
        IrACamaraImpresora();
    }

    /// <summary>Conectar a Btn_Imprimir / Btn_Mon_Imprimir -> OnClick()</summary>
    public void ImprimirEnRobot()
    {
        if (prusaAgent == null || selectedCells.Count < 1)
        {
            Debug.LogWarning("[ControlMonitorDibujo] Haz clic en al menos 1 casilla de la cuadrícula 8x8 antes de pulsar Imprimir.");
            return;
        }

        Vector3 center = prusaAgent.GetFigureCenterLocal();
        var waypoints = new List<PrintWaypoint>();

        for (int layer = 0; layer < capasAImprimir; layer++)
        {
            float y = center.y + layer * alturaEntreCapas;
            for (int i = 0; i < selectedCells.Count; i++)
            {
                // Normalizar casilla [0..7] -> [-1 .. +1]
                float nx = ((float)selectedCells[i].x / (gridSize - 1)) * 2f - 1f;
                float nz = (1f - (float)selectedCells[i].y / (gridSize - 1)) * 2f - 1f; // fila 0 = arriba

                if (invertirEjeX) nx = -nx;
                if (invertirEjeZ) nz = -nz;

                float bedX = center.x + nz * bedDrawRadius;
                float bedZ = center.z + nx * bedDrawRadius;

                bool extrude = (i > 0);
                waypoints.Add(new PrintWaypoint(new Vector3(bedX, y, bedZ), extrude));
            }
        }

        prusaAgent.SetCustomWaypoints(waypoints);
        IrACamaraImpresora();
    }
}
