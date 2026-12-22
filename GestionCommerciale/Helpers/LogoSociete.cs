namespace GestionCommerciale.Helpers
{
    /// <summary>S19 : contrôle du logo envoyé, d'après son CONTENU (l'extension du fichier peut mentir).</summary>
    public static class LogoSociete
    {
        public const long TailleMaximale = 2 * 1024 * 1024;

        /// <summary>« image/png » ou « image/jpeg » si le contenu est bien une telle image, sinon null.</summary>
        public static string? TypeMime(byte[] contenu)
        {
            if (contenu.Length >= 8 && contenu[0] == 0x89 && contenu[1] == 0x50 && contenu[2] == 0x4E && contenu[3] == 0x47
                && contenu[4] == 0x0D && contenu[5] == 0x0A && contenu[6] == 0x1A && contenu[7] == 0x0A)
                return "image/png";
            if (contenu.Length >= 3 && contenu[0] == 0xFF && contenu[1] == 0xD8 && contenu[2] == 0xFF)
                return "image/jpeg";
            return null;
        }
    }
}
