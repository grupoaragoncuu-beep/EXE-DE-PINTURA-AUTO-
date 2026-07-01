using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO.Ports;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using WinTimer = System.Windows.Forms.Timer;

namespace Comm_Paint_Arduino
{
    public partial class Form1 : Form
    {
        // =========================
        // GOOGLE SHEETS (CSV)
        // =========================
        // Link base:
        // https://docs.google.com/spreadsheets/d/17xxtK6v7DRqqiHZw3WxLAC0W7oMLy0COe7PIGDe4J-0/edit?gid=2134511318
        private const string SHEET_ID = "17xxtK6v7DRqqiHZw3WxLAC0W7oMLy0COe7PIGDe4J-0";

        // Hoja1 (datos dispensador): gid=791962530
        // gid=2134511318 es la pestaña USUARIOS (login web) — NO usar para el exe
        private const string SHEET_GID_PRIMARY = "791962530";
        private const string SHEET_GID_FALLBACK = "2134511318";

        private static readonly HttpClient _http = new HttpClient();

        private readonly object _sheetLock = new object();
        private List<List<string>> _sheet = null;
        private DateTime _sheetLastOk = DateTime.MinValue;

        private bool _debugShown = false; // debug sheet preview (solo 1 vez)
        private System.Windows.Forms.Timer timer1;

        private System.Windows.Forms.Timer timerResetCheckboxes;
        private System.Windows.Forms.Timer timerResetBtnproC;

        private SerialPort puertoArduino;
        private SerialPort puertoBascula;
        private SerialPort puertoBascula2;

        // ✅ para evitar perder el primer comando si el Arduino se resetea al abrir COM
        private DateTime _arduinoOpenedAt = DateTime.MinValue;
        private const int ARDUINO_READY_MS = 1500;

        float pC_ajust;
        float peso_A;
        float peso_B;
        float peso_C;
        float peso_AB;
        float pTotal;
        float pt_calc;
        float pTotal_temp;

        // ✅ NUEVO: objetivo para Parte C (para F/G)
        private float objetivoC = 0f;

        bool ventana_copaFord = false;

        float peso_recibido;
        float peso_recibidoDos;
        bool dosificador = false;

        // ============================================================
        // ✅ NUEVO: A/B solo termina si ambas básculas coinciden
        // ============================================================
        private const float WEIGHT_MATCH_TOL = 0.02f; // AJUSTA (kg/lb según tu báscula)

        // ============================================================
        // ✅ NUEVO: Gating de máquina de estados (evita “A/B terminado” al arrancar)
        // ============================================================
        private bool _dataLoaded = false;   // TRUE al presionar “Cargar datos”
        private bool _abArmed = false;      // TRUE al presionar “Aceptar” (START A/B)
        private bool _cArmed = false;       // TRUE cuando se envía “w” (START C)

        // ✅ opcional: ignora tokens al abrir COM (Arduino resetea y puede mandar basura)
        private bool IsArduinoWarm()
        {
            try
            {
                if (puertoArduino == null || !puertoArduino.IsOpen) return false;
                if (_arduinoOpenedAt == DateTime.MinValue) return true;
                return (DateTime.Now - _arduinoOpenedAt).TotalMilliseconds >= ARDUINO_READY_MS;
            }
            catch { return true; }
        }


        // ============================================================
        // ✅ FIX: evitar que se solapen diálogos de contraseña
        // ============================================================
        private bool _passwordDialogOpen = false;

        // ============================================================
        // ✅ Ventana conteo Mezcla C (17 min)
        // ============================================================
        private FormMixC _mixCForm = null;
        private static readonly TimeSpan MixCLimit = TimeSpan.FromMinutes(17);

        // ============================================================
        // ✅ NUEVO: Confirmación para iniciar AUTO Parte C (después de A/B)
        // ============================================================
        private FormConfirmC _confirmCForm = null;
        private TaskCompletionSource<bool> _tcsConfirmC = null;
        private static readonly TimeSpan ConfirmCLimit = TimeSpan.FromHours(3);

        // ✅ control para esperar mezcla antes de dispensar Parte C
        private CancellationTokenSource _mixDelayCts = null;
        private bool _mixDelayRunning = false;

        // ============================================================
        // ✅ AUTO WORKFLOW + DETECCIÓN DE "PROCESO NUEVO"
        // ============================================================
        private string _lastProcessSignature = "";
        private bool _lastE3Flag = false;
        private bool _autoRunning = false;
        private CancellationTokenSource _autoCts = null;

        private TaskCompletionSource<bool> _tcsCycleABDone = null; // cuando termina A/B
        private TaskCompletionSource<bool> _tcsCycleCDone = null;  // cuando termina C (F/G)

        // Diagnóstico serial Arduino (@mensaje)
        private bool _arduinoDiagCollect = false;
        private readonly StringBuilder _arduinoDiagBuf = new StringBuilder();

        // ============================================================
        // ✅ Monitor de estado AUTO
        // ============================================================
        private TextBox _autoStatusBox = null;

        // LEDs WiFi/COM + parada emergencia básculas
        private bool _sheetCommOk = false;
        private DateTime _bascula1LastRx = DateTime.MinValue;
        private DateTime _bascula2LastRx = DateTime.MinValue;
        private static readonly TimeSpan SheetCommStaleTimeout = TimeSpan.FromSeconds(6);
        private static readonly TimeSpan ScaleRxStaleTimeout = TimeSpan.FromSeconds(5);
        private bool _scaleFaultLatched = false;
        private DateTime _scaleWatchGraceUntil = DateTime.MinValue;
        private static readonly TimeSpan ScaleWatchGraceAfterPorts = TimeSpan.FromSeconds(15);

        public Form1()
        {
            InitializeComponent();
            this.TopMost = true;

            this.Shown += (s, e) =>
            {
                CreateAutoStatusBoxIfNeeded();
                LayoutAutoStatusBox();
            };
            this.Resize += (s, e) => LayoutAutoStatusBox();

            timerResetCheckboxes = new System.Windows.Forms.Timer();
            timerResetCheckboxes.Interval = 500;
            timerResetCheckboxes.Tick += TimerResetCheckboxes_Tick;

            timerResetBtnproC = new System.Windows.Forms.Timer();
            timerResetBtnproC.Interval = 500;
            timerResetBtnproC.Tick += TimerResetBtnproC_Tick;

            // Estados iniciales
            button2.Enabled = false;
            button4.Enabled = false;
            button6.Enabled = false;
            button7.Enabled = false;
            button8.Enabled = false;
            button10.Enabled = false;
            button11.Enabled = false;
            button12.Enabled = false;
            button13.Enabled = false;
            button14.Enabled = false;
            button15.Enabled = false;
            button16.Enabled = false;
            button17.Enabled = false;
            button19.Enabled = false;
            button20.Enabled = false;
            button21.Enabled = false;
            button22.Enabled = false;
            button23.Enabled = false;

            SetAutoStatus("App cargada.", append: false);
            UpdateStatusLeds();
        }

        // =========================
        // LEDs Status + parada COM
        // =========================
        private void SetStatusLed(Panel led, bool ok)
        {
            if (led == null || led.IsDisposed) return;
            led.BackColor = ok ? Color.LimeGreen : Color.Red;
        }

        private bool IsScaleCommHealthy()
        {
            bool b1Open = puertoBascula != null && puertoBascula.IsOpen;
            bool b2Open = puertoBascula2 != null && puertoBascula2.IsOpen;
            if (!b1Open || !b2Open) return false;
            bool b1Rx = _bascula1LastRx != DateTime.MinValue && (DateTime.Now - _bascula1LastRx) < ScaleRxStaleTimeout;
            bool b2Rx = _bascula2LastRx != DateTime.MinValue && (DateTime.Now - _bascula2LastRx) < ScaleRxStaleTimeout;
            return b1Rx && b2Rx;
        }

        private bool AreCommPortsOpen()
        {
            return puertoArduino != null && puertoArduino.IsOpen
                && puertoBascula != null && puertoBascula.IsOpen
                && puertoBascula2 != null && puertoBascula2.IsOpen;
        }

        private bool IsDispenseActive()
        {
            return _mixDelayRunning || _abArmed || _cArmed
                || textBox12.BackColor == Color.Green
                || textBox13.BackColor == Color.Green
                || textBox14.BackColor == Color.Green;
        }

        private void UpdateWifiLed()
        {
            bool ok = _sheetCommOk && _sheetLastOk != DateTime.MinValue
                && (DateTime.Now - _sheetLastOk) < SheetCommStaleTimeout;
            SetStatusLed(panelLedWifi, ok);
        }

        private void UpdateComLed()
        {
            SetStatusLed(panelLedCom, IsScaleCommHealthy());
        }

        private void UpdateStatusLeds()
        {
            if (IsDisposed) return;
            if (InvokeRequired) { try { BeginInvoke(new Action(UpdateStatusLeds)); } catch { } return; }
            UpdateWifiLed();
            UpdateComLed();
        }

        private void CheckScaleCommSafety()
        {
            if (DateTime.Now < _scaleWatchGraceUntil) return;

            if (!AreCommPortsOpen())
            {
                if ((_autoRunning || IsDispenseActive()) && !_scaleFaultLatched)
                {
                    EmergencyStopDispense(
                        "No hay comunicación con los puertos seriales (COM6 / COM4 / COM8).\n" +
                        "El proceso se detuvo.");
                }
                return;
            }

            if (IsScaleCommHealthy()) { _scaleFaultLatched = false; return; }
            if (!IsDispenseActive() && !_autoRunning) return;
            if (_scaleFaultLatched) return;

            // Durante AUTO antes de dispensar: solo exigir puertos abiertos (arriba).
            // Con dispensado activo o AUTO en fase A/B/C: exigir datos de básculas.
            if (IsDispenseActive() || (_autoRunning && (_abArmed || _cArmed)))
            {
                EmergencyStopDispense(
                    "Se perdió la comunicación con las básculas (COM4 / COM8).\n" +
                    "El dispensado se detuvo y se envió cierre de válvulas al PLC.");
            }
        }

        private void SendArduinoEmergencyStop()
        {
            try { if (puertoArduino != null && puertoArduino.IsOpen) puertoArduino.Write("!"); } catch { }
        }

        private void ResetValveUiState()
        {
            textBox12.BackColor = Color.White;
            textBox13.BackColor = Color.White;
            textBox14.BackColor = Color.White;
            timerResetCheckboxes.Stop();
            timerResetBtnproC.Stop();
        }

        private void EmergencyStopDispense(string reason)
        {
            _scaleFaultLatched = true;
            StopAutoWorkflow();
            _mixDelayRunning = false;
            try { _mixDelayCts?.Cancel(); } catch { }
            CloseMixCWindow();
            CloseConfirmCWindow();
            SendArduinoEmergencyStop();
            ResetValveUiState();
            _abArmed = false;
            _cArmed = false;
            _dataLoaded = false;
            try { _tcsCycleABDone?.TrySetCanceled(); } catch { }
            try { _tcsCycleCDone?.TrySetCanceled(); } catch { }
            reactivarBotones();
            reactivarBotonesC();
            UpdateStatusLeds();
            MessageBox.Show(reason, "Falla COM — parada de emergencia", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        /// <summary>Recibe líneas @... del Arduino y las escribe en el log. Devuelve true si consumió el carácter.</summary>
        private bool ProcessArduinoDiagChar(char data)
        {
            if (_arduinoDiagCollect)
            {
                if (data == '\n' || data == '\r')
                {
                    if (_arduinoDiagBuf.Length > 0)
                        SetAutoStatus($"[ARDUINO] {_arduinoDiagBuf}", append: true);
                    _arduinoDiagBuf.Clear();
                    _arduinoDiagCollect = false;
                }
                else
                    _arduinoDiagBuf.Append(data);
                return true;
            }

            if (data == '@')
            {
                _arduinoDiagCollect = true;
                _arduinoDiagBuf.Clear();
                return true;
            }

            return false;
        }

        private void WriteArduinoCommand(char cmd, string reason)
        {
            EnsureArduinoReady();
            try
            {
                if (puertoArduino == null || !puertoArduino.IsOpen)
                {
                    SetAutoStatus($"[EXE→ARD] '{cmd}' NO enviado — COM6 cerrado ({reason})", append: true);
                    return;
                }
                SetAutoStatus($"[EXE→ARD] '{cmd}' — {reason}", append: true);
                puertoArduino.Write(cmd.ToString());
            }
            catch (Exception ex)
            {
                SetAutoStatus($"[EXE→ARD] ERROR '{cmd}': {ex.Message}", append: true);
            }
        }

        private void AttachBasculaPortHandlers(SerialPort port)
        {
            if (port == null) return;
            port.ErrorReceived -= BasculaPort_ErrorReceived;
            port.ErrorReceived += BasculaPort_ErrorReceived;
        }

        private void BasculaPort_ErrorReceived(object sender, SerialErrorReceivedEventArgs e)
        {
            if (!IsDispenseActive()) return;
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (_scaleFaultLatched) return;
                    EmergencyStopDispense("Error en puerto serial de báscula (" + e.EventType + ").");
                }));
            }
            catch { }
        }

        private bool EnsureScaleCommForValveAction()
        {
            if (IsScaleCommHealthy()) return true;
            if (IsDispenseActive())
                EmergencyStopDispense("Comunicación con básculas no disponible.\nNo se abrirán válvulas.");
            return false;
        }

        // =========================
        // GOOGLE SHEETS: FETCH CSV (por GID)
        // =========================
        private async Task<List<List<string>>> FetchSheetCsvAsync()
        {
            var primary = await FetchSheetCsvByGidAsync(SHEET_GID_PRIMARY);
            if (IsDispenserHoja1(primary)) return primary;

            var fb = await FetchSheetCsvByGidAsync(SHEET_GID_FALLBACK);
            if (IsDispenserHoja1(fb)) return fb;

            return primary ?? fb;
        }

        /// <summary>
        /// Hoja1 tiene encabezado "Alimentadores..." y la bandera VAR INGRESO en D3.
        /// La pestaña Usuarios (otro gid) no cumple esto y rompe E3/B3.
        /// </summary>
        private bool IsDispenserHoja1(List<List<string>> matrix)
        {
            if (matrix == null || matrix.Count < 3) return false;

            string head = "";
            try { head = NormalizeKey(matrix[0][0]); } catch { }
            if (head.Contains("ALIMENTADOR") || head.Contains("DISPENSADOR")) return true;

            try
            {
                if (matrix[2].Count > 3)
                {
                    string d3 = NormalizeKey(matrix[2][3]);
                    if (d3.Contains("VAR INGRESO") || d3.Contains("INGRESO")) return true;
                }
            }
            catch { }

            return false;
        }

        private async Task<List<List<string>>> FetchSheetCsvByGidAsync(string gid)
        {
            string url = $"https://docs.google.com/spreadsheets/d/{SHEET_ID}/export?format=csv&gid={gid}";

            using (var req = new HttpRequestMessage(HttpMethod.Get, url))
            {
                req.Headers.UserAgent.ParseAdd("Mozilla/5.0");

                var resp = await _http.SendAsync(req);
                var csv = await resp.Content.ReadAsStringAsync();

                var head = (csv ?? "").TrimStart();
                if (!resp.IsSuccessStatusCode || head.StartsWith("<"))
                {
                    throw new Exception(
                        "Google Sheets NO devolvió CSV.\n" +
                        "Causa típica: la hoja no es pública ('Anyone with the link can view') o permisos.\n" +
                        $"GID={gid}\n" +
                        $"HTTP={(int)resp.StatusCode} {resp.ReasonPhrase}\n" +
                        $"INICIO:\n{head.Substring(0, Math.Min(200, head.Length))}"
                    );
                }

                return ParseCsv(csv);
            }
        }

        // ============================================================
        //  LECTURA POR ETIQUETA EN CUALQUIER COLUMNA (Label -> valor derecha)
        // ============================================================
        private string GetValueByLabelAnywhere(string label)
        {
            lock (_sheetLock)
            {
                if (_sheet == null) return "";
                string target = NormalizeKey(label);

                for (int r = 0; r < _sheet.Count; r++)
                {
                    var row = _sheet[r];
                    if (row == null) continue;

                    for (int c = 0; c < row.Count; c++)
                    {
                        string key = NormalizeKey(row[c]);
                        if (key == target)
                        {
                            if (c + 1 < row.Count) return (row[c + 1] ?? "").Trim();
                            return "";
                        }
                    }
                }
                return "";
            }
        }

        private string NormalizeKey(object s)
        {
            string x = (s ?? "").ToString().Trim();
            if (x.Length > 0 && x[0] == '\uFEFF') x = x.Substring(1);
            x = System.Text.RegularExpressions.Regex.Replace(x, @"\s+", " ");
            return x.ToUpperInvariant();
        }

        // =========================
        // ENTRADA APP
        // =========================
        private void OpenPaintApp()
        {
            RequirePasswordOrExit();

            button1.Enabled = false;
            button4.Enabled = true;

            _lastProcessSignature = "";
            _lastE3Flag = false;

            _ = RefreshSheetAndUiAsync();

            if (timer1 != null)
            {
                timer1.Stop();
                timer1.Dispose();
                timer1 = null;
            }

            timer1 = new System.Windows.Forms.Timer();
            timer1.Interval = 2000;
            timer1.Tick += async (s, e) =>
            {
                await RefreshSheetAndUiAsync();
                ApplyE3ToButtons();
                CheckScaleCommSafety();
                UpdateStatusLeds();
            };
            timer1.Start();

            SetAutoStatus("Sistema iniciado. Esperando bandera E3=1 para AUTO.", append: true);
        }

        private bool IsE3Active()
        {
            try
            {
                string val = (GetCell("E3") ?? "").Trim();
                if (string.IsNullOrEmpty(val)) return false;
                if (val == "1") return true;
                if (val.Equals("TRUE", StringComparison.OrdinalIgnoreCase)) return true;
                if (double.TryParse(val, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double n))
                    return Math.Abs(n - 1.0) < 0.001;
            }
            catch { }
            return false;
        }

        private void ApplyE3ToButtons()
        {
            try
            {
                bool enable = IsE3Active();

                button2.Enabled = enable;
                button7.Enabled = enable;
                button10.Enabled = enable;
                button12.Enabled = enable;
                button13.Enabled = enable;
                button14.Enabled = enable;
                button15.Enabled = enable;
                button16.Enabled = enable;
                button20.Enabled = enable;
            }
            catch { }
        }

        private void CargarDatosAInterfaz()
        {
            string parteA = GetCell("B3");
            string parteB = GetCell("B4");
            string solvente = GetCell("B5");
            string pintura = GetCell("B6");
            string tipoA = GetCell("B7");
            string tipoB = GetCell("B8");
            string tipoC = GetCell("B9");
            string masa = GetCell("B10");

            textBox1.Text = (parteA ?? "").Trim();
            textBox2.Text = (parteB ?? "").Trim();
            textBox3.Text = (solvente ?? "").Trim();
            textBox7.Text = (masa ?? "").Trim();

            textBox6.Text = (pintura ?? "").Trim();
            textBox4.Text = (tipoA ?? "").Trim();
            textBox5.Text = (tipoB ?? "").Trim();
            textBox11.Text = (tipoC ?? "").Trim();
        }

        private void Form1_Load(object sender, EventArgs e)
        {
            button1.Enabled = true;
        }

        private void Form1_FormClosing(object sender, FormClosingEventArgs e)
        {
            try { _mixDelayCts?.Cancel(); } catch { }
            try { _mixDelayCts?.Dispose(); } catch { }
            _mixDelayCts = null;
            _mixDelayRunning = false;

            cerrarExcel();
            CloseMixCWindow();
            CloseConfirmCWindow();
            StopAutoWorkflow();

            try
            {
                if (puertoArduino != null)
                {
                    try { puertoArduino.DataReceived -= PuertoArduino_DataReceived; } catch { }
                    if (puertoArduino.IsOpen) puertoArduino.Close();
                }

                if (puertoBascula != null)
                {
                    try { puertoBascula.DataReceived -= PuertoBascula_DataReceived; } catch { }
                    if (puertoBascula.IsOpen) puertoBascula.Close();
                }

                if (puertoBascula2 != null)
                {
                    try { puertoBascula2.DataReceived -= PuertoBascula2_DataReceived; } catch { }
                    if (puertoBascula2.IsOpen) puertoBascula2.Close();
                }
            }
            catch { }
        }

        private void Button1_Click(object sender, EventArgs e)
        {
            OpenPaintApp();
        }

        // =========================
        // Cargar datos (A/B + habilita parte C)
        // =========================
        private void Button2_Click(object sender, EventArgs e)
        {
            CargarDatosAInterfaz();

            button22.Enabled = true;

            float.TryParse((textBox1.Text ?? "").Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out peso_A);

            float.TryParse((textBox2.Text ?? "").Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out peso_B);

            float.TryParse((textBox7.Text ?? "").Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out pt_calc);

            float.TryParse((textBox3.Text ?? "").Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out peso_C);

            peso_AB = peso_A + peso_B;
            pTotal = peso_C;

            objetivoC = peso_C;
            _dataLoaded = true;

            if (_autoRunning) SetAutoStatus("Datos A/B/C cargados desde hoja. ObjetivoC actualizado.", append: true);
        }

        private void Button3_Click(object sender, EventArgs e)
        {
            cerrarExcel();
        }

        private void button4_Click(object sender, EventArgs e)
        {
            if (!_autoRunning)
            {
                MessageBox.Show(
                    "Esta versión ya NO usa macros de Excel.\nLa información se lee desde Google Sheets.",
                    "Modo Google Sheets",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information
                );
            }
        }

        private void cerrarExcel()
        {
            try
            {
                if (timer1 != null)
                {
                    timer1.Stop();
                    timer1.Dispose();
                    timer1 = null;
                }

                if (timerResetCheckboxes != null) timerResetCheckboxes.Stop();
                if (timerResetBtnproC != null) timerResetBtnproC.Stop();

                CloseMixCWindow();
            }
            catch { }
        }

        // =========================
        // Puertos (Abrir / Cerrar)
        // =========================
        private void OpenPorts(bool silent)
        {
            if (puertoArduino == null || !puertoArduino.IsOpen)
            {
                puertoArduino = new SerialPort();
                puertoArduino.PortName = "COM6";
                puertoArduino.BaudRate = 115200;

                try
                {
                    puertoArduino.Open();
                    _arduinoOpenedAt = DateTime.Now;
                    _abArmed = false;
                    _cArmed = false;

                    puertoArduino.DataReceived += PuertoArduino_DataReceived;

                    if (!silent)
                        MessageBox.Show("Puerto COM6 (Arduino) abierto.");
                    SetAutoStatus("COM6 abierto (Arduino). Esperando ready...", append: true);
                }
                catch (Exception ex)
                {
                    if (!silent)
                        MessageBox.Show($"Error al abrir COM6:\n{ex.Message}");
                    SetAutoStatus("ERROR abriendo COM6: " + ex.Message, append: true);
                }
            }

            if (puertoBascula == null || !puertoBascula.IsOpen)
            {
                puertoBascula = new SerialPort();
                puertoBascula.PortName = "COM4";
                puertoBascula.BaudRate = 9600;

                try
                {
                    puertoBascula.Open();
                    puertoBascula.DataReceived += PuertoBascula_DataReceived;
                    AttachBasculaPortHandlers(puertoBascula);

                    if (!silent)
                        MessageBox.Show("Puerto COM4 (Báscula) abierto.");
                }
                catch (Exception ex)
                {
                    if (!silent)
                        MessageBox.Show($"Error al abrir COM4:\n{ex.Message}");
                }
            }

            if (puertoBascula2 == null || !puertoBascula2.IsOpen)
            {
                puertoBascula2 = new SerialPort();
                puertoBascula2.PortName = "COM8";
                puertoBascula2.BaudRate = 9600;

                try
                {
                    puertoBascula2.DataReceived += PuertoBascula2_DataReceived;
                    AttachBasculaPortHandlers(puertoBascula2);
                    puertoBascula2.Open();

                    if (!silent)
                        MessageBox.Show("Báscula #2 conectada en COM8.");
                }
                catch (Exception ex)
                {
                    if (!silent)
                        MessageBox.Show($"Error al abrir COM8:\n{ex.Message}", "Error Báscula #2", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }

            _scaleWatchGraceUntil = DateTime.Now.Add(ScaleWatchGraceAfterPorts);
            UpdateStatusLeds();
        }

        private void EnsureArduinoReady()
        {
            try
            {
                if (puertoArduino == null || !puertoArduino.IsOpen) return;
                if (_arduinoOpenedAt == DateTime.MinValue) return;

                int ms = (int)(DateTime.Now - _arduinoOpenedAt).TotalMilliseconds;
                if (ms < ARDUINO_READY_MS)
                {
                    int wait = ARDUINO_READY_MS - ms;
                    // pequeño sleep (solo al inicio) para no perder el primer comando por reset
                    Thread.Sleep(Math.Min(wait, 2000));
                }
            }
            catch { }
        }

        private void button5_Click(object sender, EventArgs e)
        {
            OpenPorts(silent: _autoRunning);
        }

        private void button9_Click(object sender, EventArgs e)
        {
            try
            {
                if (puertoArduino != null && puertoArduino.IsOpen)
                {
                    puertoArduino.Close();
                    if (!_autoRunning) MessageBox.Show("Puerto COM6 (Arduino) cerrado.");
                }

                if (puertoBascula != null && puertoBascula.IsOpen)
                {
                    puertoBascula.Close();
                    if (!_autoRunning) MessageBox.Show("Puerto COM4 (Báscula 1) cerrado.");
                }

                if (puertoBascula2 != null && puertoBascula2.IsOpen)
                {
                    puertoBascula2.Close();
                    if (!_autoRunning) MessageBox.Show("Puerto COM8 (Báscula 2) cerrado.");
                }

                // ✅ reset de estados (por si se reabren puertos)
                _abArmed = false;
                _cArmed = false;
            }
            catch { }

            _bascula1LastRx = DateTime.MinValue;
            _bascula2LastRx = DateTime.MinValue;
            UpdateStatusLeds();
        }
        private void PuertoArduino_DataReceived(object sender, SerialDataReceivedEventArgs e)
        {
            try
            {
                char data = (char)puertoArduino.ReadChar();

                if (!this.IsDisposed)
                {
                    this.Invoke(new Action(() =>
                    {
                        if (ProcessArduinoDiagChar(data))
                            return;

                        MostrarEnTextBox9($"Recibido: {data}");

                        // ============================================================
                        // ✅ GATING: ignora basura inicial del Arduino y tokens fuera de estado
                        // ============================================================
                        if (!IsArduinoWarm())
                        {
                            // Arduino suele resetear al abrir COM y puede mandar ruido.
                            return;
                        }

                        // Ignora tokens A/B/C/D si aún no se presionó “Aceptar” o no se cargaron datos
                        if ((data == 'A' || data == 'B' || data == 'C' || data == 'D') &&
                            (!_abArmed || !_dataLoaded || peso_AB <= 0.001f))
                        {
                            if (_autoRunning)
                                SetAutoStatus($"IGNORADO token {data} (AB no armado o datos no cargados). peso_AB={peso_AB:0.###}", append: true);
                            return;
                        }

                        // Ignora tokens F/G si aún no se inició Parte C o no hay objetivo C válido
                        if ((data == 'F' || data == 'G') &&
                            (!_cArmed || objetivoC <= 0.001f))
                        {
                            if (_autoRunning)
                                SetAutoStatus($"IGNORADO token {data} (C no armado u objetivo inválido). objetivoC={objetivoC:0.###}", append: true);
                            return;
                        }

                        if (data == 'A')
                        {
                            if (!EnsureScaleCommForValveAction()) return;
                            if (peso_recibido < peso_A && puertoArduino.IsOpen)
                            {
                                puertoArduino.Write("4");
                            }
                            textBox12.BackColor = Color.Green;
                        }
                        // ✅ B
                        else if (data == 'B')
                        {
                            if ((peso_recibido >= peso_A) && (puertoArduino.IsOpen))
                            {
                                puertoArduino.Write("5");
                            }
                            textBox12.BackColor = Color.White;
                        }
                        else if (data == 'C')
                        {
                            if (!EnsureScaleCommForValveAction()) return;
                            if (peso_recibido < peso_AB && puertoArduino.IsOpen)
                            {
                                puertoArduino.Write("6");
                            }
                            textBox13.BackColor = Color.Green;
                            checkBox1.Checked = true;
                        }
                        // ✅ D (FIN A/B): solo báscula AB (COM4 / peso_recibido). La báscula 2 es el contenedor C.
                        else if (data == 'D')
                        {
                            if (!EnsureScaleCommForValveAction()) return;

                            if ((peso_recibido >= peso_AB) && puertoArduino.IsOpen)
                            {
                                puertoArduino.Write("7");

                                textBox13.BackColor = Color.White;
                                timerResetCheckboxes.Start();

                                if (_autoRunning)
                                    SetAutoStatus($"A/B FIN ✅ peso AB={peso_recibido:0.###} >= objetivo {peso_AB:0.###}", append: true);
                            }
                            else
                            {
                                if (_autoRunning)
                                    SetAutoStatus($"A/B esperando... peso AB={peso_recibido:0.###} (objetivo {peso_AB:0.###})", append: true);
                            }
                        }

                        if (data == 'F')
                        {
                            if (!EnsureScaleCommForValveAction()) return;
                            if (_autoRunning) SetAutoStatus($"Parte C: peso={peso_recibidoDos:0.###} / objetivo={objetivoC:0.###} (F)", append: true);

                            if ((peso_recibidoDos < objetivoC) && (puertoArduino.IsOpen))
                            {
                                puertoArduino.Write("9");
                            }
                            checkBox4.Checked = true;
                            textBox14.BackColor = Color.Green;
                        }
                        else if (data == 'G')
                        {
                            // <<<< FIX CRÍTICO: NO marcar fin ni resetear si aún no llega al objetivo
                            if (peso_recibidoDos >= objetivoC)
                            {
                                if (_autoRunning) SetAutoStatus($"Parte C FIN ✅ peso={peso_recibidoDos:0.###} >= objetivo={objetivoC:0.###} (G)", append: true);

                                if (puertoArduino.IsOpen)
                                    puertoArduino.Write("A");

                                textBox14.BackColor = Color.White;
                                timerResetBtnproC.Start();
                            }
                            else
                            {
                                if (_autoRunning) SetAutoStatus($"Parte C esperando... peso={peso_recibidoDos:0.###} / objetivo={objetivoC:0.###} (G)", append: true);
                            }
                        }
                    }));
                }
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
            catch (COMException) { }
            catch { }
        }

        private void PuertoBascula_DataReceived(object sender, SerialDataReceivedEventArgs e)
        {
            try
            {
                string data_uno = puertoBascula.ReadLine();
                _bascula1LastRx = DateTime.Now;

                if (!this.IsDisposed)
                {
                    this.Invoke(new Action(() =>
                    {
                        MostrarEnTextBox8(data_uno);
                        UpdateComLed();
                    }));
                }
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
            catch (COMException) { }
            catch { }
        }

        private void PuertoBascula2_DataReceived(object sender, SerialDataReceivedEventArgs e)
        {
            try
            {
                string data_dos = puertoBascula2.ReadLine();
                _bascula2LastRx = DateTime.Now;

                if (!this.IsDisposed)
                {
                    this.Invoke(new Action(() =>
                    {
                        MostrarEnTextBox10(data_dos);
                        UpdateComLed();
                    }));
                }
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
            catch (COMException) { }
            catch { }
        }

        private void MostrarEnTextBox9(string texto)
        {
            textBox9.AppendText(texto + Environment.NewLine);
        }

        private void MostrarEnTextBox8(string texto_uno)
        {
            textBox8.Text = (texto_uno + Environment.NewLine);

            float.TryParse(textBox8.Text.Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out peso_recibido);
        }

        private void MostrarEnTextBox10(string data_dos)
        {
            textBox10.Text = (data_dos + Environment.NewLine);

            float.TryParse(textBox10.Text.Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out peso_recibidoDos);
        }

        // =========================
        // Ciclo C
        // =========================
        private void button6_Click(object sender, EventArgs e)
        {
            desactivarBotonesC_uno();
            button19.Enabled = true;

            bool arduinoAbierto = puertoArduino != null && puertoArduino.IsOpen;
            bool bascula1Abierta = puertoBascula != null && puertoBascula.IsOpen;
            bool bascula2Abierta = puertoBascula2 != null && puertoBascula2.IsOpen;

            if (!arduinoAbierto && !bascula1Abierta && !bascula2Abierta)
            {
                if (!_autoRunning)
                {
                    MessageBox.Show("Debe abrir al menos uno de los puertos de comunicación (Arduino o Básculas) antes de continuar.",
                                    "Puertos no abiertos",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Warning);
                }

                reactivarBotonesC();
                return;
            }
            else
            {
                EnsureArduinoReady();
                if (puertoArduino != null && puertoArduino.IsOpen)
                    puertoArduino.Write("x");
            }
        }

        private void button8_Click(object sender, EventArgs e)
        {
            desactivarBotonesC_dos();
            button19.Enabled = true;

            bool arduinoAbierto = puertoArduino != null && puertoArduino.IsOpen;
            bool bascula1Abierta = puertoBascula != null && puertoBascula.IsOpen;
            bool bascula2Abierta = puertoBascula2 != null && puertoBascula2.IsOpen;

            if (!arduinoAbierto && !bascula1Abierta && !bascula2Abierta)
            {
                if (!_autoRunning)
                {
                    MessageBox.Show("Debe abrir al menos uno de los puertos de comunicación (Arduino o Básculas) antes de continuar.",
                                    "Puertos no abiertos",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Warning);
                }

                reactivarBotonesC();
                return;
            }
            else
            {
                EnsureArduinoReady();
                if (puertoArduino != null && puertoArduino.IsOpen)
                    puertoArduino.Write("y");
            }
        }

        private void button11_Click(object sender, EventArgs e)
        {
            desactivarBotonesC_tres();
            button19.Enabled = true;

            bool arduinoAbierto = puertoArduino != null && puertoArduino.IsOpen;
            bool bascula1Abierta = puertoBascula != null && puertoBascula.IsOpen;
            bool bascula2Abierta = puertoBascula2 != null && puertoBascula2.IsOpen;

            if (!arduinoAbierto && !bascula1Abierta && !bascula2Abierta)
            {
                if (!_autoRunning)
                {
                    MessageBox.Show("Debe abrir al menos uno de los puertos de comunicación (Arduino o Básculas) antes de continuar.",
                                    "Puertos no abiertos",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Warning);
                }

                reactivarBotonesC();
                return;
            }
            else
            {
                EnsureArduinoReady();
                if (puertoArduino != null && puertoArduino.IsOpen)
                    puertoArduino.Write("z");
            }
        }

        private void TimerResetCheckboxes_Tick(object sender, EventArgs e)
        {
            timerResetCheckboxes.Stop();

            checkBox1.Checked = false;
            checkBox2.Checked = false;
            checkBox4.Checked = false;

            reactivarBotones();

            // ✅ Señal "Ciclo A/B terminado" para AUTO (ahora solo sucede cuando D validó condiciones)
            try { _tcsCycleABDone?.TrySetResult(true); } catch { }
            _abArmed = false; // ✅ ya terminó A/B

            // ✅ Confirmación Parte C
            try { ShowConfirmCWindow(showDonePopup: !_autoRunning); } catch { }
        }

        private void TimerResetBtnproC_Tick(object sender, EventArgs e)
        {
            timerResetBtnproC.Stop();
            reactivarBotonesC();

            // ✅ Señal "Ciclo C terminado (F/G)"
            try { _tcsCycleCDone?.TrySetResult(true); } catch { }
            _cArmed = false; // ✅ ya terminó C
        }

        // =========================
        // Ciclo A/B (producto principal)
        // =========================
        private void button7_Click(object sender, EventArgs e)
        {
            desactivarBotones_Uno();
            button17.Enabled = true;

            bool arduinoAbierto = puertoArduino != null && puertoArduino.IsOpen;
            bool bascula1Abierta = puertoBascula != null && puertoBascula.IsOpen;
            bool bascula2Abierta = puertoBascula2 != null && puertoBascula2.IsOpen;

            if (!arduinoAbierto && !bascula1Abierta && !bascula2Abierta)
            {
                if (!_autoRunning)
                {
                    MessageBox.Show("Debe abrir al menos uno de los puertos de comunicación (Arduino o Básculas) antes de continuar.",
                                    "Puertos no abiertos",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Warning);
                }

                reactivarBotones();
                return;
            }
            else
            {
                EnsureArduinoReady();
                if (puertoArduino != null && puertoArduino.IsOpen)
                    puertoArduino.Write("a");
            }
        }

        private void button12_Click(object sender, EventArgs e)
        {
            desactivarBotones_Dos();
            button17.Enabled = true;

            bool arduinoAbierto = puertoArduino != null && puertoArduino.IsOpen;
            bool bascula1Abierta = puertoBascula != null && puertoBascula.IsOpen;
            bool bascula2Abierta = puertoBascula2 != null && puertoBascula2.IsOpen;

            if (!arduinoAbierto && !bascula1Abierta && !bascula2Abierta)
            {
                if (!_autoRunning)
                {
                    MessageBox.Show("Debe abrir al menos uno de los puertos de comunicación (Arduino o Básculas) antes de continuar.",
                                    "Puertos no abiertos",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Warning);
                }

                reactivarBotones();
                return;
            }
            else
            {
                EnsureArduinoReady();
                if (puertoArduino != null && puertoArduino.IsOpen)
                    puertoArduino.Write("b");
            }
        }

        private void button13_Click(object sender, EventArgs e)
        {
            desactivarBotones_Tres();
            button17.Enabled = true;

            bool arduinoAbierto = puertoArduino != null && puertoArduino.IsOpen;
            bool bascula1Abierta = puertoBascula != null && puertoBascula.IsOpen;
            bool bascula2Abierta = puertoBascula2 != null && puertoBascula2.IsOpen;

            if (!arduinoAbierto && !bascula1Abierta && !bascula2Abierta)
            {
                if (!_autoRunning)
                {
                    MessageBox.Show("Debe abrir al menos uno de los puertos de comunicación (Arduino o Básculas) antes de continuar.",
                                    "Puertos no abiertos",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Warning);
                }

                reactivarBotones();
                return;
            }
            else
            {
                EnsureArduinoReady();
                if (puertoArduino != null && puertoArduino.IsOpen)
                    puertoArduino.Write("c");
            }
        }

        private void button14_Click(object sender, EventArgs e)
        {
            desactivarBotones_Cuatro();
            button17.Enabled = true;

            bool arduinoAbierto = puertoArduino != null && puertoArduino.IsOpen;
            bool bascula1Abierta = puertoBascula != null && puertoBascula.IsOpen;
            bool bascula2Abierta = puertoBascula2 != null && puertoBascula2.IsOpen;

            if (!arduinoAbierto && !bascula1Abierta && !bascula2Abierta)
            {
                if (!_autoRunning)
                {
                    MessageBox.Show("Debe abrir al menos uno de los puertos de comunicación (Arduino o Básculas) antes de continuar.",
                                    "Puertos no abiertos",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Warning);
                }

                reactivarBotones();
                return;
            }
            else
            {
                EnsureArduinoReady();
                if (puertoArduino != null && puertoArduino.IsOpen)
                    puertoArduino.Write("d");
            }
        }

        private void button15_Click(object sender, EventArgs e)
        {
            desactivarBotones_Cinco();
            button17.Enabled = true;

            bool arduinoAbierto = puertoArduino != null && puertoArduino.IsOpen;
            bool bascula1Abierta = puertoBascula != null && puertoBascula.IsOpen;
            bool bascula2Abierta = puertoBascula2 != null && puertoBascula2.IsOpen;

            if (!arduinoAbierto && !bascula1Abierta && !bascula2Abierta)
            {
                if (!_autoRunning)
                {
                    MessageBox.Show("Debe abrir al menos uno de los puertos de comunicación (Arduino o Básculas) antes de continuar.",
                                    "Puertos no abiertos",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Warning);
                }

                reactivarBotones();
                return;
            }
            else
            {
                EnsureArduinoReady();
                if (puertoArduino != null && puertoArduino.IsOpen)
                    puertoArduino.Write("e");
            }
        }

        private void button16_Click(object sender, EventArgs e)
        {
            desactivarBotones_Seis();
            button17.Enabled = true;

            bool arduinoAbierto = puertoArduino != null && puertoArduino.IsOpen;
            bool bascula1Abierta = puertoBascula != null && puertoBascula.IsOpen;
            bool bascula2Abierta = puertoBascula2 != null && puertoBascula2.IsOpen;

            if (!arduinoAbierto && !bascula1Abierta && !bascula2Abierta)
            {
                if (!_autoRunning)
                {
                    MessageBox.Show("Debe abrir al menos uno de los puertos de comunicación (Arduino o Básculas) antes de continuar.",
                                    "Puertos no abiertos",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Warning);
                }

                reactivarBotones();
                return;
            }
            else
            {
                EnsureArduinoReady();
                if (puertoArduino != null && puertoArduino.IsOpen)
                    puertoArduino.Write("f");
            }
        }

        private void button10_Click(object sender, EventArgs e)
        {
            bool arduinoAbierto = puertoArduino != null && puertoArduino.IsOpen;
            bool bascula1Abierta = puertoBascula != null && puertoBascula.IsOpen;
            bool bascula2Abierta = puertoBascula2 != null && puertoBascula2.IsOpen;

            button17.Enabled = true;
            desactivarBotones_Siete();

            if (!arduinoAbierto && !bascula1Abierta && !bascula2Abierta)
            {
                if (!_autoRunning)
                {
                    MessageBox.Show("Debe abrir al menos uno de los puertos de comunicación (Arduino o Básculas) antes de continuar.",
                                    "Puertos no abiertos",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Warning);
                }

                reactivarBotones();
                return;
            }
            else
            {
                EnsureArduinoReady();
                if (puertoArduino != null && puertoArduino.IsOpen)
                    puertoArduino.Write("g");
            }
        }

        private void button17_Click(object sender, EventArgs e)
        {
            bool arduinoAbierto = puertoArduino != null && puertoArduino.IsOpen;
            bool bascula1Abierta = puertoBascula != null && puertoBascula.IsOpen;
            bool bascula2Abierta = puertoBascula2 != null && puertoBascula2.IsOpen;

            button17.Enabled = false;

            if (!arduinoAbierto && !bascula1Abierta && !bascula2Abierta)
            {
                if (!_autoRunning)
                {
                    MessageBox.Show("Debe abrir al menos uno de los puertos de comunicación (Arduino o Básculas) antes de continuar.",
                                    "Puertos no abiertos",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Warning);
                }

                reactivarBotones();
                return;
            }
            else
            {
                EnsureArduinoReady();
                if (puertoArduino != null && puertoArduino.IsOpen)
                {
                    // ✅ ARM A/B: a partir de aquí ya se aceptan tokens A/B/C/D
                    _abArmed = true;
                    _tcsCycleABDone = new TaskCompletionSource<bool>();
                    puertoArduino.Write("s");
                }
            }
        }

        private void button18_Click(object sender, EventArgs e)
        {
            reactivarBotones();

            bool arduinoAbierto = puertoArduino != null && puertoArduino.IsOpen;
            bool bascula1Abierta = puertoBascula != null && puertoBascula.IsOpen;
            bool bascula2Abierta = puertoBascula2 != null && puertoBascula2.IsOpen;

            if (!arduinoAbierto && !bascula1Abierta && !bascula2Abierta)
            {
                if (!_autoRunning)
                {
                    MessageBox.Show("Debe abrir al menos uno de los puertos de comunicación (Arduino o Básculas) antes de continuar.",
                                    "Puertos no abiertos",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Warning);
                }

                reactivarBotonesC();
                return;
            }
            else
            {
                EnsureArduinoReady();
                if (puertoArduino != null && puertoArduino.IsOpen)
                {
                    _abArmed = false;
                    puertoArduino.Write("k");
                }
            }
        }

        private async void button19_Click(object sender, EventArgs e)
        {
            bool arduinoAbierto = puertoArduino != null && puertoArduino.IsOpen;
            bool bascula1Abierta = puertoBascula != null && puertoBascula.IsOpen;
            bool bascula2Abierta = puertoBascula2 != null && puertoBascula2.IsOpen;

            button19.Enabled = false;
            button21.Enabled = false;

            if (!arduinoAbierto && !bascula1Abierta && !bascula2Abierta)
            {
                if (!_autoRunning)
                {
                    MessageBox.Show("Debe abrir al menos uno de los puertos de comunicación (Arduino o Básculas) antes de continuar.",
                                    "Puertos no abiertos",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Warning);
                }

                reactivarBotonesC();
                return;
            }

            if (_mixDelayRunning) return;
            _mixDelayRunning = true;

            ShowMixCWindow(showDonePopup: !_autoRunning);

            // Dispara w al abrir el timer (PLC inicia C). El conteo 17 min es solo visual.
            try
            {
                EnsureArduinoReady();
                if (puertoArduino != null && puertoArduino.IsOpen)
                {
                    _cArmed = true;
                    if (!_autoRunning)
                        _tcsCycleCDone = new TaskCompletionSource<bool>();
                    puertoArduino.Write("w");
                }
            }
            catch { }

            try { _mixDelayCts?.Cancel(); } catch { }
            try { _mixDelayCts?.Dispose(); } catch { }
            _mixDelayCts = new CancellationTokenSource();

            try
            {
                await Task.Delay(MixCLimit, _mixDelayCts.Token);
            }
            catch (TaskCanceledException)
            {
            }
            finally
            {
                _mixDelayRunning = false;
                try { _mixDelayCts?.Dispose(); } catch { }
                _mixDelayCts = null;
                CloseMixCWindow();
            }
        }

        private void button20_Click(object sender, EventArgs e)
        {
            try { _mixDelayCts?.Cancel(); } catch { }
            try { _mixDelayCts?.Dispose(); } catch { }
            _mixDelayCts = null;
            _mixDelayRunning = false;

            reactivarBotonesC();
            CloseMixCWindow();

            bool arduinoAbierto = puertoArduino != null && puertoArduino.IsOpen;
            bool bascula1Abierta = puertoBascula != null && puertoBascula.IsOpen;
            bool bascula2Abierta = puertoBascula2 != null && puertoBascula2.IsOpen;

            if (!arduinoAbierto && !bascula1Abierta && !bascula2Abierta)
            {
                if (!_autoRunning)
                {
                    MessageBox.Show("Debe abrir al menos uno de los puertos de comunicación (Arduino o Básculas) antes de continuar.",
                                    "Puertos no abiertos",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Warning);
                }

                return;
            }
            else
            {
                EnsureArduinoReady();
                if (puertoArduino != null && puertoArduino.IsOpen)
                    puertoArduino.Write("h");
            }
        }

        private void button21_Click(object sender, EventArgs e)
        {
            bool arduinoAbierto = puertoArduino != null && puertoArduino.IsOpen;
            bool bascula1Abierta = puertoBascula != null && puertoBascula.IsOpen;
            bool bascula2Abierta = puertoBascula2 != null && puertoBascula2.IsOpen;

            button21.Enabled = false;

            if (!arduinoAbierto && !bascula1Abierta && !bascula2Abierta)
            {
                if (!_autoRunning)
                {
                    MessageBox.Show("Debe abrir al menos uno de los puertos de comunicación (Arduino o Básculas) antes de continuar.",
                                    "Puertos no abiertos",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Warning);
                }

                reactivarBotonesC();
                return;
            }
            else
            {
                EnsureArduinoReady();
                if (puertoArduino != null && puertoArduino.IsOpen)
                    puertoArduino.Write("p");
            }
        }

        private void button22_Click(object sender, EventArgs e)
        {
            objetivoC = peso_C;

            if (!_autoRunning)
            {
                MessageBox.Show($"Parte C almacenada: {objetivoC:0.###}", "Valor almacenado",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }

            activBtnC_1stCycle();
        }

        private void EnableMixStartButton()
        {
            button19.Enabled = true;
            button19.BackColor = Color.LimeGreen;
            button19.UseVisualStyleBackColor = false;
        }

        private void DisableMixStartButton()
        {
            button19.Enabled = false;
            button19.UseVisualStyleBackColor = true;
            button19.BackColor = SystemColors.Control;
        }

        private void button23_Click(object sender, EventArgs e)
        {
            bool arduinoAbierto = puertoArduino != null && puertoArduino.IsOpen;
            bool bascula1Abierta = puertoBascula != null && puertoBascula.IsOpen;
            bool bascula2Abierta = puertoBascula2 != null && puertoBascula2.IsOpen;

            button19.Enabled = false;
            desactivarBotonesC_cuatro();

            if (!arduinoAbierto && !bascula1Abierta && !bascula2Abierta)
            {
                if (!_autoRunning)
                {
                    MessageBox.Show("Debe abrir al menos uno de los puertos de comunicación (Arduino o Básculas) antes de continuar.",
                                    "Puertos no abiertos",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Warning);
                }

                reactivarBotonesC();
                return;
            }
            else
            {
                EnsureArduinoReady();
                if (puertoArduino != null && puertoArduino.IsOpen)
                    puertoArduino.Write("j");
            }
        }

        private void button24_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(textBox15.Text))
            {
                MessageBox.Show("No hay valor de thinner cargado desde la hoja.", "Thinner",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            MessageBox.Show($"Thinner listo: {textBox15.Text} kg", "Thinner",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void label15_Click(object sender, EventArgs e) { }

        private void textBox15_TextChanged(object sender, EventArgs e) { }

        // =========================
        // ENABLE/DISABLE GROUPS
        // =========================
        private void desactivarBotones_Uno() { button10.Enabled = false; button12.Enabled = false; button13.Enabled = false; button14.Enabled = false; button15.Enabled = false; button16.Enabled = false; }
        private void desactivarBotones_Dos() { button7.Enabled = false; button10.Enabled = false; button13.Enabled = false; button14.Enabled = false; button15.Enabled = false; button16.Enabled = false; }
        private void desactivarBotones_Tres() { button7.Enabled = false; button10.Enabled = false; button12.Enabled = false; button14.Enabled = false; button15.Enabled = false; button16.Enabled = false; }
        private void desactivarBotones_Cuatro() { button7.Enabled = false; button10.Enabled = false; button12.Enabled = false; button13.Enabled = false; button15.Enabled = false; button16.Enabled = false; }
        private void desactivarBotones_Cinco() { button7.Enabled = false; button10.Enabled = false; button12.Enabled = false; button13.Enabled = false; button14.Enabled = false; button16.Enabled = false; }
        private void desactivarBotones_Seis() { button7.Enabled = false; button10.Enabled = false; button12.Enabled = false; button13.Enabled = false; button14.Enabled = false; button15.Enabled = false; }
        private void desactivarBotones_Siete() { button7.Enabled = false; button12.Enabled = false; button13.Enabled = false; button14.Enabled = false; button15.Enabled = false; button16.Enabled = false; }

        private void desactivarBotonesC_uno() { button8.Enabled = false; button11.Enabled = false; button23.Enabled = false; }
        private void desactivarBotonesC_dos() { button6.Enabled = false; button11.Enabled = false; button23.Enabled = false; }
        private void desactivarBotonesC_tres() { button6.Enabled = false; button8.Enabled = false; button23.Enabled = false; }
        private void desactivarBotonesC_cuatro() { button6.Enabled = false; button8.Enabled = false; button11.Enabled = false; }

        void reactivarBotones() { button7.Enabled = true; button10.Enabled = true; button12.Enabled = true; button13.Enabled = true; button14.Enabled = true; button15.Enabled = true; button16.Enabled = true; }
        void reactivarBotonesC() { button6.Enabled = true; button8.Enabled = true; button11.Enabled = true; button20.Enabled = true; button21.Enabled = true; button23.Enabled = true; }
        void activBtnC_1stCycle() { button6.Enabled = true; button8.Enabled = true; button11.Enabled = true; button21.Enabled = true; button23.Enabled = true; }

        // ============================================================
        //  KIOSK PASSWORD (FIX: no solapar)
        // ============================================================
        private void RequirePasswordOrExit()
        {
            if (_passwordDialogOpen) return;

            _passwordDialogOpen = true;

            try
            {
                SetUiLocked(true);

                bool ok = ShowPasswordDialog();
                if (!ok)
                {
                    try { this.Close(); } catch { }
                    return;
                }

                SetUiLocked(false);

                try
                {
                    this.ActiveControl = button4;
                    button4.Focus();
                }
                catch { }
            }
            finally
            {
                _passwordDialogOpen = false;
            }
        }

        private void SetUiLocked(bool locked)
        {
            foreach (Control c in this.Controls)
            {
                if (c is Button || c is TextBox || c is ComboBox || c is CheckBox || c is GroupBox)
                    c.Enabled = !locked;
            }

            if (locked) button1.Enabled = true;
        }

        private bool ShowPasswordDialog()
        {
            const string PASS = "DYT361";

            using (Form dlg = new Form())
            {
                dlg.Text = "Acceso";
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = FormStartPosition.CenterScreen;
                dlg.MinimizeBox = false;
                dlg.MaximizeBox = false;
                dlg.TopMost = true;
                dlg.Width = 360;
                dlg.Height = 170;

                Label lbl = new Label { Text = "Ingresa contraseña:", Left = 12, Top = 18, AutoSize = true };

                TextBox tb = new TextBox { Left = 12, Top = 45, Width = 320, UseSystemPasswordChar = true };

                Button ok = new Button { Text = "Entrar", Left = 172, Top = 82, Width = 75, DialogResult = DialogResult.OK };
                Button cancel = new Button { Text = "Salir", Left = 257, Top = 82, Width = 75, DialogResult = DialogResult.Cancel };

                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;

                dlg.Controls.Add(lbl);
                dlg.Controls.Add(tb);
                dlg.Controls.Add(ok);
                dlg.Controls.Add(cancel);

                while (true)
                {
                    var r = dlg.ShowDialog();
                    if (r == DialogResult.Cancel) return false;

                    if (tb.Text == PASS) return true;

                    MessageBox.Show("Contraseña incorrecta.", "Acceso denegado",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);

                    tb.Clear();
                    tb.Focus();
                }
            }
        }

        // ============================================================
        // Ventana conteo Mezcla C (17 min)
        // ============================================================
        private void ShowMixCWindow(bool showDonePopup)
        {
            if (_mixCForm != null && !_mixCForm.IsDisposed)
            {
                try { _mixCForm.TopMost = true; _mixCForm.BringToFront(); _mixCForm.Activate(); } catch { }
                return;
            }

            _mixCForm = new FormMixC(MixCLimit, showDonePopup);

            try
            {
                int x = this.Left + (this.Width - _mixCForm.Width) - 40;
                int y = this.Top + 210;
                _mixCForm.Location = new Point(x, y);
            }
            catch { }

            _mixCForm.FormClosed += (s, e) => { _mixCForm = null; };
            _mixCForm.Show(this);
        }

        private void CloseMixCWindow()
        {
            try
            {
                if (_mixCForm != null && !_mixCForm.IsDisposed)
                    _mixCForm.Close();
            }
            catch { }
            finally { _mixCForm = null; }
        }

        // ============================================================
        // Confirmación Parte C
        // ============================================================
        private void ShowConfirmCWindow(bool showDonePopup)
        {
            if (_confirmCForm != null && !_confirmCForm.IsDisposed)
            {
                try { _confirmCForm.TopMost = true; _confirmCForm.BringToFront(); _confirmCForm.Activate(); } catch { }
                return;
            }

            if (_tcsConfirmC == null || _tcsConfirmC.Task.IsCompleted)
                _tcsConfirmC = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            _confirmCForm = new FormConfirmC(
                ConfirmCLimit,
                showDonePopup,
                onConfirm: () =>
                {
                    try { _tcsConfirmC?.TrySetResult(true); } catch { }
                },
                onCancel: () => { try { _tcsConfirmC?.TrySetResult(false); } catch { } }
            );

            try
            {
                int x = this.Left + (this.Width - _confirmCForm.Width) - 40;
                int y = this.Top + 350;
                _confirmCForm.Location = new Point(x, y);
            }
            catch { }

            _confirmCForm.FormClosed += (s, e) => { _confirmCForm = null; };
            _confirmCForm.Show(this);
        }

        private void CloseConfirmCWindow()
        {
            try
            {
                if (_confirmCForm != null && !_confirmCForm.IsDisposed)
                    _confirmCForm.Close();
            }
            catch { }
            finally { _confirmCForm = null; }
        }

        private async Task<bool> WaitForConfirmCAsync(CancellationToken ct)
        {
            if (_tcsConfirmC == null || _tcsConfirmC.Task.IsCompleted)
                _tcsConfirmC = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            ShowConfirmCWindow(showDonePopup: false);

            using (ct.Register(() => { try { _tcsConfirmC.TrySetCanceled(); } catch { } }))
            {
                return await _tcsConfirmC.Task;
            }
        }

        // ============================================================
        //  GOOGLE SHEETS CSV (refresh) + detección proceso nuevo + AUTO
        // ============================================================
        private async Task RefreshSheetAndUiAsync()
        {
            try
            {
                var matrix = await FetchSheetCsvAsync();

                lock (_sheetLock)
                {
                    _sheet = matrix;
                    _sheetLastOk = DateTime.Now;
                }

                _sheetCommOk = true;
                UpdateWifiLed();

                if (!IsDispenserHoja1(matrix))
                {
                    SetAutoStatus("⚠ CSV no es Hoja1 (revisa gid de la hoja).", append: true);
                    return;
                }

                CargarDatosAInterfaz();
                ApplyE3ToButtons();

                bool e3Now = IsE3Active();
                bool e3Rising = e3Now && !_lastE3Flag;
                _lastE3Flag = e3Now;

                bool shouldStartAuto = e3Rising;

                var sig = BuildProcessSignatureNormalized();
                if (!string.IsNullOrWhiteSpace(sig))
                {
                    if (string.IsNullOrWhiteSpace(_lastProcessSignature))
                    {
                        _lastProcessSignature = sig;
                        if (e3Now) shouldStartAuto = true;
                    }
                    else if (!string.Equals(sig, _lastProcessSignature, StringComparison.Ordinal))
                    {
                        _lastProcessSignature = sig;

                        StopAutoWorkflow();
                        RequirePasswordOrExit();

                        if (e3Now) shouldStartAuto = true;
                    }
                }

                if (shouldStartAuto)
                {
                    SetAutoStatus("Bandera E3=1 — disparando AUTO...", append: true);
                    _ = TryStartAutoWorkflowAsync();
                }
            }
            catch (Exception ex)
            {
                _sheetCommOk = false;
                UpdateWifiLed();
                SetAutoStatus("ERROR leyendo Google Sheets: " + ex.Message, append: true);

                if (!_debugShown)
                {
                    _debugShown = true;
                    MessageBox.Show(ex.Message, "ERROR leyendo Google Sheets",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private string BuildProcessSignatureNormalized()
        {
            string a = NormalizeKey(GetCell("B3"));
            string b = NormalizeKey(GetCell("B4"));
            string solv = NormalizeKey(GetCell("B5"));
            string prod = NormalizeKey(GetProductoPrincipal());
            string masa = NormalizeKey(GetCell("B10"));
            return $"{a}|{b}|{solv}|{prod}|{masa}";
        }

        private async Task TryStartAutoWorkflowAsync()
        {
            if (_autoRunning) return;
            if (!IsE3Active()) return;

            await Task.Delay(250);
            if (!IsE3Active() || _autoRunning) return;
            StartAutoWorkflow();
        }

        private void StartAutoWorkflow()
        {
            if (_autoRunning) return;

            StopAutoWorkflow();
            _autoCts = new CancellationTokenSource();
            _ = RunAutoWorkflowAsync(_autoCts.Token);
        }

        private void StopAutoWorkflow()
        {
            try
            {
                if (_autoCts != null)
                {
                    _autoCts.Cancel();
                    _autoCts.Dispose();
                }
            }
            catch { }
            finally
            {
                _autoCts = null;
                _autoRunning = false;

                CloseConfirmCWindow();

                try { _tcsConfirmC?.TrySetCanceled(); } catch { }
                _tcsConfirmC = null;
                try { _tcsCycleABDone?.TrySetCanceled(); } catch { }
                try { _tcsCycleCDone?.TrySetCanceled(); } catch { }
                _tcsCycleABDone = null;
                _tcsCycleCDone = null;

                SetAutoStatus("AUTO detenido/cancelado.", append: true);
            }
        }

        private async Task RunAutoWorkflowAsync(CancellationToken ct)
        {
            _autoRunning = true;

            try
            {
                const int STEP_DELAY = 2000;

                SetAutoStatus("AUTO INICIADO (E3=1).", append: false);

                SetAutoStatus("Paso 1/8: Abriendo puertos...", append: true);
                bool arduinoAbierto = puertoArduino != null && puertoArduino.IsOpen;
                bool bascula1Abierta = puertoBascula != null && puertoBascula.IsOpen;
                bool bascula2Abierta = puertoBascula2 != null && puertoBascula2.IsOpen;

                if (!arduinoAbierto || !bascula1Abierta || !bascula2Abierta)
                    OpenPorts(silent: true);

                await Task.Delay(STEP_DELAY, ct);

                if (!AreCommPortsOpen())
                {
                    SetAutoStatus("AUTO ABORTADO: no se abrieron COM6, COM4 y COM8.", append: true);
                    MessageBox.Show(
                        "No se pudo abrir la comunicación con Arduino (COM6) y básculas (COM4 / COM8).\n" +
                        "El proceso automático se detuvo.",
                        "Falla COM — AUTO cancelado",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    return;
                }

                SetAutoStatus("Paso 2/8: Cargar datos A/B (button2)...", append: true);
                if (button2.Enabled) button2.PerformClick();
                await Task.Delay(STEP_DELAY, ct);

                var prod = NormalizeKey(GetProductoPrincipal());
                var btnAB = MapProductoPrincipalToButtonAB(prod);

                SetAutoStatus($"Paso 3/8: Seleccionando ciclo A/B por producto='{prod}'...", append: true);
                if (btnAB != null && btnAB.Enabled) btnAB.PerformClick();
                else SetAutoStatus("⚠ No se encontró botón A/B para ese producto (se continúa).", append: true);

                await Task.Delay(STEP_DELAY, ct);

                if (!AreCommPortsOpen())
                {
                    SetAutoStatus("AUTO ABORTADO: comunicación serial perdida antes de A/B.", append: true);
                    return;
                }

                SetAutoStatus("Paso 4/8: Aceptar A/B (button17) y esperar fin real...", append: true);
                if (button17.Enabled)
                {
                    _tcsCycleABDone = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

                    button17.PerformClick();

                    using (ct.Register(() => _tcsCycleABDone.TrySetCanceled()))
                        await _tcsCycleABDone.Task;

                    SetAutoStatus("Ciclo A/B finalizado ✅", append: true);
                }
                else
                {
                    SetAutoStatus("⚠ button17 no habilitado. AUTO abortado.", append: true);
                    return;
                }

                await Task.Delay(STEP_DELAY, ct);

                SetAutoStatus("Paso 4.5/8: Esperando confirmación para iniciar Parte C...", append: true);
                bool okConfirmC = false;
                try { okConfirmC = await WaitForConfirmCAsync(ct); }
                catch (OperationCanceledException) { throw; }
                catch { okConfirmC = false; }

                if (!okConfirmC)
                {
                    SetAutoStatus("AUTO detenido: no se confirmó Parte C.", append: true);
                    return;
                }

                SetAutoStatus("Confirmación Parte C OK ✅", append: true);
                await Task.Delay(STEP_DELAY, ct);

                SetAutoStatus("Paso 5/8: Recargar datos + almacenar objetivoC (button22)...", append: true);

                if (button2.Enabled) button2.PerformClick();
                await Task.Delay(STEP_DELAY, ct);

                if (button22.Enabled) button22.PerformClick();
                else SetAutoStatus("⚠ button22 no habilitado (objetivoC puede no actualizarse).", append: true);

                await Task.Delay(STEP_DELAY, ct);

                var noProd = NormalizeKey(GetNoProducto());
                var btnC = MapNoProductoToButtonC(noProd);

                SetAutoStatus($"Paso 6/8: Seleccionando ciclo C por NoProducto='{noProd}'...", append: true);
                if (btnC != null && btnC.Enabled) btnC.PerformClick();
                else
                {
                    SetAutoStatus("⚠ No se encontró botón C para ese No. Producto. AUTO abortado.", append: true);
                    return;
                }

                await Task.Delay(STEP_DELAY, ct);

                SetAutoStatus("Paso 7/8: Iniciando Parte C (button19) — timer visual + w inmediato...", append: true);
                if (button19.Enabled)
                {
                    _tcsCycleCDone = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

                    button19.PerformClick();

                    using (ct.Register(() => { try { _tcsCycleCDone.TrySetCanceled(); } catch { } }))
                        await _tcsCycleCDone.Task;

                    SetAutoStatus("Ciclo Parte C finalizado ✅", append: true);
                }
                else
                {
                    SetAutoStatus("⚠ button19 no habilitado. AUTO abortado.", append: true);
                    return;
                }

                await Task.Delay(STEP_DELAY, ct);

                SetAutoStatus("Paso 8/8: Finalizando (button21 -> 'p')...", append: true);
                if (button21.Enabled) button21.PerformClick();

                SetAutoStatus("AUTO TERMINADO ✅", append: true);
            }
            catch (OperationCanceledException)
            {
                SetAutoStatus("AUTO CANCELADO (CancelToken).", append: true);
            }
            catch
            {
                SetAutoStatus("AUTO ERROR (excepción).", append: true);
            }
            finally
            {
                _autoRunning = false;
                _tcsCycleABDone = null;
                _tcsCycleCDone = null;
            }
        }

        private string GetProductoPrincipal()
        {
            string v = "";
            try
            {
                v = GetValueByLabelAnywhere("Producto principal");
                if (string.IsNullOrWhiteSpace(v))
                    v = GetCell("B6");
            }
            catch { }

            if (string.IsNullOrWhiteSpace(v))
                v = textBox6?.Text ?? "";

            return (v ?? "").Trim();
        }

        private string GetNoProducto()
        {
            string v = "";
            try { v = GetCell("B9"); } catch { }

            if (string.IsNullOrWhiteSpace(v))
                v = textBox11?.Text ?? "";

            return (v ?? "").Trim();
        }

        private Button MapProductoPrincipalToButtonAB(string p)
        {
            p = p ?? "";

            if (p.Contains("GALVANOX II") && p.Contains("ZINC")) return button12;
            if (p.Contains("SUBALOX E AP") && p.Contains("MACRO")) return button13;
            if (p.Contains("MUNSELL")) return button15;
            if (p.Contains("ANSI 70")) return button10;
            if (p.Contains("ANSI 61")) return button14;
            if (p.Contains("SUBOX ET III") || p.Contains("COLTAR")) return button16;
            if (p.Contains("THERMOX E")) return button7;

            return null;
        }

        private Button MapNoProductoToButtonC(string noProductoNormalized)
        {
            string n = (noProductoNormalized ?? "").Replace(" ", "");

            if (n.Contains("MT-571") || n.Contains("MT571")) return button6;
            if (n.Contains("MT-170") || n.Contains("MT170")) return button8;
            if (n.Contains("MT-580") || n.Contains("MT580")) return button11;

            return null;
        }

        // =========================
        // CSV PARSER
        // =========================
        private List<List<string>> ParseCsv(string csv)
        {
            var rows = new List<List<string>>();
            var row = new List<string>();
            var sb = new StringBuilder();
            bool inQuotes = false;

            for (int i = 0; i < csv.Length; i++)
            {
                char ch = csv[i];

                if (inQuotes)
                {
                    if (ch == '"')
                    {
                        if (i + 1 < csv.Length && csv[i + 1] == '"')
                        {
                            sb.Append('"');
                            i++;
                        }
                        else inQuotes = false;
                    }
                    else sb.Append(ch);
                }
                else
                {
                    if (ch == '"') inQuotes = true;
                    else if (ch == ',')
                    {
                        row.Add(sb.ToString());
                        sb.Clear();
                    }
                    else if (ch == '\r') { }
                    else if (ch == '\n')
                    {
                        row.Add(sb.ToString());
                        sb.Clear();
                        rows.Add(row);
                        row = new List<string>();
                    }
                    else sb.Append(ch);
                }
            }

            row.Add(sb.ToString());
            rows.Add(row);

            return rows;
        }

        private string GetCell(string a1)
        {
            lock (_sheetLock)
            {
                if (_sheet == null) return "";

                a1 = (a1 ?? "").Trim().ToUpperInvariant();

                string colLetters = new string(a1.TakeWhile(char.IsLetter).ToArray());
                string rowDigits = new string(a1.SkipWhile(char.IsLetter).ToArray());

                if (!int.TryParse(rowDigits, out int row1)) return "";

                int col0 = ColLettersToIndex(colLetters);
                int row0 = row1 - 1;

                if (row0 < 0 || row0 >= _sheet.Count) return "";

                var row = _sheet[row0];
                if (row == null) return "";

                if (col0 < 0 || col0 >= row.Count) return "";

                return (row[col0] ?? "").Trim();
            }
        }

        private int ColLettersToIndex(string letters)
        {
            int sum = 0;
            foreach (char ch in letters)
            {
                if (ch < 'A' || ch > 'Z') return -1;
                sum = sum * 26 + (ch - 'A' + 1);
            }
            return sum - 1;
        }

        // ====== handlers vacíos (Designer) ======
        private void label8_Click(object sender, EventArgs e) { }
        private void checkedListBox1_SelectedIndexChanged(object sender, EventArgs e) { }
        private void checkBox3_CheckedChanged(object sender, EventArgs e) { }
        private void checkBox2_CheckedChanged(object sender, EventArgs e) { }
        private void textBox4_TextChanged(object sender, EventArgs e) { }
        private void checkBox4_CheckedChanged(object sender, EventArgs e) { }
        private void label9_Click(object sender, EventArgs e) { }
        private void textBox10_TextChanged(object sender, EventArgs e) { }
        private void textBox7_TextChanged(object sender, EventArgs e) { }
        private void textBox5_TextChanged(object sender, EventArgs e) { }
        private void textBox12_TextChanged(object sender, EventArgs e) { }
        private void label14_Click(object sender, EventArgs e) { }
        private void label11_Click(object sender, EventArgs e) { }
        private void pictureBox1_Click(object sender, EventArgs e) { }
        private void Form1_Load_1(object sender, EventArgs e) { }
        private void groupBox2_Enter(object sender, EventArgs e) { }

        // ============================================================
        // Monitor AUTO (debajo de los ciclos, sin tapar botones)
        // ============================================================
        private const int AutoStatusHeight = 95;

        private void CreateAutoStatusBoxIfNeeded()
        {
            try
            {
                if (_autoStatusBox != null) return;

                _autoStatusBox = new TextBox();
                _autoStatusBox.Name = "_autoStatusBox";
                _autoStatusBox.Multiline = true;
                _autoStatusBox.ReadOnly = true;
                _autoStatusBox.ScrollBars = ScrollBars.Vertical;
                _autoStatusBox.WordWrap = true;
                _autoStatusBox.Font = new Font("Consolas", 9f, FontStyle.Regular);
                _autoStatusBox.BackColor = Color.FromArgb(248, 248, 248);

                this.Controls.Add(_autoStatusBox);
                LayoutAutoStatusBox();
            }
            catch { }
        }

        private void LayoutAutoStatusBox()
        {
            try
            {
                if (_autoStatusBox == null || IsDisposed) return;
                const int margin = 12;
                _autoStatusBox.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
                _autoStatusBox.SetBounds(
                    margin,
                    ClientSize.Height - AutoStatusHeight - margin,
                    Math.Max(200, ClientSize.Width - margin * 2),
                    AutoStatusHeight);
            }
            catch { }
        }

        private void SetAutoStatus(string msg, bool append)
        {
            try
            {
                if (this.IsDisposed) return;
                if (_autoStatusBox == null) CreateAutoStatusBoxIfNeeded();

                string line = $"[{DateTime.Now:HH:mm:ss}] {msg}";

                if (this.InvokeRequired)
                {
                    this.BeginInvoke(new Action(() => WriteStatus(line, append)));
                }
                else
                {
                    WriteStatus(line, append);
                }
            }
            catch { }
        }

        private void WriteStatus(string line, bool append)
        {
            try
            {
                if (_autoStatusBox == null) return;
                if (append) _autoStatusBox.AppendText(line + Environment.NewLine);
                else _autoStatusBox.Text = line + Environment.NewLine;
            }
            catch { }
        }

        // ============================================================
        // FormConfirmC (embebida)
        // ============================================================
        private class FormConfirmC : Form
        {
            private readonly WinTimer _t = new WinTimer();
            private TimeSpan _remaining;
            private readonly Label _lbl;
            private readonly bool _showDonePopup;
            private readonly Action _onConfirm;
            private readonly Action _onCancel;

            public FormConfirmC(TimeSpan duration, bool showDonePopup, Action onConfirm, Action onCancel)
            {
                _remaining = duration;
                _showDonePopup = showDonePopup;
                _onConfirm = onConfirm;
                _onCancel = onCancel;

                Text = "Confirmación Parte C";
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false;
                MinimizeBox = false;
                ShowInTaskbar = false;
                TopMost = true;
                StartPosition = FormStartPosition.Manual;
                ClientSize = new Size(340, 170);

                var title = new Label
                {
                    Text = "Ciclo A/B terminado",
                    AutoSize = false,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Dock = DockStyle.Top,
                    Height = 35,
                    Font = new Font("Segoe UI", 12, FontStyle.Bold)
                };

                var msg = new Label
                {
                    Text = "Coloque el contenedor en báscula C (hasta 3 h)",
                    AutoSize = false,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Dock = DockStyle.Top,
                    Height = 28,
                    Font = new Font("Segoe UI", 10, FontStyle.Regular)
                };

                _lbl = new Label
                {
                    AutoSize = false,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Dock = DockStyle.Top,
                    Height = 45,
                    Font = new Font("Consolas", 24, FontStyle.Bold)
                };

                var panelBtns = new Panel { Dock = DockStyle.Fill };

                var btnOk = new Button { Text = "Contenedor listo", Width = 140, Height = 32, Left = 30, Top = 10 };
                btnOk.Click += (s, e) => { try { _onConfirm?.Invoke(); } catch { } Close(); };

                var btnCancel = new Button { Text = "Cancelar", Width = 120, Height = 32, Left = 190, Top = 10 };
                btnCancel.Click += (s, e) => { try { _onCancel?.Invoke(); } catch { } Close(); };

                panelBtns.Controls.Add(btnOk);
                panelBtns.Controls.Add(btnCancel);

                Controls.Add(panelBtns);
                Controls.Add(_lbl);
                Controls.Add(msg);
                Controls.Add(title);

                _t.Interval = 1000;
                _t.Tick += (s, e) =>
                {
                    _remaining = _remaining.Subtract(TimeSpan.FromSeconds(1));

                    if (_remaining <= TimeSpan.Zero)
                    {
                        _lbl.Text = "00:00";
                        _t.Stop();

                        // Tiempo agotado = mismo efecto que "Contenedor listo" (como en piso)
                        try { _onConfirm?.Invoke(); } catch { }

                        if (_showDonePopup)
                        {
                            MessageBox.Show("⏱ Tiempo agotado. Continuando con Parte C.", "Confirmación",
                                MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }

                        Close();
                        return;
                    }

                    _lbl.Text = $"{(int)_remaining.TotalMinutes:00}:{_remaining.Seconds:00}";
                };

                _lbl.Text = $"{(int)_remaining.TotalMinutes:00}:{_remaining.Seconds:00}";
                _t.Start();
            }

            protected override void OnFormClosed(FormClosedEventArgs e)
            {
                try { _t.Stop(); _t.Dispose(); } catch { }
                base.OnFormClosed(e);
            }
        }

        // ============================================================
        // FormMixC (embebida)
        // ============================================================
        private class FormMixC : Form
        {
            private readonly WinTimer _t = new WinTimer();
            private TimeSpan _remaining;
            private readonly Label _lbl;
            private readonly bool _showDonePopup;

            public FormMixC(TimeSpan duration, bool showDonePopup)
            {
                _remaining = duration;
                _showDonePopup = showDonePopup;

                Text = "Mezcla Parte C";
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false;
                MinimizeBox = false;
                ShowInTaskbar = false;
                TopMost = true;
                StartPosition = FormStartPosition.Manual;
                ClientSize = new Size(260, 120);

                var title = new Label
                {
                    Text = "Mezcla Parte C",
                    AutoSize = false,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Dock = DockStyle.Top,
                    Height = 35,
                    Font = new Font("Segoe UI", 12, FontStyle.Bold)
                };

                _lbl = new Label
                {
                    AutoSize = false,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Dock = DockStyle.Fill,
                    Font = new Font("Consolas", 24, FontStyle.Bold)
                };

                Controls.Add(_lbl);
                Controls.Add(title);

                _t.Interval = 1000;
                _t.Tick += (s, e) =>
                {
                    _remaining = _remaining.Subtract(TimeSpan.FromSeconds(1));

                    if (_remaining <= TimeSpan.Zero)
                    {
                        _lbl.Text = "00:00";
                        _t.Stop();

                        if (_showDonePopup)
                        {
                            MessageBox.Show("⏱ Mezcla Parte C finalizada.", "Proceso terminado",
                                MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }

                        Close();
                        return;
                    }

                    _lbl.Text = $"{(int)_remaining.TotalMinutes:00}:{_remaining.Seconds:00}";
                };

                _lbl.Text = $"{(int)_remaining.TotalMinutes:00}:{_remaining.Seconds:00}";
                _t.Start();
            }

            protected override void OnFormClosed(FormClosedEventArgs e)
            {
                try { _t.Stop(); _t.Dispose(); } catch { }
                base.OnFormClosed(e);
            }
        }
    }
}
