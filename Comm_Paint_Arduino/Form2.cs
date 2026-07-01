using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.IO.Ports;
using System.Windows.Forms;

namespace Comm_Paint_Arduino
{
    public partial class Form2 : Form
    {
        public string PuertoSeleccionado { get; private set; }
        public SerialPort Serial { get; private set; }



        public Form2()
        {
            InitializeComponent();
        }

        private void Form2_Load(object sender, EventArgs e)
        {
            // Opcional: auto detectar puertos disponibles
            // comboBoxPuertos.Items.AddRange(SerialPort.GetPortNames());

            comboBox1.Items.Add("COM1");
            comboBox1.Items.Add("COM2");
            comboBox1.Items.Add("COM3");
            comboBox1.Items.Add("COM4");
            comboBox1.Items.Add("COM5");
            comboBox1.Items.Add("COM6");
            comboBox1.Items.Add("COM7");
            comboBox1.SelectedIndex = 0;

            comboBox2.Items.Add("COM1");
            comboBox2.Items.Add("COM2");
            comboBox2.Items.Add("COM3");
            comboBox2.Items.Add("COM4");
            comboBox1.Items.Add("COM5");
            comboBox1.Items.Add("COM6");
            comboBox1.Items.Add("COM7");
            comboBox2.SelectedIndex = 0;
        }

        private void button1_Click(object sender, EventArgs e)
        {

            PuertoSeleccionado = comboBox1.SelectedItem.ToString();

            try
            {
                Serial = new SerialPort(PuertoSeleccionado, 9600);
                Serial.Open();

                MessageBox.Show($"Conectado a {PuertoSeleccionado}", "Conectado", MessageBoxButtons.OK, MessageBoxIcon.Information);
                this.DialogResult = DialogResult.OK;
                this.Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error al conectar:\n{ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void button2_Click(object sender, EventArgs e)
        {

            PuertoSeleccionado = comboBox2.SelectedItem.ToString();

            try
            {
                Serial = new SerialPort(PuertoSeleccionado, 9600);
                Serial.Open();

                MessageBox.Show($"Conectado a {PuertoSeleccionado}", "Conectado", MessageBoxButtons.OK, MessageBoxIcon.Information);
                this.DialogResult = DialogResult.OK;
                this.Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error al conectar:\n{ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void button3_Click(object sender, EventArgs e)
        {
            if (Serial !=null)
            {
                try
                {
                    if(Serial !=null && Serial.IsOpen && Serial.PortName == PuertoSeleccionado)
                    {
                        Serial.Close();
                        MessageBox.Show("Puerto cerrado correctamente", "Desconectado", MessageBoxButtons.OK);
                    }
                    else
                    {
                        MessageBox.Show("El puerto ya está cerrado.", "Info", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }

                catch (Exception ex)
                {

                    MessageBox.Show($"Error al cerrar el puerto:\n{ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }

            }
            else
            {
                MessageBox.Show("No hay ningún puerto activo.", "Info", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
    
        }

        private void button4_Click(object sender, EventArgs e)
        {
            if (Serial.PortName == comboBox2.Text)
            {
                Serial.Close();
                MessageBox.Show($"Puerto{PuertoSeleccionado}", "Desconectado", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

    }
}
