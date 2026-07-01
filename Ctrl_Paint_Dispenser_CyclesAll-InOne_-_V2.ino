char datoEnt;
bool procesoA = false, procesoB = false, procesoC = false;
bool ingresoProc = true;
bool ingProC = true;
bool procDispensado = false;
bool induccion = false;
int AReady = 2, BReady = 3, CReady = 4, Estop = 5;
int salida_uno, ot_inicial;
int paso = 0, paso_uno = 0, paso_tres = 0;

unsigned long prevMillisD = 0;
unsigned long curMillisD = 0;
const long interD = 250;

unsigned long prevInd = 0;
unsigned long curInd = 0;
const long interInd = 150;

// Duracion de todos los pulsos digitales hacia el PLC (Point I/O)
const unsigned long PULSO_PLC_MS = 500;

// Lotes AB terminados (por peso) que aun no completan su C
const int MAX_PENDIENTES_C = 10;
int pendientesC = 0;

// Estado AB independiente de C
bool abEnCurso = false;
bool loteABCerrado = false;
bool esperandoAReady = false;
bool esperandoBReady = false;
bool latchAReady = false;
bool latchBReady = false;

// Estado C
bool esperandoCReady = false;
bool latchCReady = false;

int prevEstop = LOW;

void selPint(int conteo, int comparar);
void selCyc_C(int cnt, int cmp);
void procOK();
void CyC_OK();
void actValv(int pinEntrada);
void cerrarValv(int pinEntrada);
void cancel_proAB(int pinAB_canc);
void cancel_proC(int pinC_canc);
void cambiar_Cpulsado(int cpulso);
void iniciarLoteAB();
void limpiarRestosAB();
bool escalaEnUsoAB();
void procesarSenalesPLC();
void procesarSerialDosificacion();
void marcarLotePendienteC();
void emergenciaBasculas();

bool escalaEnUsoAB()
{
  return abEnCurso;
}

void limpiarRestosAB()
{
  esperandoAReady = false;
  esperandoBReady = false;
  latchAReady = false;
  latchBReady = false;
  paso = 0;
  paso_uno = 0;
}

void iniciarLoteAB()
{
  abEnCurso = true;
  loteABCerrado = false;
  procesoA = true;
  procesoB = false;
  paso = 0;
  paso_uno = 0;
  limpiarRestosAB();
}

void marcarLotePendienteC()
{
  if (loteABCerrado) return;

  if (pendientesC < MAX_PENDIENTES_C)
  {
    pendientesC++;
  }

  loteABCerrado = true;
  abEnCurso = false;
  ingresoProc = true;
}

// Parada de emergencia: cierre de valvulas + cancelacion AB/C (desde EXE al fallar COM basculas)
void emergenciaBasculas()
{
  cerrarValv(8);
  cerrarValv(10);
  cerrarValv(13);

  cancel_proAB(19);
  cancel_proC(20);

  pendientesC = 0;
  loteABCerrado = false;
  abEnCurso = false;
  limpiarRestosAB();

  esperandoCReady = false;
  latchCReady = false;

  Serial.flush();
}

void setup()
{
  for (salida_uno = 7; salida_uno <= 20; salida_uno++)
  {
    pinMode(salida_uno, OUTPUT);
  }

  for (ot_inicial = 7; ot_inicial <= 20; ot_inicial++)
  {
    digitalWrite(ot_inicial, LOW);
  }

  pinMode(AReady, INPUT);
  pinMode(BReady, INPUT);
  pinMode(CReady, INPUT);
  pinMode(Estop, INPUT);

  Serial.begin(115200);
}

void loop()
{
  curMillisD = millis();
  curInd = millis();

  if (curMillisD - prevMillisD >= interD)
  {
    prevMillisD = curMillisD;
    procDispensado = (procDispensado == false);
  }
  else
  {
    procDispensado = false;
  }

  if (curInd - prevInd >= interInd)
  {
    prevInd = curInd;
    induccion = (induccion == false);
  }
  else
  {
    induccion = false;
  }

  if (procDispensado)
  {
    if (Serial.available() > 0)
    {
      datoEnt = Serial.read();

      switch (datoEnt)
      {
        case 'a': selPint(0, 1); break;
        case 'b': selPint(0, 2); break;
        case 'c': selPint(0, 3); break;
        case 'd': selPint(0, 4); break;
        case 'e': selPint(0, 5); break;
        case 'f': selPint(0, 6); break;
        case 'g': selPint(0, 7); break;

        case 'x': selCyc_C(0, 1); break;
        case 'y': selCyc_C(0, 2); break;
        case 'z': selCyc_C(0, 3); break;
        case 'j': selCyc_C(0, 4); break;

        case 'w':
          delay(50);
          if (ingProC && !procesoC && pendientesC > 0 && !abEnCurso)
          {
            procesoC = true;
            paso_tres = 0;
            esperandoCReady = false;
            latchCReady = false;
            CyC_OK();
          }
          break;

        case 's':
          delay(50);
          if (procesoA || procesoB || esperandoAReady || esperandoBReady) break;
          if (abEnCurso && !procesoA && !procesoB && !esperandoAReady && !esperandoBReady)
          {
            abEnCurso = false;
          }
          iniciarLoteAB();
          if (ingresoProc)
          {
            procOK();
          }
          break;

        case 'p': cambiar_Cpulsado(18); break;
        case 'k': cancel_proAB(19); break;
        case 'h': cancel_proC(20); break;
        case '!':
          emergenciaBasculas();
          break;

        case '4':
          actValv(7);
          if (procesoA) paso++;
          break;

        case '5':
          cerrarValv(8);
          if (abEnCurso)
          {
            procesoA = false;
            paso = 0;
            esperandoAReady = true;
            latchAReady = false;
          }
          break;

        case '6':
          actValv(9);
          if (procesoB) paso_uno++;
          break;

        case '7':
          cerrarValv(10);
          if (abEnCurso)
          {
            procesoB = false;
            paso_uno = 0;
            esperandoBReady = true;
            latchBReady = false;
            marcarLotePendienteC();
          }
          break;

        case '9':
          actValv(12);
          if (procesoC && !abEnCurso) paso_tres++;
          break;

        case 'A':
          cerrarValv(13);
          if (procesoC && !abEnCurso)
          {
            procesoC = false;
            paso_tres = 0;
            esperandoCReady = true;
            latchCReady = false;
          }
          break;
      }
    }

    procesarSenalesPLC();
    procesarSerialDosificacion();
  }
}

void procesarSenalesPLC()
{
  if (abEnCurso && esperandoAReady && !procesoB && digitalRead(AReady) == HIGH && !latchAReady)
  {
    delay(50);
    procesoB = true;
    paso_uno = 0;
    latchAReady = true;
    esperandoAReady = false;
  }

  if (esperandoBReady && digitalRead(BReady) == HIGH && !latchBReady)
  {
    delay(50);
    latchBReady = true;
    esperandoBReady = false;
  }

  // Fin de ciclo C en PLC
  if (!procesoC && esperandoCReady && digitalRead(CReady) == HIGH && !latchCReady)
  {
    delay(50);
    latchCReady = true;
    ingProC = true;
    esperandoCReady = false;

    if (pendientesC > 0)
    {
      pendientesC--;
    }
  }

  int actE = digitalRead(Estop);
  if (actE == HIGH && prevEstop == LOW)
  {
    ingProC = true;
    ingresoProc = true;
    procesoA = false;
    procesoB = false;
    procesoC = false;

    paso = 0;
    paso_uno = 0;
    paso_tres = 0;

    abEnCurso = false;
    loteABCerrado = false;
    limpiarRestosAB();

    esperandoCReady = false;
    latchCReady = false;
    pendientesC = 0;

    Serial.flush();
  }
  prevEstop = actE;
}

void procesarSerialDosificacion()
{
  if (escalaEnUsoAB())
  {
    if (procesoA)
    {
      switch (paso)
      {
        case 0: Serial.write('A'); break;
        case 1: Serial.write('B'); break;
      }
    }
    else if (procesoB)
    {
      switch (paso_uno)
      {
        case 0: Serial.write('C'); break;
        case 1: Serial.write('D'); break;
      }
    }
    return;
  }

  if (procesoC)
  {
    switch (paso_tres)
    {
      case 0: Serial.write('F'); break;
      case 1: Serial.write('G'); break;
    }
  }
}

void selPint(int conteo, int comparar)
{
  ingresoProc = true;

  for (conteo; conteo < comparar; conteo++)
  {
    digitalWrite(14, HIGH);
    delay(PULSO_PLC_MS);
    digitalWrite(14, LOW);
    delay(PULSO_PLC_MS);
  }
}

void selCyc_C(int cnt, int cmp)
{
  ingProC = true;

  for (cnt; cnt < cmp; cnt++)
  {
    digitalWrite(16, HIGH);
    delay(PULSO_PLC_MS);
    digitalWrite(16, LOW);
    delay(PULSO_PLC_MS);
  }
}

void procOK()
{
  ingresoProc = false;
  digitalWrite(15, HIGH);
  delay(PULSO_PLC_MS);
  digitalWrite(15, LOW);
}

void CyC_OK()
{
  ingProC = false;
  digitalWrite(17, HIGH);
  delay(PULSO_PLC_MS);
  digitalWrite(17, LOW);
}

void actValv(int pinEntrada)
{
  digitalWrite(pinEntrada, HIGH);
  delay(PULSO_PLC_MS);
  digitalWrite(pinEntrada, LOW);
}

void cerrarValv(int pinEntrada)
{
  actValv(pinEntrada);
}

void cancel_proAB(int pinAB_canc)
{
  digitalWrite(pinAB_canc, HIGH);
  delay(PULSO_PLC_MS);
  digitalWrite(pinAB_canc, LOW);

  ingresoProc = true;
  procesoA = false;
  procesoB = false;
  abEnCurso = false;
  loteABCerrado = false;
  limpiarRestosAB();

  Serial.flush();
}

void cancel_proC(int pinC_canc)
{
  digitalWrite(pinC_canc, HIGH);
  delay(PULSO_PLC_MS);
  digitalWrite(pinC_canc, LOW);

  ingProC = true;
  procesoC = false;
  paso_tres = 0;
  esperandoCReady = false;
  latchCReady = false;

  Serial.flush();
}

void cambiar_Cpulsado(int cpulso)
{
  digitalWrite(cpulso, HIGH);
  delay(PULSO_PLC_MS);
  digitalWrite(cpulso, LOW);
}
