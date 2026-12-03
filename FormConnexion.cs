using System.Net;
using System.Net.Sockets;

namespace JeuPuissance4
{
    /// <summary>
    /// Fenêtre de choix du mode multijoueur : créer une partie (on attend un adversaire)
    /// ou rejoindre celle d'un ami (IP + port). Construite en code : aucun fichier designer.
    /// </summary>
    public class FormConnexion : Form
    {
        private readonly TextBox txtPortHote = new() { Text = "5000", Width = 70 };
        private readonly TextBox txtIp = new() { Width = 170 };
        private readonly TextBox txtPortClient = new() { Text = "5000", Width = 70 };
        private readonly Button btnHeberger = new() { Text = "Créer la partie", AutoSize = true };
        private readonly Button btnRejoindre = new() { Text = "Rejoindre", AutoSize = true };
        private readonly Button btnAnnuler = new() { Text = "Annuler l'attente", AutoSize = true, Enabled = false };
        private readonly Label lblStatut = new() { AutoSize = false, Text = "Choisissez : créer une partie ou en rejoindre une." };

        private CancellationTokenSource? cts;

        /// <summary>La connexion établie (non null si DialogResult = OK).</summary>
        public Connexion? Resultat { get; private set; }

        public FormConnexion()
        {
            Text = "Multijoueur en ligne";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(430, 310);

            // --- Créer une partie ---
            var gbHote = new GroupBox
            {
                Text = "Créer une partie (vous jouez Rouge et commencez)",
                Location = new Point(10, 10),
                Size = new Size(410, 70)
            };
            var lblPortHote = new Label { Text = "Port :", Location = new Point(10, 32), AutoSize = true };
            txtPortHote.Location = new Point(60, 29);
            btnHeberger.Location = new Point(150, 27);
            gbHote.Controls.AddRange(new Control[] { lblPortHote, txtPortHote, btnHeberger });

            // --- Rejoindre une partie ---
            var gbClient = new GroupBox
            {
                Text = "Rejoindre une partie (vous jouez Jaune)",
                Location = new Point(10, 90),
                Size = new Size(410, 105)
            };
            var lblIp = new Label { Text = "IP de l'hôte :", Location = new Point(10, 32), AutoSize = true };
            txtIp.Location = new Point(110, 29);
            var lblPortClient = new Label { Text = "Port :", Location = new Point(10, 67), AutoSize = true };
            txtPortClient.Location = new Point(110, 64);
            btnRejoindre.Location = new Point(200, 62);
            gbClient.Controls.AddRange(new Control[] { lblIp, txtIp, lblPortClient, txtPortClient, btnRejoindre });

            lblStatut.Location = new Point(10, 205);
            lblStatut.Size = new Size(410, 65);

            btnAnnuler.Location = new Point(290, 272);

            Controls.AddRange(new Control[] { gbHote, gbClient, lblStatut, btnAnnuler });

            btnHeberger.Click += BtnHeberger_Click;
            btnRejoindre.Click += BtnRejoindre_Click;
            btnAnnuler.Click += (s, e) => cts?.Cancel();
        }

        private async void BtnHeberger_Click(object? sender, EventArgs e)
        {
            if (!LirePort(txtPortHote.Text, out int port)) return;

            SetOccupe(true);
            lblStatut.Text = $"En attente d'un adversaire sur le port {port}...\n" +
                             $"Donnez-lui votre IP : {IpLocales()}\n" +
                             "(hors de votre réseau local : IP publique + redirection du port, ou VPN)";

            cts = new CancellationTokenSource();
            CancellationToken jeton = cts.Token;
            try
            {
                Connexion c = await Connexion.Heberger(port, jeton);
                if (IsDisposed || jeton.IsCancellationRequested)
                {
                    c.Dispose();
                    return;
                }
                Resultat = c;
                DialogResult = DialogResult.OK;
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed) lblStatut.Text = "Attente annulée.";
            }
            catch (SocketException ex)
            {
                if (!IsDisposed) lblStatut.Text = $"Impossible d'ouvrir le port {port} (déjà utilisé ?) : {ex.Message}";
            }
            catch (Exception ex)
            {
                if (!IsDisposed) lblStatut.Text = "Erreur : " + ex.Message;
            }
            finally
            {
                cts = null;
                if (!IsDisposed) SetOccupe(false);
            }
        }

        private async void BtnRejoindre_Click(object? sender, EventArgs e)
        {
            string hote = txtIp.Text.Trim();
            if (hote.Length == 0)
            {
                lblStatut.Text = "Entrez l'adresse IP de l'hôte.";
                return;
            }
            if (!LirePort(txtPortClient.Text, out int port)) return;

            SetOccupe(true);
            lblStatut.Text = $"Connexion à {hote}:{port}...";

            cts = new CancellationTokenSource();
            CancellationToken jeton = cts.Token;
            // 10 s maximum pour se connecter
            using var delai = CancellationTokenSource.CreateLinkedTokenSource(jeton);
            delai.CancelAfter(TimeSpan.FromSeconds(10));
            try
            {
                Connexion c = await Connexion.Rejoindre(hote, port, delai.Token);
                if (IsDisposed || jeton.IsCancellationRequested)
                {
                    c.Dispose();
                    return;
                }
                Resultat = c;
                DialogResult = DialogResult.OK;
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed)
                    lblStatut.Text = jeton.IsCancellationRequested
                        ? "Connexion annulée."
                        : "Délai dépassé : l'hôte ne répond pas (vérifiez l'IP, le port et le pare-feu).";
            }
            catch (SocketException ex)
            {
                if (!IsDisposed) lblStatut.Text = "Connexion impossible : " + ex.Message;
            }
            catch (Exception ex)
            {
                if (!IsDisposed) lblStatut.Text = "Erreur : " + ex.Message;
            }
            finally
            {
                cts = null;
                if (!IsDisposed) SetOccupe(false);
            }
        }

        private bool LirePort(string texte, out int port)
        {
            if (int.TryParse(texte, out port) && port >= 1024 && port <= 65535) return true;
            lblStatut.Text = "Le port doit être un nombre entre 1024 et 65535.";
            return false;
        }

        private void SetOccupe(bool occupe)
        {
            btnHeberger.Enabled = !occupe;
            btnRejoindre.Enabled = !occupe;
            txtPortHote.Enabled = !occupe;
            txtIp.Enabled = !occupe;
            txtPortClient.Enabled = !occupe;
            btnAnnuler.Enabled = occupe;
        }

        private static string IpLocales()
        {
            try
            {
                var ips = Dns.GetHostEntry(Dns.GetHostName()).AddressList
                    .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))
                    .Select(a => a.ToString());
                string liste = string.Join(" / ", ips);
                return liste.Length > 0 ? liste : "introuvable (tapez ipconfig)";
            }
            catch
            {
                return "introuvable (tapez ipconfig)";
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            cts?.Cancel(); // fermeture pendant l'attente : on arrête l'écoute
            base.OnFormClosing(e);
        }
    }
}