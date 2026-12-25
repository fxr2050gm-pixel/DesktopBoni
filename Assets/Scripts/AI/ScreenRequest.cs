using System.Text.RegularExpressions;

namespace DesktopBoni.AI
{
    public static class ScreenRequest
    {
        private const string Target = @"(?:(?:mi |la )?pantalla(?: (?<primary>principal))?|(?:mi |el )?monitor (?<primary>principal))";

        // Only an explicit request at the start of the current user message can trigger capture.
        private static readonly Regex Command = new Regex(
            @"^(?:/pantalla(?: (?<primary>principal))?|(?:(?:hola |oye |che )?(?:ju fufu |jufufu |fufu )?(?:por favor )?" +
            @"(?:(?:podes|podrias|puedes|quiero que) )?" +
            @"(?:(?:mira|mirar|mires|observa|observar|observes|revisa|revisar|revises|analiza|analizar|analices|ver|veas)" +
            @" (?:lo que (?:estoy haciendo|hago)(?: (?:en )?" + Target + @")?|" + Target + @")" +
            @"|(?:(?:decime|dime|decirme|decir|contame|describime) )?(?:que ves|que hay|que estoy haciendo) en " + Target +
            @"|(?:saca|sacar|toma|tomar|hace|hacer) una captura de " + Target + @")))" +
            @"(?=$|[ ?!.,:;])", RegexOptions.CultureInvariant);

        public static bool TryParse(string text, out bool primary)
        {
            primary = false;
            if (string.IsNullOrWhiteSpace(text)) { return false; }
            string normalized = text.Trim().ToLowerInvariant().Replace('á','a').Replace('é','e')
                .Replace('í','i').Replace('ó','o').Replace('ú','u');
            normalized = Regex.Replace(normalized, @"[\s¿¡,]+", " ").Trim();
            Match match = Command.Match(normalized);
            if (!match.Success || Regex.IsMatch(normalized, @"\b(?:no (?:captures|mires|saques|tomes|envies|mandes|compartas)|sin (?:captura|capturar|sacar|tomar|enviar|mandar|compartir))\b"))
            { return false; }
            primary = match.Groups["primary"].Success;
            return true;
        }
    }
}
