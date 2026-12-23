; Muestra de G-code real (Prisma hueco con relleno cruzado en 4 capas)
; Puedes sustituirlo o añadir cualquier .gcode de Bambu Studio / PrusaSlicer en Assets/StreamingAssets/
G90
M82
G92 E0
; Capa 1 (Z = 0.2 mm)
G0 X0 Y0 Z0.2
G1 X40 Y0 Z0.2 E2.0
G1 X40 Y40 Z0.2 E4.0
G1 X0 Y40 Z0.2 E6.0
G1 X0 Y0 Z0.2 E8.0
; Relleno capa 1
G0 X6 Y6 Z0.2
G1 X34 Y6 Z0.2 E9.5
G1 X34 Y16 Z0.2 E10.0
G1 X6 Y16 Z0.2 E11.5
G1 X6 Y26 Z0.2 E12.0
G1 X34 Y26 Z0.2 E13.5
G1 X34 Y34 Z0.2 E14.0
G1 X6 Y34 Z0.2 E15.5
; Capa 2 (Z = 6.0 mm visuales)
G0 X0 Y0 Z6.0
G1 X40 Y0 Z6.0 E17.5
G1 X40 Y40 Z6.0 E19.5
G1 X0 Y40 Z6.0 E21.5
G1 X0 Y0 Z6.0 E23.5
; Relleno cruzado 90 grados
G0 X6 Y6 Z6.0
G1 X6 Y34 Z6.0 E25.0
G1 X16 Y34 Z6.0 E25.5
G1 X16 Y6 Z6.0 E27.0
G1 X26 Y6 Z6.0 E27.5
G1 X26 Y34 Z6.0 E29.0
G1 X34 Y34 Z6.0 E29.5
G1 X34 Y6 Z6.0 E31.0
; Capa 3 (Z = 12.0 mm visuales)
G0 X5 Y5 Z12.0
G1 X35 Y5 Z12.0 E33.0
G1 X35 Y35 Z12.0 E35.0
G1 X5 Y35 Z12.0 E37.0
G1 X5 Y5 Z12.0 E39.0
; Capa 4 (Z = 18.0 mm visuales)
G0 X10 Y10 Z18.0
G1 X30 Y10 Z18.0 E40.5
G1 X30 Y30 Z18.0 E42.0
G1 X10 Y30 Z18.0 E43.5
G1 X10 Y10 Z18.0 E45.0
