using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

/// <summary>
/// Punto de trayectoria FDM en el marco local de la cama (02_Cama_Y).
/// </summary>
public struct PrintWaypoint
{
    public Vector3 localPosOnBed;
    public bool isExtruding;

    public PrintWaypoint(Vector3 pos, bool extrude)
    {
        localPosOnBed = pos;
        isExtruding = extrude;
    }
}

/// <summary>
/// Lector ligero de archivos .gcode reales (PrusaSlicer / Bambu Studio / Cura).
/// Interpreta G0/G1 (X, Y, Z, E), G90/G91, M82/M83 y G92, detecta tramos de extrusión vs. travel,
/// y centra/escala automáticamente la pieza sobre el área alcanzable de la cama MK52.
/// </summary>
public static class GCodeParser
{
    public static List<PrintWaypoint> LoadAndFit(
        string filePath,
        Vector3 bedTargetCenterLocal,
        float maxRadiusMeters = 0.038f,
        float maxHeightMeters = 0.070f,
        float minStepMeters = 0.004f,
        int maxWaypoints = 500)
    {
        var result = new List<PrintWaypoint>();
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            Debug.LogWarning($"[GCodeParser] No se encontró el archivo G-code: {filePath}");
            return result;
        }

        // 1) Parseo bruto en milímetros (coordenadas G-code: X derecha, Y fondo, Z altura)
        var rawPoints = new List<(Vector3 mm, bool extrude)>();
        bool absXYZ = true;
        bool absE = true;
        float x = 0f, y = 0f, z = 0f, e = 0f;

        using (var reader = new StreamReader(filePath))
        {
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                int commentIdx = line.IndexOf(';');
                if (commentIdx >= 0) line = line.Substring(0, commentIdx);
                line = line.Trim();
                if (line.Length == 0) continue;

                string[] tokens = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (tokens.Length == 0) continue;

                string cmd = tokens[0].ToUpperInvariant();
                if (cmd == "G90") { absXYZ = true; continue; }
                if (cmd == "G91") { absXYZ = false; continue; }
                if (cmd == "M82") { absE = true; continue; }
                if (cmd == "M83") { absE = false; continue; }
                if (cmd == "G92")
                {
                    foreach (string tok in tokens)
                    {
                        if (tok.Length > 1 && (tok[0] == 'E' || tok[0] == 'e') && TryParseFloat(tok.Substring(1), out float newE))
                            e = newE;
                    }
                    continue;
                }

                if (cmd != "G0" && cmd != "G1") continue;

                float nx = x, ny = y, nz = z, ne = e;
                bool hasMove = false;
                bool hasE = false;

                for (int i = 1; i < tokens.Length; i++)
                {
                    string tok = tokens[i];
                    if (tok.Length < 2) continue;
                    char axis = char.ToUpperInvariant(tok[0]);
                    if (!TryParseFloat(tok.Substring(1), out float val)) continue;

                    switch (axis)
                    {
                        case 'X': nx = absXYZ ? val : x + val; hasMove = true; break;
                        case 'Y': ny = absXYZ ? val : y + val; hasMove = true; break;
                        case 'Z': nz = absXYZ ? val : z + val; hasMove = true; break;
                        case 'E': ne = absE ? val : e + val; hasE = true; break;
                    }
                }

                bool extruding = (cmd == "G1") && hasE && (ne > e + 1e-5f);
                x = nx; y = ny; z = nz; e = ne;

                // Ignorar purgas iniciales fuera de pieza (Z <= 0 o movimientos antes de empezar a extruir)
                if (hasMove && (extruding || rawPoints.Count > 0))
                {
                    rawPoints.Add((new Vector3(x, y, z), extruding));
                }
            }
        }

        if (rawPoints.Count == 0)
        {
            Debug.LogWarning("[GCodeParser] El archivo no contenía movimientos G1 con extrusión.");
            return result;
        }

        // 2) Calcular caja envolvente solo de los puntos con extrusión (para centrar bien la pieza)
        float minX = float.MaxValue, maxX = float.MinValue;
        float minY = float.MaxValue, maxY = float.MinValue;
        float minZ = float.MaxValue, maxZ = float.MinValue;

        foreach (var pt in rawPoints)
        {
            if (!pt.extrude) continue;
            if (pt.mm.x < minX) minX = pt.mm.x;
            if (pt.mm.x > maxX) maxX = pt.mm.x;
            if (pt.mm.y < minY) minY = pt.mm.y;
            if (pt.mm.y > maxY) maxY = pt.mm.y;
            if (pt.mm.z < minZ) minZ = pt.mm.z;
            if (pt.mm.z > maxZ) maxZ = pt.mm.z;
        }

        float cx = 0.5f * (minX + maxX);
        float cy = 0.5f * (minY + maxY);
        float spanXY = Mathf.Max(maxX - minX, maxY - minY, 1f);
        float spanZ = Mathf.Max(maxZ - minZ, 1f);

        // Escala uniforme para encajar cómodamente en el área alcanzable de la cama
        float scaleXY = (maxRadiusMeters * 2f) / spanXY;
        float scaleZ = maxHeightMeters / spanZ;
        float scale = Mathf.Min(scaleXY, scaleZ);

        // 3) Convertir al marco local de la cama (G-code Y -> Unity X cama, G-code Z -> Unity Y altura, G-code X -> Unity Z cabezal)
        Vector3 lastAdded = new Vector3(999f, 999f, 999f);
        foreach (var pt in rawPoints)
        {
            float ux = bedTargetCenterLocal.x + (pt.mm.y - cy) * scale;
            float uy = bedTargetCenterLocal.y + Mathf.Max(0f, pt.mm.z - minZ) * scale;
            float uz = bedTargetCenterLocal.z + (pt.mm.x - cx) * scale;
            Vector3 localPos = new Vector3(ux, uy, uz);

            if (result.Count == 0 || !pt.extrude || Vector3.Distance(localPos, lastAdded) >= minStepMeters)
            {
                result.Add(new PrintWaypoint(localPos, pt.extrude));
                lastAdded = localPos;
                if (result.Count >= maxWaypoints) break;
            }
        }

        Debug.Log($"[GCodeParser] Cargados {result.Count} waypoints desde {Path.GetFileName(filePath)} (escala {scale * 1000f:F2}x).");
        return result;
    }

    private static bool TryParseFloat(string s, out float value)
    {
        return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}
