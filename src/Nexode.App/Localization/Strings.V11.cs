namespace Nexode.App.Localization;

/// <summary>v0.1.1 texts (merged after the v0.0.9 rows, so a key here replaces an older text): English, German, French, Spanish.</summary>
public static partial class Strings
{
    private static readonly (string Key, string En, string De, string Fr, string Es)[] V11 =
    [
        // Language, quick settings
        ("Language.Auto", "Automatic (system)", "Automatisch (System)", "Automatique (système)", "Automático (sistema)"),
        ("Settings.Quick", "Quick settings", "Schnelleinstellungen", "Réglages rapides", "Ajustes rápidos"),
        ("Settings.QuickHint", "The most used switches in one place. Every page has the full options.", "Die wichtigsten Schalter an einem Ort. Alle Optionen auf den einzelnen Seiten.", "Les réglages les plus utilisés au même endroit. Toutes les options sur chaque page.", "Los ajustes más usados en un solo lugar. Todas las opciones en cada página."),
        // Transparency
        ("Settings.Transparency", "Transparency effects", "Transparenzeffekte", "Effets de transparence", "Efectos de transparencia"),
        ("Settings.TransparencyInfo", "Acrylic window background. Turns off by itself when Windows transparency or energy saver is off.", "Acryl-Fensterhintergrund. Schaltet sich ab, wenn Windows-Transparenz aus oder Energiesparen an ist.", "Arrière-plan acrylique. Désactivé si la transparence Windows est coupée ou l'économiseur d'énergie actif.", "Fondo acrílico. Se desactiva si la transparencia de Windows está apagada o el ahorro de energía activo."),
        ("Settings.TransparencyInfoMica", "Mica window background. Turns off by itself when Windows transparency or energy saver is off.", "Mica-Fensterhintergrund. Schaltet sich ab, wenn Windows-Transparenz aus oder Energiesparen an ist.", "Arrière-plan Mica. Désactivé si la transparence Windows est coupée ou l'économiseur d'énergie actif.", "Fondo Mica. Se desactiva si la transparencia de Windows está apagada o el ahorro de energía activo."),
        // Sidebar
        ("Settings.Sidebar", "Sidebar", "Seitenleiste", "Barre latérale", "Barra lateral"),
        ("Settings.SidebarHint", "Hidden pages stay available in the menu and the command palette (Ctrl+K).", "Ausgeblendete Seiten bleiben über das Menü und die Befehlspalette (Strg+K) erreichbar.", "Les pages masquées restent accessibles via le menu et la palette (Ctrl+K).", "Las páginas ocultas siguen en el menú y en la paleta (Ctrl+K)."),
        // Backups page
        ("Backup.PageInfo", "Data source {0} · keeps the last {1} backups", "Datenquelle {0} · behält die letzten {1} Sicherungen", "Source {0} · conserve les {1} dernières sauvegardes", "Origen {0} · conserva las últimas {1} copias"),
        ("Backup.Settings", "Backup settings", "Sicherungseinstellungen", "Réglages des sauvegardes", "Ajustes de copias"),
        ("Backup.DeleteConfirm", "Delete the backup from {0}?", "Sicherung vom {0} löschen?", "Supprimer la sauvegarde du {0} ?", "¿Eliminar la copia del {0}?"),
        // Updates
        ("Update.Page", "Updates", "Updates", "Mises à jour", "Actualizaciones"),
        ("Update.Title", "Automatic check", "Automatische Prüfung", "Vérification automatique", "Comprobación automática"),
        ("Update.AutoInfo", "Asks GitHub for the latest release of Nexode RDM. Nothing is downloaded or installed. Off by default.", "Fragt bei GitHub nach dem neuesten Release von Nexode RDM. Es wird nichts heruntergeladen oder installiert. Standardmäßig aus.", "Demande à GitHub la dernière version de Nexode RDM. Rien n'est téléchargé ni installé. Désactivé par défaut.", "Pregunta a GitHub por la última versión de Nexode RDM. No se descarga ni instala nada. Desactivado por defecto."),
        ("Update.Interval", "Check", "Prüfen", "Vérifier", "Comprobar"),
        ("Update.EveryStart", "At every start", "Bei jedem Start", "À chaque démarrage", "En cada inicio"),
        ("Update.Daily", "Once a day", "Einmal täglich", "Une fois par jour", "Una vez al día"),
        ("Update.Weekly", "Once a week", "Einmal pro Woche", "Une fois par semaine", "Una vez por semana"),
        ("Update.Manual", "Version", "Version", "Version", "Versión"),
        ("Update.NowInfo", "One request to GitHub, also when the automatic check is off.", "Eine Anfrage an GitHub, auch wenn die automatische Prüfung aus ist.", "Une requête à GitHub, même si la vérification automatique est désactivée.", "Una consulta a GitHub, aunque la comprobación automática esté apagada."),
        ("Update.Releases", "All releases", "Alle Releases", "Toutes les versions", "Todas las versiones"),
        ("Update.ReleasesButton", "Open on GitHub", "Auf GitHub öffnen", "Ouvrir sur GitHub", "Abrir en GitHub"),
        ("Update.LastCheck", "Last check: {0}", "Zuletzt geprüft: {0}", "Dernière vérification : {0}", "Última comprobación: {0}"),
        ("Update.NeverChecked", "Not checked yet", "Noch nicht geprüft", "Pas encore vérifié", "Aún no comprobado"),
        ("Update.StatusOff", "Off", "Aus", "Désactivé", "Desactivado"),
        ("Update.StatusOn", "On", "An", "Activé", "Activado"),
        ("Update.StatusAvailable", "Update available", "Update verfügbar", "Mise à jour disponible", "Actualización disponible"),
        ("Update.Hint", "Contacts api.github.com only when switched on or when you click the button. Pre-releases are not offered.", "Kontaktiert api.github.com nur, wenn eingeschaltet oder beim Klick auf den Button. Pre-Releases werden nicht angeboten.", "Contacte api.github.com seulement si activé ou au clic sur le bouton. Les préversions ne sont pas proposées.", "Contacta api.github.com solo si está activado o al pulsar el botón. No se ofrecen versiones preliminares."),
        ("Update.OptInTitle", "Check for updates automatically?", "Automatisch nach Updates suchen?", "Rechercher les mises à jour automatiquement ?", "¿Buscar actualizaciones automáticamente?"),
        ("Update.OptInText", "Nexode RDM will ask api.github.com for the latest release at the interval you choose. Only your IP address and the app version reach GitHub. Nothing is downloaded or installed.", "Nexode RDM fragt im gewählten Intervall bei api.github.com nach dem neuesten Release. Bei GitHub kommen nur deine IP-Adresse und die App-Version an. Es wird nichts heruntergeladen oder installiert.", "Nexode RDM demandera à api.github.com la dernière version à l'intervalle choisi. Seules votre adresse IP et la version de l'application parviennent à GitHub. Rien n'est téléchargé ni installé.", "Nexode RDM consultará api.github.com por la última versión en el intervalo elegido. A GitHub solo llegan tu dirección IP y la versión de la app. No se descarga ni instala nada."),
        // About
        ("About.Author", "A personal open-source project by sksdesign | complicatiion.", "Ein persönliches Open-Source-Projekt von sksdesign | complicatiion.", "Un projet open source personnel de sksdesign | complicatiion.", "Un proyecto personal de código abierto de sksdesign | complicatiion."),
        ("About.Repository", "GitHub", "GitHub", "GitHub", "GitHub"),
        ("About.Website", "Website", "Website", "Site web", "Sitio web"),
        ("About.LicenseFolder", "Show in folder", "Im Ordner anzeigen", "Afficher dans le dossier", "Mostrar en la carpeta"),
        ("About.OpenLicenses", "Open licenses folder", "Lizenzordner öffnen", "Ouvrir le dossier des licences", "Abrir carpeta de licencias"),
        // Errors
        ("Error.Unexpected", "Something went wrong ({0}). Nexode keeps running – details in the log (Settings → Diagnostics).", "Etwas ist schiefgelaufen ({0}). Nexode läuft weiter – Details im Log (Einstellungen → Diagnose).", "Une erreur s'est produite ({0}). Nexode continue – détails dans le journal (Paramètres → Diagnostic).", "Algo salió mal ({0}). Nexode sigue funcionando – detalles en el registro (Ajustes → Diagnóstico)."),
        // Tray
        ("Tray.Menu", "Nexode RDM", "Nexode RDM", "Nexode RDM", "Nexode RDM"),
    ];
}
