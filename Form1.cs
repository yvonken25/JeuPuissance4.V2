using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace JeuPuissance4
{
    public partial class Form1 : Form
    {
        int joueurActuel = 1; // 1 = Rouge, 2 = Jaune
        int[] colCount = new int[7];
        int moveCounter = 0;
        bool gameEnded = false;
        bool redStarts = false;
        int scoreRed = 0, scoreYellow = 0;

        List<(int col, int lig)> moves = new List<(int col, int lig)>();
        List<(int col, int lig)> redo = new List<(int col, int lig)>();

        int[,] grille = new int[7, 6];
        CaseP4[,] casesVisuelles = new CaseP4[7, 6];

        HowToPlay how;

        // --- Mode multijoueur en ligne (connexion == null : mode solo, jeu inchangé) ---
        Connexion? connexion;
        int monJoueur = 0;          // 1 = Rouge (hôte), 2 = Jaune (invité)
        bool deconnecte = false;
        int survolLocal = -1;       // colonne que je survole (-1 = aucune)
        int survolAdverse = -1;     // colonne survolée par l'adversaire (reçue en UDP)
        bool enLigne => connexion != null;

        private string ToBgr(Color c) => $"{c.B:X2}{c.G:X2}{c.R:X2}";

        [DllImport("DwmApi")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, int[] attrValue, int attrSize);

        const int DWWMA_CAPTION_COLOR = 35;
        void CustomWindow(Color captionColor, IntPtr handle)
        {
            try
            {
                int[] caption = new int[] { int.Parse(ToBgr(captionColor), System.Globalization.NumberStyles.HexNumber) };
                DwmSetWindowAttribute(handle, DWWMA_CAPTION_COLOR, caption, 4);
            }
            catch { }
        }


        public Form1() : this(null) { }

        public Form1(Connexion? connexion)
        {
            InitializeComponent();

            for (int col = 0; col < 7; col++)
            {
                for (int lig = 0; lig < 6; lig++)
                {
                    // On récupère le contrôle situé à cette position dans le TableLayoutPanel
                    CaseP4 c = (CaseP4)tableLayoutPanel1.GetControlFromPosition(col, lig);
                    casesVisuelles[col, lig] = c;

                    // On abonne toutes les cases au même événement
                    c.Click += GererClic;
                }
            }

            if (connexion != null)
            {
                this.connexion = connexion;
                monJoueur = connexion.EstHote ? 1 : 2;
                Text = $"Puissance 4 - En ligne ({(monJoueur == 1 ? "Rouge" : "Jaune")})";
                connexion.MessageRecu += OnMessageRecu;
                connexion.Deconnecte += OnDeconnecte;
                connexion.SurvolRecu += OnSurvolRecu;

                // Survol de la souris : jeton fantôme + envoi à l'adversaire
                foreach (CaseP4 caseVis in casesVisuelles)
                    caseVis.MouseEnter += CaseSurvolee;
                tableLayoutPanel1.MouseLeave += (s, e) => DefinirSurvolLocal(-1);
            }

            UpdateStatus();
        }

        // La lecture réseau démarre une fois la fenêtre affichée (le handle existe : BeginInvoke possible)
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            connexion?.Demarrer();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            connexion?.Dispose();
        }


        private void ChangeTurn()
        {
            joueurActuel = (joueurActuel == 1) ? 2 : 1;
            UpdateStatus();
        }




        private void GererClic(object sender, EventArgs e)
        {

            if (gameEnded) return;


            if (enLigne && joueurActuel != monJoueur) return; // ce n'est pas votre tour

            CaseP4 caseCliquee = (CaseP4)sender;
            int col = tableLayoutPanel1.GetColumn(caseCliquee);
            JouerColonne(col);
        }

        private void JouerColonne(int col, bool local = true)
        {
            if (gameEnded) return;
            if (colCount[col] >= 6) return;

            for (int lig = 5; lig >= 0; lig--)
            {
                if (grille[col, lig] == 0)
                {
                    grille[col, lig] = joueurActuel;
                    casesVisuelles[col, lig].Etat = joueurActuel;
                    colCount[col]++;
                    moves.Add((col, lig));
                    redo.Clear();
                    moveCounter++;

                    // En ligne : on prévient l'adversaire tout de suite (avant l'éventuelle boîte de dialogue de fin)
                    if (enLigne && local)
                    {
                        connexion!.Envoyer($"MOVE {col}");
                        survolLocal = -1;
                        connexion.EnvoyerSurvol(-1);
                    }

                    CheckForWinner(col, lig);
                    ChangeTurn();
                    return;
                }
            }
        }




        private void UpdateStatus()
        {
            // Tour
            if (joueurActuel == 1)
            {
                lbTurn.Text = "Tour : ROUGE";
                lbTurn.ForeColor = Color.Crimson;
            }
            else
            {
                lbTurn.Text = "Tour : JAUNE";
                lbTurn.ForeColor = Color.Goldenrod;
            }

            // Dernier coup
            if (moves.Count > 0)
            {
                var last = moves.Last();
                lblLastMove.Text = $"Dernier coup : C{last.col + 1} L{last.lig + 1}";
            }
            else
            {
                lblLastMove.Text = "Dernier coup : N/A";
            }

            if (enLigne)
            {
                AfficherTourEnLigne();
                lblLastMove.Text += $" (coup {moveCounter})";
                MajFantomes();
            }
            else
            {
                lbTurn.Text = $"Coup : {moveCounter}";
            }
            lblRed.Text = $"RED : {scoreRed}";
            lblYellow.Text = $"YELLOW : {scoreYellow}";
        }





        private void tableLayoutPanel1_Paint(object sender, PaintEventArgs e)
        {

        }

        private void btnHow_Click(object sender, EventArgs e)
        {
            if (how == null)
            {
                HowToPlay h = new HowToPlay();
                h.Location = this.Location;
                h.Size = this.Size;
                h.Show();
                how = h;
            }
            else
            {
                how.Location = this.Location;
                how.Size = this.Size;
                how.Show();
            }
        }

        private void btnRestart_Click(object sender, EventArgs e)
        {
            if (enLigne)
            {
                if (deconnecte)
                {
                    MessageBox.Show(this, "Vous n'êtes plus connecté à l'adversaire. Fermez cette fenêtre pour revenir à l'accueil.",
                        "Connexion perdue", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                if (!gameEnded && moveCounter > 0 &&
                    MessageBox.Show(this, "La partie est en cours. Recommencer aussi chez l'adversaire ?", "Rejouer",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;

                NouvellePartie(null);
                connexion!.Envoyer($"RESTART {joueurActuel}");
                return;
            }

            NouvellePartie(null);
        }

        // joueurImpose : en ligne, le joueur qui a cliqué sur « Rejouer » décide qui commence
        private void NouvellePartie(int? joueurImpose)
        {
            for (int col = 0; col < 7; col++)
                for (int lig = 0; lig < 6; lig++)
                {
                    grille[col, lig] = 0;
                    casesVisuelles[col, lig].Etat = 0;
                }

            for (int i = 0; i < 7; i++) colCount[i] = 0;
            moveCounter = 0;
            gameEnded = false;
            moves.Clear();
            redo.Clear();
            survolLocal = -1;
            survolAdverse = -1;
            connexion?.EnvoyerSurvol(-1);

            if (joueurImpose.HasValue)
            {
                joueurActuel = joueurImpose.Value;
                redStarts = (joueurActuel == 2);
            }
            else if (!redStarts)
            {
                joueurActuel = 2;
                redStarts = true;
            }
            else
            {
                joueurActuel = 1;
                redStarts = false;
            }

            UpdateStatus();
        }


        private void CheckForWinner(int lastCol, int lastLig)
        {
            int j = joueurActuel;

            bool victoire =
                CheckDir(j, lastCol, lastLig, 1, 0) ||  // horizontal
                CheckDir(j, lastCol, lastLig, 0, 1) ||  // vertical
                CheckDir(j, lastCol, lastLig, 1, 1) ||  // diag droite
                CheckDir(j, lastCol, lastLig, 1, -1);   // diag gauche

            if (victoire)
            {
                gameEnded = true;
                string nom = (j == 1) ? "Rouge" : "Jaune";
                MessageBoxIcon icon = (j == 1) ? MessageBoxIcon.Error : MessageBoxIcon.Warning;

                if (j == 1) scoreRed++;
                else scoreYellow++;

                UpdateStatus();

                if (enLigne)
                {
                    string texte = (j == monJoueur)
                        ? "Vous avez gagné la partie !!!"
                        : $"{nom} a gagné la partie, vous avez perdu.";
                    AfficherFinEnLigne(texte, $"{nom} gagne", icon);
                    return;
                }

                DialogResult result = MessageBox.Show(
                    $"{nom} a gagné la partie !!!\nCommencer une nouvelle partie ?",
                    $"{nom} gagne",
                    MessageBoxButtons.YesNo,
                    icon);

                if (result == DialogResult.Yes)
                    btnRestart_Click(null, null);

                return;
            }

            if (moveCounter == 42)
            {
                gameEnded = true;

                if (enLigne)
                {
                    AfficherFinEnLigne("Match nul !!!", "Nul", MessageBoxIcon.Information);
                    return;
                }

                DialogResult result = MessageBox.Show(
                    "Match nul !!!\nCommencer une nouvelle partie ?",
                    "Nul",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information);

                if (result == DialogResult.Yes)
                    btnRestart_Click(null, null);
            }
        }


        private bool CheckDir(int joueur, int col, int lig, int dc, int dl)
        {
            int count = 1;
            count += CountInDirection(joueur, col, lig, dc, dl);
            count += CountInDirection(joueur, col, lig, -dc, -dl);
            return count >= 4;
        }


        private int CountInDirection(int joueur, int col, int lig, int dc, int dl)
        {
            int count = 0;
            int c = col + dc, l = lig + dl;
            while (c >= 0 && c < 7 && l >= 0 && l < 6 && grille[c, l] == joueur)
            {
                count++;
                c += dc;
                l += dl;
            }
            return count;
        }


        // ===================== Mode multijoueur en ligne =====================

        private void AfficherTourEnLigne()
        {
            if (deconnecte)
            {
                lbTurn.Text = "Adversaire déconnecté";
                lbTurn.ForeColor = Color.Crimson;
            }
            else if (gameEnded)
            {
                lbTurn.Text = "Partie terminée";
                lbTurn.ForeColor = Color.Black;
            }
            else if (joueurActuel == monJoueur)
            {
                lbTurn.Text = "À vous de jouer";
                lbTurn.ForeColor = Color.ForestGreen;
            }
            else
            {
                lbTurn.Text = "Tour de l'adversaire";
                lbTurn.ForeColor = Color.Gray;
            }
        }

        // Affichée après le retour de JouerColonne (BeginInvoke) : le traitement du coup n'est pas bloqué
        private void AfficherFinEnLigne(string texte, string titre, MessageBoxIcon icon)
        {
            BeginInvoke(new Action(() =>
                MessageBox.Show(this, texte + "\nCliquez sur « Rejouer » pour recommencer.", titre,
                    MessageBoxButtons.OK, icon)));
        }

        // Appelé depuis le thread de lecture réseau : on repasse sur le thread de l'interface
        private void OnMessageRecu(string message)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(new Action(() => TraiterMessage(message))); }
            catch (InvalidOperationException) { } // fenêtre fermée entre-temps
        }

        private void TraiterMessage(string message)
        {
            if (IsDisposed) return;
            string[] parties = message.Split(' ');

            switch (parties[0])
            {
                case "MOVE":
                    // On n'accepte un coup que si c'est bien le tour de l'adversaire
                    if (parties.Length == 2 && int.TryParse(parties[1], out int col)
                        && col >= 0 && col < 7 && !gameEnded && joueurActuel != monJoueur)
                    {
                        survolAdverse = -1;
                        JouerColonne(col, false);
                    }
                    break;

                case "RESTART":
                    if (parties.Length == 2 && int.TryParse(parties[1], out int premier)
                        && (premier == 1 || premier == 2))
                    {
                        NouvellePartie(premier);
                    }
                    break;
            }
        }

        // ---- Survol en direct (UDP) ----

        private void CaseSurvolee(object? sender, EventArgs e)
        {
            if (sender is CaseP4 cv) DefinirSurvolLocal(tableLayoutPanel1.GetColumn(cv));
        }

        private void DefinirSurvolLocal(int col)
        {
            if (!enLigne || deconnecte) return;
            if (joueurActuel != monJoueur || gameEnded) col = -1; // on ne montre un survol que pendant son tour
            if (col == survolLocal) return;

            survolLocal = col;
            connexion!.EnvoyerSurvol(col);
            MajFantomes();
        }

        // Thread UDP : on repasse sur le thread de l'interface
        private void OnSurvolRecu(int col)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed) return;
                    survolAdverse = col;
                    MajFantomes();
                }));
            }
            catch (InvalidOperationException) { }
        }

        // Un seul jeton fantôme à la fois : celui du joueur dont c'est le tour, là où le jeton tomberait
        private void MajFantomes()
        {
            for (int c = 0; c < 7; c++)
                for (int l = 0; l < 6; l++)
                    casesVisuelles[c, l].Fantome = 0;

            if (!enLigne || gameEnded || deconnecte) return;

            int col = (joueurActuel == monJoueur) ? survolLocal : survolAdverse;
            if (col < 0 || col > 6 || colCount[col] >= 6) return;

            casesVisuelles[col, 5 - colCount[col]].Fantome = joueurActuel;
        }

        private void OnDeconnecte()
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed || deconnecte) return;
                    deconnecte = true;
                    gameEnded = true; // bloque les clics
                    AfficherTourEnLigne();
                    MajFantomes();
                    MessageBox.Show(this, "L'adversaire s'est déconnecté.", "Connexion perdue",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }));
            }
            catch (InvalidOperationException) { }
        }




    }
}