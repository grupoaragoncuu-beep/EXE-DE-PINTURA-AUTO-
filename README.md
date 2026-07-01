# EXE Dispensador de Pintura AUTO — Especificación técnica

Estación automática de dispensado de pintura (Partes A, B y C) integrando **Google Sheets**, **EXE Windows (C#)**, **Arduino** y **PLC Allen-Bradley (Point I/O)**.

Repositorio: [grupoaragoncuu-beep/EXE-DE-PINTURA-AUTO-](https://github.com/grupoaragoncuu-beep/EXE-DE-PINTURA-AUTO-)

---

## 1. Arquitectura del sistema

```mermaid
flowchart LR
  GS[Google Sheets Hoja1] -->|CSV / E3| EXE[Comm_Paint_Arduino.exe]
  EXE -->|COM6 115200| ARD[Arduino Mega]
  ARD -->|Pulsos digitales 7-20| PLC[PLC Point I/O]
  EXE -->|COM4| B1[Báscula AB]
  EXE -->|COM8| B2[Báscula C]
  PLC -->|AReady BReady CReady Estop| ARD
  OP[Operador CReady físico] --> PLC
```

| Componente | Función |
|------------|---------|
| **EXE** | Orquesta AUTO, lee básculas, envía comandos seriales, muestra timers e interfaz kiosk |
| **Arduino** | Traduce serial ↔ pulsos PLC; lee botones de campo (AReady, BReady, CReady, Estop) |
| **PLC** | Válvulas, mezcladores/haspas, enclavamientos, TON de revolvido |
| **Google Sheets** | Receta (pesos A/B/C), producto, bandera **E3** para disparar AUTO |

---

## 2. Comunicación serial (EXE)

| Puerto | Dispositivo | Baudios | Obligatorio en AUTO |
|--------|-------------|---------|-------------------|
| **COM6** | Arduino | 115200 | Sí |
| **COM4** | Báscula mezcla A/B | Configurada en app | Sí |
| **COM8** | Báscula contenedor C | Configurada en app | Sí |

Si se pierde COM de básculas durante dispensado activo, el EXE envía **`!`** al Arduino → `emergenciaBasculas()` (cierra válvulas y cancela AB/C).

---

## 3. Firmware Arduino (versión compatible)

| Ítem | Valor |
|------|--------|
| **Archivo** | `Ctrl_Paint_Dispenser_CyclesAll-InOne_-_V2.ino` |
| **Base** | `senales 500ms.ino` (lógica de piso) |
| **Adición** | Comando `!` → parada de emergencia por falla COM básculas |
| **Ciclo serial** | Lectura cada **250 ms** (`interD`) |
| **Duración pulso PLC** | **500 ms** (`PULSO_PLC_MS`) |

### 3.1 Entradas digitales (Arduino)

| Pin | Señal | Uso |
|-----|--------|-----|
| 2 | AReady | PLC confirma fin mezcla A → continúa B |
| 3 | BReady | PLC confirma fin mezcla B |
| 4 | CReady | Botón físico verde (junto a Estop); fin de ciclo C en PLC; en mezcla enclava haspas vía cableado directo al PLC |
| 5 | Estop | Paro de emergencia (reset de flags en firmware) |

### 3.2 Salidas digitales hacia PLC (pines 7–20)

| Pin | Función | Activación |
|-----|---------|------------|
| 7 | Válvula Parte A (abrir) | EXE → `4` |
| 8 | Válvula Parte A (cerrar) | EXE → `5` |
| 9 | Válvula Parte B (abrir) | EXE → `6` |
| 10 | Válvula Parte B (cerrar) | EXE → `7` |
| 12 | Válvula Parte C (abrir) | EXE → `9` |
| 13 | Válvula Parte C (cerrar) | EXE → `A` |
| 14 | Selección pintura A/B (`selPint`) | EXE → `a`…`g` |
| 15 | Inicio lote AB OK (`procOK`) | EXE → `s` |
| 16 | Selección ciclo C (`selCyc_C`) | EXE → `x`/`y`/`z`/`j` |
| 17 | Ciclo C OK (`CyC_OK`) | EXE → `w` |
| 18 | Fin / cambio ciclo C (`p`) | EXE → `p` |
| 19 | Cancelar AB | EXE → `k` |
| 20 | Cancelar C | EXE → `h` |

---

## 4. Protocolo EXE ↔ Arduino

### 4.1 Comandos EXE → Arduino (1 carácter)

| Cmd | Acción firmware |
|-----|-----------------|
| `a`–`g` | Pulsos pin 14 (selección producto A/B) |
| `s` | Inicia lote AB + pulso pin 15 |
| `k` | Cancela AB (pin 19) |
| `x` `y` `z` `j` | Selección ciclo C (pulsos pin 16) |
| `w` | `procesoC=true`, pulso pin **17** (`CyC_OK`) |
| `4` `5` `6` `7` | Válvulas A/B |
| `9` `A` | Abrir / cerrar válvula C |
| `h` | Cancela C (pin 20) |
| `p` | Pulso pin 18 (fin ciclo C en PLC) |
| `!` | Emergencia: cierra válvulas 8, 10, 13 y cancela AB/C |

### 4.2 Tokens Arduino → EXE (1 carácter)

| Token | Significado | Respuesta EXE (si aplica) |
|-------|-------------|---------------------------|
| `A` | Peso A bajo objetivo | `4` abrir válvula A |
| `B` | Peso A OK, continúa B | `5` cerrar válvula A |
| `C` | Peso AB parcial | `6` abrir válvula B |
| `D` | Fin A/B por peso | `7` cerrar válvula B |
| `F` | Dispensar C (peso &lt; objetivo) | `9` abrir válvula C |
| `G` | Fin C por peso | `A` cerrar válvula C |

---

## 5. Google Sheets

| Parámetro | Valor |
|-----------|--------|
| **Sheet ID** | `17xxtK6v7DRqqiHZw3WxLAC0W7oMLy0COe7PIGDe4J-0` |
| **GID Hoja1 (datos)** | `791962530` ← **usar este para el EXE** |
| **GID Usuarios (web)** | `2134511318` — no usar para dispensador |
| **Bandera AUTO** | Celda **E3** = `1`, `TRUE` o `1.0` (flanco ascendente) |
| **Producto principal** | Etiqueta o celda **B6** |
| **No. producto C** | Celda **B9** |
| **Masa total** | Celda **B10** |

Scripts web: `Codigo.gs`, `AppPaint.html`, `appsscript.json`.

---

## 6. Flujo AUTO completo (8 pasos)

Disparo: **E3 = 1** en hoja (tras refresh WiFi). Delay entre pasos: **2 s** (`STEP_DELAY`).

| Paso | Acción EXE | Comando / evento |
|------|------------|------------------|
| **1** | Abrir puertos COM6, COM4, COM8 | UI |
| **2** | Cargar datos hoja (`button2`) | — |
| **3** | Seleccionar ciclo A/B por producto principal | `a`…`g` vía botón mapeado |
| **4** | Aceptar A/B (`button17`) → esperar token **D** | `s` + tokens A/B/C/D |
| **4.5** | Confirmar contenedor en báscula C | Ventana **3 h**; al expirar continúa AUTO |
| **5** | Recargar datos + guardar objetivo C (`button22`) | — |
| **6** | Seleccionar ciclo C (MT-571 / MT-170 / MT-580) | `x` / `y` / `z` |
| **7** | Aceptar y comenzar C (`button19`) | Ver sección 7 |
| **8** | Finalizar (`button21`) | `p` |

---

## 7. Parte C — Deber ser (comportamiento de piso)

Alineado con **ReleaseV4** (`Comm_Paint_Arduino_Kiosk 6 ciclos - ReleaseV4`). El timer de **17 minutos es solo visual**; **no bloquea** el proceso ni controla el enclave de haspas.

### Secuencia operativa

```
Paso 6: x/y/z  →  selección ciclo C (pin 16)
       ↓
Paso 7: button19
       ├─ Muestra ventana "Mezcla Parte C" (cuenta 17 min en pantalla)
       ├─ Envía w INMEDIATAMENTE (no espera al 00:00)
       │    └─ Arduino: procesoC=true, pulso pin 17 (CyC_OK)
       └─ Operador pulsa CReady físico (junto al paro)
            └─ PLC enclava haspas; TON del PLC define cuándo paran de girar
       ↓
Arduino envía F  →  EXE: si peso C < objetivoC  →  comando 9  →  abre válvula C (pin 12)
       ↓
Báscula C alcanza objetivo  →  token G  →  EXE: comando A  →  cierra válvula C (pin 13)
       ↓
Arduino: esperandoCReady  →  operador CReady post-dispensado (confirmación PLC)
       ↓
Paso 8: button21  →  p  →  pulso pin 18
```

### Lo que NO debe hacer el EXE en Parte C

- No esperar 17 min para enviar `w` (error de versiones antiguas).
- No enviar `m`, `T` ni lógica de CReady en mezcla por software (CReady es hardware → PLC).
- No quitar enclave de haspas al mostrar el timer.
- No abrir válvula C al iniciar el timer; solo con token **F** y peso bajo objetivo.

### Mapeo producto → botón C

| No. producto (B9) | Comando |
|-------------------|---------|
| MT-571 | `x` (button6) |
| MT-170 | `y` (button8) |
| MT-580 | `z` (button11) |

### Mapeo producto principal → botón A/B

| Producto | Botón |
|----------|-------|
| GALVANOX II + ZINC | Zinc |
| SUBALOX E AP + MACRO | Macro Blanco |
| MUNSELL | Munsell |
| ANSI 70 | ANSI 70 |
| ANSI 61 | ANSI 61 |
| SUBOX ET III / COLTAR | Coltar |
| THERMOX E | Thermax |

---

## 8. Parte A/B — Resumen

1. EXE envía selección de pintura (`a`–`g`) y luego **`s`** (inicio AB).
2. Báscula COM4 guía válvulas con tokens **A→B→C→D**.
3. Al cerrar B con peso OK (**D**), firmware marca lote pendiente de C (`pendientesC++`).
4. EXE muestra confirmación de contenedor para Parte C.

---

## 9. Seguridad y acceso

| Función | Comportamiento actual |
|---------|----------------------|
| Contraseña al entrar | Sí (kiosk) |
| Candado cada 10 min | **Eliminado** |
| Contraseña al cambiar proceso en hoja | Sí |
| Paro COM básculas | `!` → emergencia válvulas |
| Estop físico (pin 5) | Reset flags Arduino (comportamiento original) |

---

## 10. Compilación y despliegue

### EXE (Visual Studio / MSBuild)

```powershell
cd Comm_Paint_Arduino
msbuild Comm_Paint_Arduino.csproj /p:Configuration=Release
```

Salida: `Comm_Paint_Arduino\bin\Release\Comm_Paint_Arduino.exe`

### Arduino

1. Abrir `Ctrl_Paint_Dispenser_CyclesAll-InOne_-_V2.ino` en Arduino IDE.
2. Placa: **Arduino Mega 2560** (o la usada en piso con pines 7–20).
3. Subir por USB (**COM del programador**, no necesariamente COM6 del EXE).

### Despliegue en piso (siempre ambos)

1. Copiar `Comm_Paint_Arduino.exe` Release.
2. Subir firmware `.ino` actualizado al Arduino de la estación.

---

## 11. Estructura del repositorio

```
├── Comm_Paint_Arduino/          # Proyecto C# WinForms (.NET 4.8)
├── Ctrl_Paint_Dispenser_CyclesAll-InOne_-_V2.ino
├── Codigo.gs                    # Google Apps Script
├── AppPaint.html / Index.html   # UI web
├── appsscript.json
├── Comm_Paint_Arduino.sln
└── DIST_EXE/                    # Binarios archivados (referencia)
```

---

## 12. Registro de cambios relevantes (vs. referencias antiguas)

| Tema | Versión correcta (piso) |
|------|-------------------------|
| Timer 17 min | Visual; `w` al abrir ventana |
| CReady en mezcla | Solo PLC (cableado); no token `T` en EXE |
| GID hoja | `791962530` (no pestaña Usuarios) |
| Confirmación C | Ventana 3 h; timeout continúa AUTO |
| E3 AUTO | Flanco ascendente a `1` |
| Firmware | Original `senales 500ms` + comando `!` |

---

## 13. Diagnóstico rápido

| Síntoma | Revisar |
|---------|---------|
| AUTO no arranca | E3 en hoja, WiFi, GID correcto |
| No enclavan haspas | CReady → PLC; no es comando EXE |
| Válvula C no abre | ¿Llegó `w`? ¿Token `F`? ¿Peso &lt; objetivoC? ¿COM8? |
| Cuelga después de C | ¿Token `G` y cierre `A`? ¿`p` en paso 8? |
| Desenclave al timer | Firmware/EXE viejos que mandaban `w` al min 17 |

---

*Documento generado para el estado del código en rama `main`. Actualizar al cambiar lógica de `Form1.cs` o el `.ino`.*
