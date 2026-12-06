using System.Net;
using System.Net.Sockets;
using System.Text;

namespace JeuPuissance4
{
    /// <summary>
    /// Connexion TCP directe entre deux joueurs (un hôte qui attend, un invité qui se connecte).
    /// Protocole : une ligne de texte par message.
    ///   MOVE c        -> l'expéditeur a joué dans la colonne c (0 à 6)
    ///   RESTART j     -> nouvelle partie, le joueur j (1 = Rouge, 2 = Jaune) commence
    ///   LOADREQ ...   -> propose de charger une partie sauvegardée (position complète, voir SauvegardeP4.VersTexte)
    ///   LOADOK / LOADNO -> réponse à cette proposition
    /// Le survol de colonne (temps réel, perte sans gravité) passe en UDP sur le même numéro de port :
    ///   HOVER n c     -> n = numéro de séquence, c = colonne survolée (0 à 6) ou -1 si aucune
    /// </summary>
    public class Connexion : IDisposable
    {
        private readonly TcpClient client;
        private readonly StreamReader lecteur;
        private readonly StreamWriter ecrivain;
        private readonly CancellationTokenSource cts = new();
        private readonly object verrou = new();
        private volatile bool ferme;
        private bool demarre;

        // --- Survol de colonne en UDP ---
        private readonly UdpClient? udp;
        private readonly IPAddress ipAdversaire;
        private volatile IPEndPoint? pairUdp; // invité : adresse de l'hôte (connue) ; hôte : apprise au 1er datagramme
        private int survolLocal = -1;
        private int seqEnvoi;
        private int seqRecu = -1;

        /// <summary>true = cette instance a créé la partie (joue Rouge et commence).</summary>
        public bool EstHote { get; }

        /// <summary>Un message est arrivé. Appelé sur un thread secondaire : repasser sur le thread UI.</summary>
        public event Action<string>? MessageRecu;

        /// <summary>La connexion avec l'adversaire est perdue (thread secondaire).</summary>
        public event Action? Deconnecte;

        /// <summary>L'adversaire survole une colonne (-1 = aucune). Thread secondaire.</summary>
        public event Action<int>? SurvolRecu;

        private Connexion(TcpClient client, bool estHote)
        {
            this.client = client;
            EstHote = estHote;
            client.NoDelay = true;

            NetworkStream flux = client.GetStream();
            lecteur = new StreamReader(flux, new UTF8Encoding(false));
            ecrivain = new StreamWriter(flux, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };

            // UDP : même numéro de port que le TCP (les deux espaces de ports sont distincts).
            // L'hôte écoute sur ce port ; l'invité prend un port libre et écrit à l'hôte en premier
            // (l'hôte apprend ainsi son adresse, même derrière une box). Si le UDP échoue, le jeu
            // fonctionne quand même : seul le survol est perdu.
            var distant = (IPEndPoint)client.Client.RemoteEndPoint!;
            ipAdversaire = distant.Address;
            try
            {
                IPAddress tous = distant.AddressFamily == AddressFamily.InterNetworkV6 ? IPAddress.IPv6Any : IPAddress.Any;
                if (estHote)
                {
                    int port = ((IPEndPoint)client.Client.LocalEndPoint!).Port;
                    udp = new UdpClient(new IPEndPoint(tous, port));
                }
                else
                {
                    udp = new UdpClient(new IPEndPoint(tous, 0));
                    pairUdp = new IPEndPoint(distant.Address, distant.Port);
                }
                try { udp.Client.IOControl((IOControlCode)(-1744830452), new byte[] { 0 }, null); } // Windows : ignorer les « port injoignable » ICMP
                catch { }
            }
            catch
            {
                udp = null;
            }
        }

        /// <summary>Ouvre le port et attend UN adversaire.</summary>
        public static async Task<Connexion> Heberger(int port, CancellationToken ct)
        {
            var listener = new TcpListener(IPAddress.Any, port);
            listener.Start();
            try
            {
                TcpClient adversaire = await listener.AcceptTcpClientAsync(ct);
                return new Connexion(adversaire, true);
            }
            finally
            {
                listener.Stop(); // une seule partie à la fois : on referme le port d'écoute
            }
        }

        /// <summary>Se connecte à un hôte (IP ou nom + port).</summary>
        public static async Task<Connexion> Rejoindre(string hote, int port, CancellationToken ct)
        {
            var client = new TcpClient();
            try
            {
                await client.ConnectAsync(hote, port, ct);
                return new Connexion(client, false);
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Lance la lecture des messages. À appeler APRÈS avoir abonné MessageRecu / Deconnecte,
        /// sinon les premiers messages pourraient être perdus.
        /// </summary>
        public void Demarrer()
        {
            if (demarre || ferme) return;
            demarre = true;
            _ = Task.Run(BoucleLecture);
            if (udp != null)
            {
                _ = Task.Run(BoucleUdp);
                _ = Task.Run(BoucleRenvoiSurvol);
                EnvoyerDatagrammeSurvol(); // l'invité se présente à l'hôte
            }
        }

        private async Task BoucleLecture()
        {
            try
            {
                string? ligne;
                while ((ligne = await lecteur.ReadLineAsync(cts.Token)) != null)
                {
                    if (ligne.Length > 128) continue; // messages valides très courts : on ignore le reste
                    MessageRecu?.Invoke(ligne);
                }
            }
            catch
            {
                // connexion coupée ou fermée : on traite ci-dessous
            }

            if (!ferme) Deconnecte?.Invoke();
        }

        public void Envoyer(string message)
        {
            if (ferme) return;
            lock (verrou)
            {
                try { ecrivain.WriteLine(message); }
                catch { /* la boucle de lecture détectera la déconnexion */ }
            }
        }

        /// <summary>Indique la colonne survolée (-1 = aucune) : envoyé en UDP, renvoyé toutes les 500 ms.</summary>
        public void EnvoyerSurvol(int col)
        {
            if (udp == null || ferme) return;
            lock (verrou)
            {
                if (col == survolLocal) return;
                survolLocal = col;
                seqEnvoi++;
            }
            EnvoyerDatagrammeSurvol();
        }

        private void EnvoyerDatagrammeSurvol()
        {
            IPEndPoint? dest = pairUdp;
            if (udp == null || dest == null || ferme) return;

            int seq, col;
            lock (verrou) { seq = seqEnvoi; col = survolLocal; }

            byte[] data = Encoding.ASCII.GetBytes($"HOVER {seq} {col}");
            try { udp.Send(data, data.Length, dest); }
            catch { /* perte sans gravité */ }
        }

        // Le dernier état est renvoyé régulièrement : un datagramme perdu est rattrapé (et la box garde son association)
        private async Task BoucleRenvoiSurvol()
        {
            while (!ferme)
            {
                try { await Task.Delay(500, cts.Token); }
                catch { break; }
                EnvoyerDatagrammeSurvol();
            }
        }

        private async Task BoucleUdp()
        {
            UdpClient u = udp!;
            while (!ferme)
            {
                try
                {
                    UdpReceiveResult r = await u.ReceiveAsync(cts.Token);

                    // Seul l'adversaire (même IP que la connexion TCP) est écouté
                    if (!r.RemoteEndPoint.Address.Equals(ipAdversaire)) continue;
                    if (r.Buffer.Length > 32) continue;
                    if (EstHote) pairUdp = r.RemoteEndPoint;

                    string[] p = Encoding.ASCII.GetString(r.Buffer).Split(' ');
                    if (p.Length == 3 && p[0] == "HOVER"
                        && int.TryParse(p[1], out int seq) && int.TryParse(p[2], out int col)
                        && col >= -1 && col <= 6
                        && seq >= seqRecu) // un datagramme en retard (plus ancien) est ignoré
                    {
                        seqRecu = seq;
                        SurvolRecu?.Invoke(col);
                    }
                }
                catch (OperationCanceledException) { break; }
                catch (ObjectDisposedException) { break; }
                catch (SocketException) { await Task.Delay(50); }
            }
        }

        public void Dispose()
        {
            if (ferme) return;
            ferme = true;
            try { cts.Cancel(); } catch { }
            try { ecrivain.Dispose(); } catch { }
            try { lecteur.Dispose(); } catch { }
            try { client.Dispose(); } catch { }
            try { udp?.Dispose(); } catch { }
        }
    }
}