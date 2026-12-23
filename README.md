# Gemelo Digital y Control por RL de una Impresora 3D Original Prusa MK4S (Unity + ML-Agents)

Proyecto de modelado físico, entrenamiento mediante aprendizaje por refuerzo (PPO) y demostración interactiva de una impresora 3D **Original Prusa MK4S** en **Unity 6** con **ML-Agents**, empleando articulaciones prismáticas reales (`ArticulationBody`) y control de velocidad objetivo (`ArticulationDrive.targetVelocity`).

- **Autor:** Samuel Francisco Vera García
- **Titulación:** Grado en Ingeniería Informática Industrial y Robótica — Universitat Politècnica de València (Campus d'Alcoi)

---

## Estructura del repositorio

El repositorio contiene los **dos proyectos de Unity separados** según su finalidad:

```text
.
├── ImpresoraPruebas/                # Versión definitiva de pruebas y demostración interactiva
│   ├── Assets/
│   │   ├── PrusaAgent.cs            # Agente ML-Agents con modos de impresión, PLA continuo y guía
│   │   ├── ControlMonitorDibujo.cs  # Gestión de cámaras y cuadrícula 8x8 interactiva en pantalla
│   │   ├── GCodeParser.cs           # Lector de trayectorias .gcode
│   │   ├── A.onnx                   # Modelo final entrenado (prusa_lento_v3, 100 % de aciertos)
│   │   └── Scenes/
│   │       └── SampleScene.unity
│   ├── Packages/                    # Dependencias Unity (ML-Agents 4.2.0, URP 17.6.0)
│   └── ProjectSettings/
└── Entreno Impresora/               # Proyecto dedicado al entrenamiento masivo (malla de 72 agentes)
    ├── Assets/
    │   ├── PrusaAgent.cs            # Agente configurado para entrenamiento PPO con currículum
    │   ├── RandomObjective.cs       # Generador de objetivos aleatorios sobre la cama
    │   ├── GCodeParser.cs
    │   └── Scenes/
    │       └── SampleScene.unity
    ├── config/
    │   ├── prusa_lento_preciso.yaml # Configuración final PPO + currículum (15 mm → 5 mm, 1.5M pasos)
    │   └── prusa_ppo.yaml           # Configuración inicial de referencia
    ├── models/
    │   └── A.onnx                   # Modelo final exportado tras prusa_lento_v3
    ├── Packages/
    └── ProjectSettings/
```

---

## Requisitos previos

### 1. Para ejecutar la simulación y pruebas (inferencia en Unity)
- **Unity Hub** con **Unity Editor `6000.6.2f1`** (Unity 6).
- Paquetes de Unity: `com.unity.ml-agents` (`4.2.0`), `com.unity.ai.inference` (`2.6.1`), `com.unity.render-pipelines.universal` (`17.6.0`) y `com.unity.inputsystem` (`1.20.0`).

#### Cómo añadir/verificar el paquete ML-Agents en Unity
Al abrir cualquiera de los dos proyectos, Unity descarga automáticamente las dependencias definidas en `Packages/manifest.json`. Si necesitas añadir el paquete manualmente o comprobar su instalación:
1. En Unity, abre **`Window → Package Manager`**.
2. Pulsa el botón **`+`** (esquina superior izquierda) y selecciona **`Install package by name...`** (o **`Add package by name...`**).
3. En **Name**, escribe `com.unity.ml-agents` y en **Version**, escribe `4.2.0` (opcional), luego pulsa **Install**.
4. Comprueba que también aparece instalado **Inference Engine** (`com.unity.ai.inference`, versión `2.6.1`), necesario para ejecutar el modelo `A.onnx`.

### 2. Para reproducir el entrenamiento (entorno Python)
- **Python `3.10.12`** (versión exacta probada con ML-Agents 1.1.0).
- **ML-Agents Python (`1.1.0`)** y **PyTorch (`2.2.2`)**.

#### Crear el entorno virtual con Python `3.10.12` (Windows PowerShell)

**Opción A — Usando `venv` (con Python 3.10 instalado en el sistema):**
```powershell
py -3.10 -m venv .venv_mlagents
.\.venv_mlagents\Scripts\Activate.ps1
python --version   # Debe mostrar Python 3.10.12
python -m pip install --upgrade pip
pip install torch==2.2.2
pip install mlagents==1.1.0
```

**Opción B — Usando Conda / Miniconda:**
```powershell
conda create -n mlagents python=3.10.12 -y
conda activate mlagents
pip install torch==2.2.2
pip install mlagents==1.1.0
```

---

## Instrucciones de instalación y ejecución

### A. Ejecutar la versión definitiva de pruebas (`ImpresoraPruebas`)

1. Clonar o descargar este repositorio:
   ```powershell
   git clone https://github.com/wormi10/Trabajo-Complementario-Impresora-M4ks.git
   ```
2. Abrir **Unity Hub** → **Add** → **Add project from disk** y seleccionar la carpeta `ImpresoraPruebas/`.
3. Abrir el proyecto con **Unity `6000.6.2f1`**.
4. Abrir la escena `Assets/Scenes/SampleScene.unity`.
5. Verificar en el objeto de la impresora (`PrusaAgent` + `Behavior Parameters`) que:
   - **Behavior Name:** `PrusaMK4SController`
   - **Model:** `Assets/A.onnx`
   - **Behavior Type:** `Inference Only`
6. Pulsar **Play** en el Editor de Unity.

#### Controles en la escena de pruebas
Al iniciar, la impresora permanece en modo **Espera** hasta que el usuario interactúa con la interfaz:
- **Cambiar Cámara:** alterna entre las vistas de la impresora y la vista de la pantalla de dibujo (cuadrícula 8×8).
- **Cuadrícula 8×8 (vista de pantalla):** clic sobre las celdas para definir en orden los puntos del patrón a imprimir.
- **Imprimir Figura:** envía los puntos seleccionados a la impresora y comienza el recorrido depositando PLA continuo.
- **Limpiar Puntos:** detiene la impresión actual y reinicia el diseño seleccionado.
- También puede cambiarse `Print Mode` directamente en el Inspector de `PrusaAgent` (`Espera`, `Aleatorio`, `CuadradoConRelleno`, `Circulo`, `Triangulo`, `Estrella`, `ArchivoGCode`, `DibujoPantalla`).

---

### B. Reproducir el entrenamiento (`Entreno Impresora`)

1. Abrir la carpeta `Entreno Impresora/` en **Unity Hub** con **Unity `6000.6.2f1`**.
2. Abrir `Assets/Scenes/SampleScene.unity` y comprobar que **Behavior Type** está en `Default` y **Model** en `None`.
3. Activar el entorno virtual de Python y situarse en la carpeta `Entreno Impresora/`:

   ```powershell
   cd "Entreno Impresora"
   mlagents-learn config/prusa_lento_preciso.yaml --run-id=prusa_lento_v3 --force
   ```

4. Pulsar **Play** en Unity cuando la consola lo solicite.
5. Para entrenar en modo *headless* (sin gráficos) a partir de una *Build* ejecutable (`PrusaTrain/Entreno Impresora.exe`):

   ```powershell
   mlagents-learn config/prusa_lento_preciso.yaml --env="PrusaTrain/Entreno Impresora.exe" --no-graphics --run-id=prusa_lento_v3 --force
   ```

6. Para visualizar las curvas de entrenamiento en TensorBoard:

   ```powershell
   tensorboard --logdir results
   ```

---

## Resumen técnico del controlador RL

- **Cinemática física:** 3 articulaciones prismáticas (`ArticulationBody`) para cama en Y (`02_Cama_Y`), puente en Z (`03_Puente_Z`) y cabezal en X (`04_Cabezal_X`), accionadas por velocidad objetivo (`maxPrintSpeed = 0.025 m/s = 25 mm/s`, `damping = 200`).
- **Currículum (`prusa_lento_preciso.yaml`):** reducción automática del radio de tolerancia objetivo de `15 mm` → `10 mm` → `5 mm`, con permanencia de `0.5 s` sobre cada punto para validar la parada precisa.
- **Entrenamiento:** 72 agentes en paralelo durante 1.5 millones de pasos con PPO (`batch_size = 512`, `buffer_size = 8192`, `hidden_units = 128`, `num_layers = 2`).
