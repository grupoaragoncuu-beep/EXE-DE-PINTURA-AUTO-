/**
 * =================================================================
 * CONFIGURACIÓN GLOBAL
 * =================================================================
 */
const SPREADSHEET_ID = '17xxtK6v7DRqqiHZw3WxLAC0W7oMLy0COe7PIGDe4J-0';

function doGet() {
  return HtmlService.createTemplateFromFile('Index')
      .evaluate()
      .setTitle('Sistema ARGA - Pro')
      .setXFrameOptionsMode(HtmlService.XFrameOptionsMode.ALLOWALL)
      .setSandboxMode(HtmlService.SandboxMode.IFRAME)
      .addMetaTag('viewport', 'width=device-width, initial-scale=1');
}

function include(filename) {
  return HtmlService.createHtmlOutputFromFile(filename).getContent();
}

function onOpen() {
  SpreadsheetApp.getUi()
      .createMenu('Sistema ARGA')
      .addItem('Abrir Calculadora', 'abrirCalculadora')
      .addToUi();
}

function abrirCalculadora() {
  var html = HtmlService.createTemplateFromFile('Index')
      .evaluate()
      .setWidth(1200)
      .setHeight(800);
  SpreadsheetApp.getUi().showModalDialog(html, 'Sistema Integrado');
}

/**
 * =================================================================
 * SEGURIDAD (CONECTADA A HOJA "Usuarios")
 * =================================================================
 */
function verificarCredenciales(usuario, password) {
  try {
    var ss = SpreadsheetApp.openById(SPREADSHEET_ID);
    
    // IMPORTANTE: Busca la pestaña llamada exactamente "Usuarios"
    var sheet = ss.getSheetByName("Usuarios"); 
    
    if (!sheet) {
      return { exito: false, mensaje: "Error: No encuentro la pestaña 'Usuarios'" };
    }
    
    // Obtiene todos los datos (Asumiendo Fila 1 = Encabezados, datos desde Fila 2)
    var lastRow = sheet.getLastRow();
    if (lastRow < 2) return { exito: false, mensaje: "No hay usuarios registrados en la hoja." };
    
    // Lee Columna A (Usuario) y Columna B (Password)
    var datos = sheet.getRange(2, 1, lastRow - 1, 2).getValues(); 
    
    // Recorre la lista buscando coincidencia
    for (var i = 0; i < datos.length; i++) {
      var uBase = String(datos[i][0]).trim(); 
      var pBase = String(datos[i][1]).trim(); 
      
      // Comparamos: Usuario exacto (ignorando mayúsculas) y Contraseña exacta (sensible a mayúsculas)
      if (uBase.toLowerCase() === String(usuario).trim().toLowerCase() && pBase === String(password).trim()) {
        return { exito: true, mensaje: "Acceso correcto" };
      }
    }
    
    // Si terminó de leer toda la lista y no encontró coincidencia
    return { exito: false, mensaje: "Usuario o contraseña incorrectos" };
    
  } catch (e) {
    return { exito: false, mensaje: "Error de sistema: " + e.toString() };
  }
}

/**
 * =================================================================
 * LÓGICA DE GUARDADO (ACTUALIZADA: SEPARA INTERIOR / EXTERIOR)
 * =================================================================
 */
function actualizarBaseDeDatos(nombreBase, areaExtIn2, areaIntIn2, esMezcla) {
  var ss = SpreadsheetApp.openById(SPREADSHEET_ID);
  var nombreHoja = "Ingreso de Jobs"; 
  var sheet = ss.getSheetByName(nombreHoja);
  
  var fechaActual = new Date();
  var fechaFormateada = Utilities.formatDate(fechaActual, "GMT-6", "dd/MM/yyyy HH:mm:ss");
  
  // --- Configuración de la hoja (Se mantiene igual) ---
  if (!sheet) {
    sheet = ss.insertSheet(nombreHoja);
    sheet.getRange("A3:D3").setValues([["Tank", "Area Total in2", "M2", "Fecha Registro"]]);
    sheet.getRange("E8:H8").setValues([["Componentes Sumados", "Area Total in2", "M2 Total", "Fecha Registro"]]);
    sheet.getRange("A3:H8").setFontWeight("bold");
    sheet.setColumnWidth(5, 30);
  } else {
    var encabezadoE8 = sheet.getRange("E8").getValue();
    if (encabezadoE8 === "" || encabezadoE8 === null) {
       sheet.getRange("E8:H8").setValues([["Componentes Sumados", "Area Total in2", "M2 Total", "Fecha Registro"]]);
       sheet.getRange("E8:H8").setFontWeight("bold");
    }
  }
  
  // Columna A (1) para Normales, Columna E (5) para Mezclas
  var colInicio = esMezcla ? 5 : 1; 
  var filaMinima = esMezcla ? 8 : 3;
  var mensaje = "";

  // === 1. GUARDAR EXTERIOR (Si existe área > 0) ===
  if (areaExtIn2 > 0) {
    var lastRow = getLastRowInColumn(sheet, colInicio);
    var targetRow = lastRow < filaMinima ? (filaMinima + 1) : (lastRow + 1);
    
    // Convertir a M2
    var m2Ext = areaExtIn2 / 1550.0031;
    var nombreExt = nombreBase + " EXTERIOR"; // <--- Agregamos sufijo
    
    sheet.getRange(targetRow, colInicio, 1, 4).setValues([[nombreExt, areaExtIn2, m2Ext, fechaFormateada]]);
    mensaje += "✅ Guardado: " + nombreExt + "\n";
  }

  // === 2. GUARDAR INTERIOR (Si existe área > 0) ===
  if (areaIntIn2 > 0) {
    // Volvemos a calcular la última fila porque acabamos de escribir una arriba
    var lastRow = getLastRowInColumn(sheet, colInicio);
    var targetRow = lastRow < filaMinima ? (filaMinima + 1) : (lastRow + 1);
    
    // Convertir a M2
    var m2Int = areaIntIn2 / 1550.0031;
    var nombreInt = nombreBase + " INTERIOR"; // <--- Agregamos sufijo
    
    sheet.getRange(targetRow, colInicio, 1, 4).setValues([[nombreInt, areaIntIn2, m2Int, fechaFormateada]]);
    mensaje += "✅ Guardado: " + nombreInt + "\n";
  }
  
  var tipo = esMezcla ? "SECCIÓN MEZCLAS" : "SECCIÓN NORMAL";
  
  if (mensaje === "") return "⚠️ No se registró nada (Áreas en 0)";
  return "Registro en '" + nombreHoja + "' (" + tipo + "):\n" + mensaje;
}

function getLastRowInColumn(sheet, column) {
  var maxRows = sheet.getMaxRows();
  var values = sheet.getRange(1, column, maxRows, 1).getValues();
  for (var i = values.length - 1; i >= 0; i--) {
    if (values[i][0] !== "" && values[i][0] != null) {
      return i + 1;
    }
  }
  return 0;
}

function obtenerDatosCSV(esMezcla) {
  var ss = SpreadsheetApp.openById(SPREADSHEET_ID);
  var sheet = ss.getSheetByName("Ingreso de Jobs");
  if (!sheet) return "Error: No existe la hoja Ingreso de Jobs";

  var colInicio = esMezcla ? 5 : 1;
  var filaInicio = esMezcla ? 8 : 3;

  var lastRow = getLastRowInColumn(sheet, colInicio);
  if (lastRow < filaInicio) return "";

  var data = sheet.getRange(filaInicio, colInicio, lastRow - (filaInicio - 1), 4).getValues();
  var csvString = "";
  for (var i = 0; i < data.length; i++) {
    var row = data[i].map(function(field){
      return '"' + String(field).replace(/"/g, '""') + '"';
    });
    csvString += row.join(",") + "\n";
  }
  return csvString;
}


/**
 * =================================================================
 * LÓGICA APP PINTURA (Listas Unificadas y Filtradas)
 * =================================================================
 */
function cargarListas() {
  try {
    const ss = SpreadsheetApp.openById(SPREADSHEET_ID);
    
    const leerSimple = (hoja, col, fila) => {
      const sh = ss.getSheetByName(hoja);
      if(!sh) return [];
      const last = sh.getLastRow();
      if(last < fila) return [];
      const idx = col.toUpperCase().charCodeAt(0) - 64;
      return sh.getRange(fila, idx, last-fila+1, 1).getValues().flat().filter(String);
    };

    // --- AGREGADO: Función para leer Thinner (MODIFICADO PARA LEER 3 COLUMNAS Y OBTENER KG) ---
    const leerThinner = () => {
      const sh = ss.getSheetByName('Alimentadores Thinner');
      if (!sh) return [];
      const last = sh.getLastRow();
      // Asume encabezados en fila 2 y datos desde fila 3
      if (last < 3) return [];
      
      // CAMBIO: Leemos 3 columnas (A, B y C)
      // A=Nombre, B=Litros, C=Masa(Kg)
      const raw = sh.getRange(3, 1, last - 2, 3).getValues(); 
      
      // Mapea Columna A (Nombre, índice 0) y Columna C (KG, índice 2)
      return raw.filter(r => r[0] !== "").map(r => ({ nombre: r[0], kg: r[2] }));
    };
    // ------------------------------------------

    const leerJobsConArea = () => {
      const sh = ss.getSheetByName('Ingreso de Jobs');
      if(!sh) return [];
      
      // 1. LEER JOBS NORMALES (Col A, desde Fila 4)
      let jobsNormales = [];
      const lastA = getLastRowInColumn(sh, 1);
      if (lastA >= 4) {
        jobsNormales = sh.getRange(4, 1, lastA - 3, 2).getValues();
      }

      // 2. LEER JOBS MEZCLADOS (Col E, desde Fila 9)
      // CORRECCIÓN: Empezamos en fila 9 para saltar el encabezado de fila 8
      let jobsMezclados = [];
      const lastE = getLastRowInColumn(sh, 5);
      if (lastE >= 9) {
        jobsMezclados = sh.getRange(9, 5, lastE - 8, 2).getValues();
      }

      // 3. JUNTAR Y FILTRAR
      // El filter elimina filas vacías o que accidentalmente leyeron un título
      const todosLosJobs = [...jobsNormales, ...jobsMezclados];

      return todosLosJobs
        .filter(r => r[0] !== "" && r[0] != null && r[0] !== "Componentes Sumados" && r[0] !== "Tank") // Filtro extra de seguridad
        .map(r => ({ nombre: r[0], area: r[1] }));
    };

    const rawPinturas = leerSimple('FORMULAS', 'A', 2);
    const PERMITIDOS = ["GALVANOX II (ZINC)", "SUBALOX E AP (MACRO)", "SUBALOX UAS (", "SUBOX ET III (COLTAR)", "THERMOX E"];
    const pinturasFiltradas = rawPinturas.filter(p => {
      const t = p.toString().trim().toUpperCase();
      return PERMITIDOS.some(perm => t.startsWith(perm));
    });

    return {
      exito: true,
      jobsData: leerJobsConArea(),
      pintores: leerSimple('Sheet2', 'C', 4),
      asistentes: leerSimple('Sheet2', 'B', 4),
      supervisores: leerSimple('Sheet2', 'D', 4),
      cabinas: leerSimple('Sheet2', 'E', 4),
      pinturas: [...new Set(pinturasFiltradas)],
      thinnerList: leerThinner(),
      catalogoC: CATALIZADORES_C
    };
  } catch (e) { return { exito: false, error: e.toString() }; }
}

function obtenerCalculos(nombrePintura, areaJob) {
  const lock = LockService.getScriptLock();
  try {
    lock.waitLock(10000);
    const ss = SpreadsheetApp.openById(SPREADSHEET_ID);
    const sheet = ss.getSheetByName('FORMULAS');

    if (areaJob && areaJob > 0) {
      sheet.getRange("M3").setValue(areaJob);
      SpreadsheetApp.flush();
    }

    // =================================================================
    // === NUEVO: RESETEAR THINNER A 0 EN HOJA1 AL CARGAR NUEVOS DATOS ===
    // =================================================================
    const sheetHoja1 = ss.getSheetByName("Hoja1");
    if (sheetHoja1) {
      // Buscamos "THINNER" en el rango probable (primeras 20 filas)
      const dataH1 = sheetHoja1.getRange(1, 1, 20, 10).getValues();
      let reseteado = false;

      for (let r = 0; r < dataH1.length; r++) {
        for (let c = 0; c < dataH1[r].length; c++) {
          if (String(dataH1[r][c]).toUpperCase() === "THINNER") {
            sheetHoja1.getRange(r + 1, c + 2).setValue(0); // <-- RESET REAL
            reseteado = true;
            break;
          }
        }
        if (reseteado) break;
      }
    }
    // =================================================================

    const data = sheet.getRange("A1:N100").getValues();
    let info = { txt2:'', txt6:'', txt3:'', txt5:'', txt10:'', txt11:'', txt17:'', txt16:'', txt4:'', txt18:'' };

    for (let i = 1; i < data.length; i++) {
      if (data[i][0] === nombrePintura) {
        info.txt2 = data[i][1]; info.txt3 = data[i][7]; info.txt5 = data[i][9];
        info.txt10 = fmt(data[i][5]); info.txt11 = fmt(data[i][6]);
        info.txt17 = fmt(data[i][10]); info.txt16 = fmt(data[i][11]);
        break;
      }
    }
    for (let i = 13; i < data.length; i++) {
      if (data[i][12] === nombrePintura) { info.txt6 = data[i][13]; break; }
    }
    for (let i = 13; i < data.length; i++) {
      if (data[i][7] === nombrePintura) { info.txt4 = fmt(data[i][8]); info.txt18 = fmt(data[i][9]); break; }
    }
    return { exito: true, data: info };
  } catch (e) { return { exito: false, error: e.toString() }; }
  finally { lock.releaseLock(); }
}

function fmt(n) { return (typeof n === 'number') ? n.toFixed(3) : n; }

/** Lee fila completa de FORMULAS para una pintura (A, B, C, litros, etc.) */
function leerInfoPinturaDesdeData_(data, nombrePintura) {
  var info = { txt2:'', txt6:'', txt3:'', txt5:'', txt10:'', txt11:'', txt17:'', txt16:'', txt4:'', txt18:'' };
  for (var i = 1; i < data.length; i++) {
    if (data[i][0] === nombrePintura) {
      info.txt2 = data[i][1];
      info.txt3 = data[i][7];
      info.txt5 = data[i][9];
      info.txt10 = fmt(data[i][5]);
      info.txt11 = fmt(data[i][6]);
      info.txt17 = fmt(data[i][10]);
      info.txt16 = fmt(data[i][11]);
      break;
    }
  }
  for (var j = 13; j < data.length; j++) {
    if (data[j][12] === nombrePintura) { info.txt6 = data[j][13]; break; }
  }
  for (var k = 13; k < data.length; k++) {
    if (data[k][7] === nombrePintura) {
      info.txt4 = fmt(data[k][8]);
      info.txt18 = fmt(data[k][9]);
      break;
    }
  }
  return info;
}

/** Normaliza MT-571 / MT571 para comparar (sin regex \\s: evita roturas al pegar en Apps Script) */
function normalizarCodigoC_(codigo) {
  var t = String(codigo || '').toUpperCase().split(' ').join('');
  var m = t.match(/MT-?(\d+)/);
  return m ? 'MT-' + m[1] : t;
}

/** Catálogo fijo (mismo que botones del exe) */
var CATALIZADORES_C = [
  { codigo: 'MT-571', etiqueta: 'MT-571' },
  { codigo: 'MT-170', etiqueta: 'MT-170' },
  { codigo: 'MT-580', etiqueta: 'MT-580' }
];

/**
 * Calcula solo Parte C por código de catalizador (no por nombre de pintura).
 * Busca en FORMULAS una fila cuya columna H (índice 7) coincida con el MT elegido.
 */
function obtenerCalculosParteC(codigoC, areaJob) {
  var lock = LockService.getScriptLock();
  try {
    lock.waitLock(10000);
    var ss = SpreadsheetApp.openById(SPREADSHEET_ID);
    var sheet = ss.getSheetByName('FORMULAS');
    if (!sheet) return { exito: false, error: 'No existe hoja FORMULAS' };

    var target = normalizarCodigoC_(codigoC);
    if (!target || target.indexOf('MT') < 0) {
      return { exito: false, error: 'Código de Parte C inválido: ' + codigoC };
    }

    if (areaJob && areaJob > 0) {
      sheet.getRange('M3').setValue(areaJob);
      SpreadsheetApp.flush();
    }

    var data = sheet.getRange('A1:N100').getValues();
    var pinturaRef = '';

    for (var i = 1; i < data.length; i++) {
      var codEnFila = normalizarCodigoC_(data[i][7]);
      if (codEnFila && codEnFila === target) {
        pinturaRef = data[i][0];
        break;
      }
    }

    if (!pinturaRef) {
      return { exito: false, error: 'No encontré ' + codigoC + ' en FORMULAS (col. H). Revisa la hoja.' };
    }

    // Hoja1 y exe esperan fila completa (proceso COMPLETO A+B+C)
    var info = leerInfoPinturaDesdeData_(data, pinturaRef);
    info.txt3 = target;

    if (!info.txt4 || !info.txt17 || !info.txt16) {
      return { exito: false, error: 'Fórmula incompleta para ' + codigoC + ' (ref: ' + pinturaRef + ')' };
    }

    return { exito: true, data: info, pinturaRef: pinturaRef, codigoC: target };
  } catch (e) {
    return { exito: false, error: e.toString() };
  } finally {
    lock.releaseLock();
  }
}

/**
 * Arma B3:B10 para proceso completo (A+B+C).
 */
function buildHoja1Resumen_(datos) {
  return [
    [datos.txt17], [datos.txt16], [datos.txt4],
    [datos.pintura], [datos.txt2], [datos.txt6], [datos.txt3], [datos.txt18]
  ];
}

// =========================================================================
// FUNCIÓN REGISTRAR MODIFICADA: ACTIVA EL TRIGGER (E3 = 1)
// =========================================================================
function registrarTrabajo(datos) {
  const lock = LockService.getScriptLock();
  try {
    lock.waitLock(45000);
    const ss = SpreadsheetApp.openById(SPREADSHEET_ID);
    const fecha = Utilities.formatDate(new Date(), "GMT-6", "dd/MM/yyyy HH:mm:ss");
    const modo = 'COMPLETO';
    const etiquetaPintura = datos.pintura;

    const cadena = `${fecha} - ${datos.job} - ${datos.pintor} - ${datos.asistente} - ${etiquetaPintura} - ${datos.supervisor} - ${datos.cabina} - ${modo} - N/A - ${datos.txt10} - ${datos.txt11} - ${datos.txt17} - ${datos.txt16} - ${datos.txt18}`;

    // 1. Sheet2
    const sh2 = ss.getSheetByName('Sheet2');
    let f2 = sh2.getLastRow() + 1; if(f2 < 4) f2 = 4;
    sh2.getRange(f2, 9).setValue(fecha);
    sh2.getRange(f2, 11).setValue(cadena);

    // 2. Registro de Jobs
    const shReg = ss.getSheetByName('Registro de jobs');
    let fReg = shReg.getLastRow() + 1; if(fReg < 3) fReg = 3;
    const partes = cadena.split(" - ");
    shReg.getRange(fReg, 1, 1, partes.length).setValues([partes]);

    // 3. Hoja1 (Base)
    const shRes = ss.getSheetByName('Hoja1');
    const resumen = buildHoja1Resumen_(datos);
    shRes.getRange("B3:B10").setValues(resumen);
    
    // --- AGREGADO: Registrar Thinner en B11 (CAMBIADO A KG) ---
    if (datos.thinnerKg) {
        shRes.getRange("B11").setValue(datos.thinnerKg);
    }
    // ------------------------------------------

    shRes.getRange('E7').setValue(modo);

    // 1) Disparar bandera auto
    shRes.getRange("E3").setValue(1);
    SpreadsheetApp.flush();

    // 2) Programar auto-reset en 30s (sin sleep)
    _scheduleAutoReset_(PROP_AUTO_EXPIRES, FLAG_TTL_MS);

    return {
      exito: true,
      tipo: 'mensaje',
      contenido: '✅ Registro guardado. La estación puede dispensar.'
    };
  } catch (e) { return { exito: false, error: e.toString() }; }
  finally { lock.releaseLock(); }
}

// Estas funciones auxiliares se mantienen en el código pero ya no se usan activamente
function getOrCreatePinturaNew_() {
  const props = PropertiesService.getScriptProperties();
  let id = props.getProperty('PINTURA_NEW_ID');
  if (id) {
    try {
      const f = DriveApp.getFileById(id);
      if (f && !f.isTrashed()) {
        if (f.getName() !== "PinturaNew") f.setName("PinturaNew");
        return SpreadsheetApp.openById(id);
      }
    } catch (e) {}
  }
  const tempSS = SpreadsheetApp.create("PinturaNew");
  id = tempSS.getId();
  const s0 = tempSS.getSheets()[0];
  s0.setName("Hoja1");
  props.setProperty('PINTURA_NEW_ID', id);
  return tempSS;
}

function getOrCreateHoja1_(exportSS) {
  let sh = exportSS.getSheetByName("Hoja1");
  if (sh) return sh;
  sh = exportSS.insertSheet("Hoja1");
  return sh;
}

function copiarContenidoHoja_(srcSheet, dstSheet) {
  const lastRow = Math.max(srcSheet.getLastRow(), 1);
  const lastCol = Math.max(srcSheet.getLastColumn(), 1);
  const values = srcSheet.getRange(1, 1, lastRow, lastCol).getValues();
  dstSheet.clearContents();
  dstSheet.getRange(1, 1, lastRow, lastCol).setValues(values);
}

/**
 * =================================================================
 * NUEVA FUNCIONALIDAD: DISPENSADOR DE THINNER (SOLO HOY)
 * =================================================================
 */
function dispensarThinner(jobInput, pintorInput) {
  const lock = LockService.getScriptLock();
  try {
    lock.waitLock(10000);
    const ss = SpreadsheetApp.openById(SPREADSHEET_ID);
    
    // 1. BUSCAR EN "Registro de jobs"
    const sheetReg = ss.getSheetByName("Registro de jobs");
    if (!sheetReg) return { exito: false, error: "No se encuentra la hoja 'Registro de jobs'" };
    
    const lastRow = sheetReg.getLastRow();
    if (lastRow < 3) return { exito: false, error: "No hay registros suficientes para buscar." };
    
    // Fecha de HOY en el servidor (GMT-6)
    const fechaHoy = Utilities.formatDate(new Date(), "GMT-6", "yyyy-MM-dd");

    // Obtenemos datos: Columna A (Fecha), B (Tanque/Job), C (Pintor)
    const datos = sheetReg.getRange(3, 1, lastRow - 2, 3).getValues();
    
    let encontrado = false;
    
    for (let i = 0; i < datos.length; i++) {
      let fechaFila = datos[i][0];
      let jobFila = String(datos[i][1]).trim();
      let pintorFila = String(datos[i][2]).trim();
      
      let fechaFilaStr = "";
      if (fechaFila instanceof Date) {
        fechaFilaStr = Utilities.formatDate(fechaFila, "GMT-6", "yyyy-MM-dd");
      } else {
        try { fechaFilaStr = Utilities.formatDate(new Date(fechaFila), "GMT-6", "yyyy-MM-dd"); } catch(e){}
      }
      
      // COMPARACIÓN: Job exacto, Pintor exacto Y fecha HOY
      if (jobFila === jobInput && pintorFila === pintorInput && fechaFilaStr === fechaHoy) {
        encontrado = true;
        break;
      }
    }
    
    if (!encontrado) {
      return { exito: false, error: "No se encontró un registro de HOY (" + fechaHoy + ") para ese Job y Pintor." };
    }
    
    // 2. ACTUALIZAR "Hoja1"
    const sheetHoja1 = ss.getSheetByName("Hoja1");
    if (!sheetHoja1) return { exito: false, error: "No se encuentra la 'Hoja1'" };
    
    // Buscar la palabra THINNER y poner un 1 a la derecha
    const dataH1 = sheetHoja1.getRange(1, 1, 20, 10).getValues();
    let celdaActualizada = false;
    
    for (let r = 0; r < dataH1.length; r++) {
      for (let c = 0; c < dataH1[r].length; c++) {
        if (String(dataH1[r][c]).toUpperCase() === "THINNER") {
          sheetHoja1.getRange(r + 1, c + 2).setValue(1);
          // Programar auto-reset de THINNER en 30s
          _scheduleAutoReset_(PROP_THINNER_EXPIRES, FLAG_TTL_MS);

          celdaActualizada = true;
          break;
        }
      }
      if (celdaActualizada) break;
    }
    
    if (!celdaActualizada) {
      return { exito: true, mensaje: "Coincidencia encontrada hoy, pero no hallé la celda 'THINNER' para marcar." };
    }
    
    SpreadsheetApp.flush();
    return { exito: true, mensaje: "✅ AUTORIZADO: Thinner dispensado para el trabajo de hoy." };
    
  } catch (e) {
    return { exito: false, error: e.toString() };
  } finally {
    lock.releaseLock();
  }
}
// ============================================================
// ✅ THINNER ACK ENDPOINT (EXE -> WebApp)
// - Valida token
// - Pone THINNER=0 en Hoja1
// - (opcional) Limpia B11
// ============================================================
const THINNER_ACK_TOKEN = "ARGA_THINNER_ACK_2026_!9xQ#k2pV7mZ";
const AUTO_ACK_TOKEN    = "ARGA_AUTO_ACK_2026_!x9Q#k2pV7mZ"; // crea uno nuevo

function doPost(e) {
  try {
    const body = (e && e.postData && e.postData.contents)
      ? JSON.parse(e.postData.contents)
      : {};

    const action = String(body.action || "").trim();
    const token  = String(body.token  || "").trim();

    if (action === "thinner_ack") {
      if (token !== THINNER_ACK_TOKEN) return _json({ ok:false, error:"bad_token" });

      const updated = _setFlagRightOfLabel_("Hoja1", "THINNER", 0);
      SpreadsheetApp.flush();

      _clearSchedule_(PROP_THINNER_EXPIRES); // ✅

      return _json({ ok:true, updated });
    }


    if (action === "auto_start_ack") {
      if (token !== AUTO_ACK_TOKEN) return _json({ ok:false, error:"bad_token" });

      const ss = SpreadsheetApp.openById(SPREADSHEET_ID);
      const sh = ss.getSheetByName("Hoja1");
      if (!sh) return _json({ ok:false, error:"Hoja1_not_found" });

      sh.getRange("E3").setValue(0);
      SpreadsheetApp.flush();

      _clearSchedule_(PROP_AUTO_EXPIRES); // ✅

      return _json({ ok:true, updated:true });
    }


    return _json({ ok:false, error:"unknown_action" });

  } catch (err) {
    return _json({ ok:false, error:String(err) });
  }
}

function _setFlagRightOfLabel_(sheetName, label, value) {
  const ss = SpreadsheetApp.openById(SPREADSHEET_ID);
  const sh = ss.getSheetByName(sheetName);
  if (!sh) return false;

  const data = sh.getRange(1, 1, 30, 12).getValues();
  const target = String(label).toUpperCase().trim();

  for (let r = 0; r < data.length; r++) {
    for (let c = 0; c < data[r].length; c++) {
      if (String(data[r][c]).toUpperCase().trim() === target) {
        sh.getRange(r + 1, c + 2).setValue(value);
        return true;
      }
    }
  }
  return false;
}

function _json(obj) {
  return ContentService
    .createTextOutput(JSON.stringify(obj))
    .setMimeType(ContentService.MimeType.JSON);
}

function TEST_pulsoE3() {
  const ss = SpreadsheetApp.openById(SPREADSHEET_ID);
  const sh = ss.getSheetByName("Hoja1");
  if (!sh) throw new Error("No existe Hoja1 (revisa el nombre exacto).");

  // marca ejecución visible
  sh.getRange("H1").setValue("TEST_pulsoE3 " + new Date());
  SpreadsheetApp.flush();

  // leer estado inicial
  const before = sh.getRange("E3").getValue();

  // intentar escribir
  sh.getRange("E3").setValue(0);
  SpreadsheetApp.flush();
  Utilities.sleep(300);

  sh.getRange("E3").setValue(1);
  SpreadsheetApp.flush();

  const after1 = sh.getRange("E3").getValue();
  Utilities.sleep(2000);

  sh.getRange("E3").setValue(0);
  SpreadsheetApp.flush();

  const after0 = sh.getRange("E3").getValue();

  // deja todo registrado en la hoja
  sh.getRange("H2").setValue("E3 before=" + before);
  sh.getRange("H3").setValue("E3 after set 1=" + after1);
  sh.getRange("H4").setValue("E3 after back 0=" + after0);

  return { before, after1, after0 };
}

// ===============================
// PULSOS 30s (AUTO-RESET)
// ===============================
const FLAG_TTL_MS = 120 * 1000; // 2 minutos (ventana para que el exe detecte E3=1)

// Keys en PropertiesService
const PROP_AUTO_EXPIRES    = "AUTO_EXPIRES_AT_MS";
const PROP_THINNER_EXPIRES = "THINNER_EXPIRES_AT_MS";

// Si tu Thinner es por etiqueta "THINNER" (a la derecha), mantenlo así:
const THINNER_LABEL = "THINNER";
const THINNER_SHEET = "Hoja1";
const AUTO_CELL_A1  = "E3";    // auto normal

function _nowMs_() { return Date.now(); }

function _ensureFlagResetTrigger_() {
  // Trigger creado manualmente por SETUP_installFlagResetTrigger()
  return;
}


function _scheduleAutoReset_(propKey, ttlMs) {
  const props = PropertiesService.getScriptProperties();
  props.setProperty(propKey, String(Date.now() + ttlMs));
}


function _clearSchedule_(propKey) {
  PropertiesService.getScriptProperties().deleteProperty(propKey);
}

// Baja E3 a 0 si está vencido
function _resetAutoIfExpired_() {
  const props = PropertiesService.getScriptProperties();
  const expStr = props.getProperty(PROP_AUTO_EXPIRES);
  if (!expStr) return false;

  const exp = Number(expStr);
  if (!exp || _nowMs_() < exp) return false;

  const ss = SpreadsheetApp.openById(SPREADSHEET_ID);
  const sh = ss.getSheetByName(THINNER_SHEET);
  if (!sh) { _clearSchedule_(PROP_AUTO_EXPIRES); return false; }

  sh.getRange(AUTO_CELL_A1).setValue(0);
  SpreadsheetApp.flush();

  _clearSchedule_(PROP_AUTO_EXPIRES);
  return true;
}

// Baja THINNER a 0 (a la derecha de la etiqueta) si está vencido
function _resetThinnerIfExpired_() {
  const props = PropertiesService.getScriptProperties();
  const expStr = props.getProperty(PROP_THINNER_EXPIRES);
  if (!expStr) return false;

  const exp = Number(expStr);
  if (!exp || _nowMs_() < exp) return false;

  const ok = _setFlagRightOfLabel_(THINNER_SHEET, THINNER_LABEL, 0);
  SpreadsheetApp.flush();

  _clearSchedule_(PROP_THINNER_EXPIRES);
  return ok;
}

// Trigger (cada minuto): revisa y baja banderas vencidas
function FLAG_resetCron() {
  const lock = LockService.getScriptLock();
  try {
    lock.tryLock(20000);

    // corre resets
    _resetAutoIfExpired_();
    _resetThinnerIfExpired_();

  } catch (e) {
    // nada: si falla el lock, en el siguiente minuto se intenta de nuevo
  } finally {
    try { lock.releaseLock(); } catch(e) {}
  }
}
function SETUP_installFlagResetTrigger() {
  const handler = "FLAG_resetCron";

  // borrar duplicados si existen
  ScriptApp.getProjectTriggers()
    .filter(t => t.getHandlerFunction && t.getHandlerFunction() === handler)
    .forEach(t => ScriptApp.deleteTrigger(t));

  // crear trigger cada minuto
  ScriptApp.newTrigger(handler)
    .timeBased()
    .everyMinutes(1)
    .create();
}
