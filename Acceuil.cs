using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace JeuPuissance4
{
    public partial class Acceuil : Form
    {
        public Acceuil()
        {
            InitializeComponent();
        }

        private void bJouer_Click(object sender, EventArgs e)
        {
            Form1 f = new Form1();
            f.Show();
        }

        private void bMulti_Click(object sender, EventArgs e)
        {
            using (FormConnexion dlg = new FormConnexion())
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.Resultat != null)
                {
                    Form1 f = new Form1(dlg.Resultat);
                    f.Show();
                }
            }
        }
    }
}