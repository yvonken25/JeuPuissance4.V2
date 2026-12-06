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
        SauvegardeP4? chargementEnAttente; // en ligne : partie proposée à l'adversaire, en attente de sa réponse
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
            if (chargementEnAttente != null) return;          // en attente de la réponse de l'adversaire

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
                if (chargementEnAttente != null) return; // une demande de chargement attend la réponse de l'adversaire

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


        // ===================== Sauvegarde / chargement =====================

        private void btnSauvegarder_Click(object sender, EventArgs e) => SauvegarderPartie();

        private void btnCharger_Click(object sender, EventArgs e) => ChargerPartie();

        // Raccourcis clavier : Ctrl+S (sauvegarder) et Ctrl+O (charger)
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.S)) { SauvegarderPartie(); return true; }
            if (keyData == (Keys.Control | Keys.O)) { ChargerPartie(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void SauvegarderPartie()
        {
            if (moves.Count == 0)
            {
                MessageBox.Show(this, "Aucun coup n'a encore été joué : il n'y a rien à sauvegarder.",
                    "Sauvegarder", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var dlg = new SaveFileDialog())
            {
                dlg.Title = "Sauvegarder la partie";
                dlg.Filter = "Partie de Puissance 4 (*.p4)|*.p4";
                dlg.DefaultExt = "p4";
                dlg.AddExtension = true;
                dlg.FileName = $"partie_{DateTime.Now:yyyy-MM-dd_HH-mm}";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;

                // L'état est lu après la fermeture de la boîte (en ligne, un coup a pu arriver entre-temps)
                int n = moves.Count;
                var s = new SauvegardeP4
                {
                    Coups = moves.Select(m => m.col).ToArray(),
                    PremierJoueur = (n % 2 == 0) ? joueurActuel : 3 - joueurActuel,
                    RedStarts = redStarts,
                    ScoreRouge = scoreRed,
                    ScoreJaune = scoreYellow
                };

                try
                {
                    s.Ecrire(dlg.FileName);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    MessageBox.Show(this, "Impossible d'écrire le fichier :\n" + ex.Message,
                        "Sauvegarder", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void ChargerPartie()
        {
            if (enLigne)
            {
                if (deconnecte)
                {
                    MessageBox.Show(this, "Vous n'êtes plus connecté à l'adversaire.",
                        "Charger", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                if (chargementEnAttente != null)
                {
                    MessageBox.Show(this, "Une demande de chargement attend déjà la réponse de l'adversaire.",
                        "Charger", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
            }

            if (moves.Count > 0 && !gameEnded &&
                MessageBox.Show(this,
                    enLigne ? "Une partie est en cours. Proposer à l'adversaire de la remplacer par une partie sauvegardée ?"
                            : "Une partie est en cours. La remplacer par la partie sauvegardée ?",
                    "Charger", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "Charger une partie";
                dlg.Filter = "Partie de Puissance 4 (*.p4)|*.p4";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;

                SauvegardeP4? s;
                try
                {
                    s = SauvegardeP4.Lire(dlg.FileName);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Text.Json.JsonException)
                {
                    MessageBox.Show(this, "Impossible de lire ce fichier :\n" + ex.Message,
                        "Charger", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                if (s == null || !s.Rejouer(out _, out _, out _, out _))
                {
                    MessageBox.Show(this, "Ce fichier n'est pas une sauvegarde valide (ou il est corrompu).",
                        "Charger", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                if (enLigne)
                {
                    // L'adversaire doit accepter : chez nous, la partie n'est remplacée qu'à sa réponse (LOADOK)
                    chargementEnAttente = s;
                    connexion!.Envoyer("LOADREQ " + s.VersTexte());
                    survolLocal = -1;
                    connexion.EnvoyerSurvol(-1);
                    AfficherTourEnLigne();
                    MajFantomes();
                    return;
                }

                AppliquerSauvegarde(s);
            }
        }

        // Le fichier est d'abord vérifié en entier (Rejouer) : la partie en cours n'est touchée que s'il est valide
        private bool AppliquerSauvegarde(SauvegardeP4 s)
        {
            if (!s.Rejouer(out int[,] g, out int[] cc, out var coups, out bool victoire)) return false;

            for (int c = 0; c < 7; c++)
            {
                colCount[c] = cc[c];
                for (int l = 0; l < 6; l++)
                {
                    grille[c, l] = g[c, l];
                    casesVisuelles[c, l].Etat = g[c, l];
                }
            }

            int n = coups.Count;
            moves = coups;
            redo.Clear();
            moveCounter = n;
            gameEnded = victoire || n == 42;
            redStarts = s.RedStarts;
            scoreRed = s.ScoreRouge;
            scoreYellow = s.ScoreJaune;
            joueurActuel = (n % 2 == 0) ? s.PremierJoueur : 3 - s.PremierJoueur;

            // En ligne : plus de survol en cours sur l'ancienne position
            survolLocal = -1;
            survolAdverse = -1;
            connexion?.EnvoyerSurvol(-1);

            UpdateStatus();
            return true;
        }

        // ===================== Mode multijoueur en ligne =====================

        private void AfficherTourEnLigne()
        {
            if (deconnecte)
            {
                lbTurn.Text = "Adversaire déconnecté";
                lbTurn.ForeColor = Color.Crimson;
            }
            else if (chargementEnAttente != null)
            {
                lbTurn.Text = "Attente de l'adversaire...";
                lbTurn.ForeColor = Color.DarkOrange;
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

                case "LOADREQ":
                    RecevoirDemandeChargement(parties);
                    break;

                case "LOADOK":
                    // L'adversaire a accepté : on applique la partie qu'on lui avait proposée
                    if (chargementEnAttente != null)
                    {
                        SauvegardeP4 acceptee = chargementEnAttente;
                        chargementEnAttente = null;
                        AppliquerSauvegarde(acceptee);
                    }
                    break;

                case "LOADNO":
                    if (chargementEnAttente != null)
                    {
                        chargementEnAttente = null;
                        UpdateStatus();
                        MessageBox.Show(this, "L'adversaire a refusé de charger cette partie (ou est occupé).",
                            "Charger", MessageBoxButtons.OK, MessageBoxIcon.Information);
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

        // ---- Reprise d'une partie sauvegardée, à deux ----

        // L'adversaire propose une position : on la vérifie entièrement, puis on demande l'accord du joueur
        private void RecevoirDemandeChargement(string[] parties)
        {
            SauvegardeP4? s = SauvegardeP4.DepuisTexte(parties, 1);
            if (s == null || chargementEnAttente != null || deconnecte
                || !s.Rejouer(out _, out _, out _, out _))
            {
                connexion!.Envoyer("LOADNO"); // position invalide, ou on a nous-mêmes une demande en cours
                return;
            }

            DialogResult reponse = MessageBox.Show(this,
                $"L'adversaire propose de reprendre une partie sauvegardée ({s.Coups.Length} coups).\nLa partie actuelle sera remplacée. Accepter ?",
                "Charger une partie", MessageBoxButtons.YesNo, MessageBoxIcon.Question);

            if (reponse == DialogResult.Yes && !deconnecte)
            {
                AppliquerSauvegarde(s);
                connexion!.Envoyer("LOADOK");
            }
            else
            {
                connexion!.Envoyer("LOADNO");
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
            if (joueurActuel != monJoueur || gameEnded || chargementEnAttente != null) col = -1; // survol seulement pendant son tour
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

            if (!enLigne || gameEnded || deconnecte || chargementEnAttente != null) return;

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
                    chargementEnAttente = null;
                    gameEnded = true; // bloque les clics
                    AfficherTourEnLigne();
                    MajFantomes();
                    MessageBox.Show(this, "L'adversaire s'est déconnecté.", "Connexion perdue",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }));
            }
            catch (InvalidOperationException) { }
        }

        private void Form1_Load(object sender, EventArgs e)
        {

        }
    }
}