using System.Text.Json;

namespace JeuPuissance4
{
    /// <summary>
    /// Partie sauvegardée dans un fichier .p4 (JSON). On ne stocke que la suite des coups :
    /// la grille est reconstruite en rejouant ces coups, ce qui permet de vérifier que le fichier est valide.
    /// </summary>
    public class SauvegardeP4
    {
        public int Version { get; set; } = 1;

        /// <summary>Colonnes jouées dans l'ordre (0 à 6).</summary>
        public int[] Coups { get; set; } = Array.Empty<int>();

        /// <summary>Joueur qui a commencé la partie : 1 = Rouge, 2 = Jaune.</summary>
        public int PremierJoueur { get; set; } = 1;

        /// <summary>Alternance du premier joueur à la prochaine partie (comme dans Form1).</summary>
        public bool RedStarts { get; set; }

        public int ScoreRouge { get; set; }
        public int ScoreJaune { get; set; }

        public void Ecrire(string chemin)
        {
            string json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(chemin, json);
        }

        /// <summary>Forme compacte envoyée à l'adversaire : « premier redStarts scoreR scoreJ coups » (coups = chiffres collés).</summary>
        public string VersTexte() =>
            $"{PremierJoueur} {(RedStarts ? 1 : 0)} {ScoreRouge} {ScoreJaune} {string.Concat(Coups)}";

        /// <summary>
        /// Relit la forme compacte (champs à partir de l'indice debut). Renvoie null si le format est faux ;
        /// la cohérence de la partie reste à vérifier avec Rejouer().
        /// </summary>
        public static SauvegardeP4? DepuisTexte(string[] champs, int debut)
        {
            int n = champs.Length - debut;
            if (n < 4 || n > 5) return null;

            if (!int.TryParse(champs[debut], out int premier)) return null;
            if (!int.TryParse(champs[debut + 1], out int red) || (red != 0 && red != 1)) return null;
            if (!int.TryParse(champs[debut + 2], out int scoreR)) return null;
            if (!int.TryParse(champs[debut + 3], out int scoreJ)) return null;

            string texteCoups = n == 5 ? champs[debut + 4] : "";
            var coups = new int[texteCoups.Length];
            for (int i = 0; i < texteCoups.Length; i++)
            {
                if (texteCoups[i] < '0' || texteCoups[i] > '6') return null;
                coups[i] = texteCoups[i] - '0';
            }

            return new SauvegardeP4
            {
                PremierJoueur = premier,
                RedStarts = red == 1,
                ScoreRouge = scoreR,
                ScoreJaune = scoreJ,
                Coups = coups
            };
        }

        /// <summary>Lit un fichier .p4. Renvoie null si le fichier est vide ou anormalement gros.</summary>
        public static SauvegardeP4? Lire(string chemin)
        {
            if (new FileInfo(chemin).Length > 100_000) return null; // une vraie sauvegarde fait moins de 1 Ko
            return JsonSerializer.Deserialize<SauvegardeP4>(File.ReadAllText(chemin));
        }

        /// <summary>
        /// Rejoue tous les coups sur une grille vierge. Renvoie false si le fichier est incohérent
        /// (colonne inconnue ou pleine, coups joués après une victoire, valeurs absurdes...).
        /// </summary>
        public bool Rejouer(out int[,] grille, out int[] colCount, out List<(int col, int lig)> coups, out bool victoire)
        {
            grille = new int[7, 6];
            colCount = new int[7];
            coups = new List<(int col, int lig)>();
            victoire = false;

            if (Version != 1 || Coups == null || Coups.Length > 42) return false;
            if (PremierJoueur != 1 && PremierJoueur != 2) return false;
            if (ScoreRouge < 0 || ScoreJaune < 0 || ScoreRouge > 9999 || ScoreJaune > 9999) return false;

            for (int i = 0; i < Coups.Length; i++)
            {
                if (victoire) return false; // des coups ont été joués après la fin de la partie

                int col = Coups[i];
                if (col < 0 || col > 6 || colCount[col] >= 6) return false;

                int joueur = (i % 2 == 0) ? PremierJoueur : 3 - PremierJoueur;
                int lig = 5 - colCount[col];
                grille[col, lig] = joueur;
                colCount[col]++;
                coups.Add((col, lig));

                victoire = Gagne(grille, joueur, col, lig);
            }
            return true;
        }

        private static bool Gagne(int[,] g, int joueur, int col, int lig)
        {
            return Compte(g, joueur, col, lig, 1, 0) >= 4
                || Compte(g, joueur, col, lig, 0, 1) >= 4
                || Compte(g, joueur, col, lig, 1, 1) >= 4
                || Compte(g, joueur, col, lig, 1, -1) >= 4;
        }

        private static int Compte(int[,] g, int joueur, int col, int lig, int dc, int dl)
        {
            int total = 1;
            for (int sens = -1; sens <= 1; sens += 2)
            {
                int c = col + dc * sens, l = lig + dl * sens;
                while (c >= 0 && c < 7 && l >= 0 && l < 6 && g[c, l] == joueur)
                {
                    total++;
                    c += dc * sens;
                    l += dl * sens;
                }
            }
            return total;
        }
    }
}