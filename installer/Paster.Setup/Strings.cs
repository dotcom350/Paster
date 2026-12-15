using System.Collections.Generic;
using System.Globalization;

namespace PasterSetup
{
    /// <summary>Installer texts in the six languages Paster supports. Follows Windows unless /lang=xx is passed.</summary>
    static class Txt
    {
        public static string Lang = "en";

        public static void Init(string? forced)
        {
            string code = string.IsNullOrEmpty(forced) ? CultureInfo.InstalledUICulture.TwoLetterISOLanguageName : forced!;
            Lang = T.ContainsKey(code) ? code : "en";
        }

        public static string Get(string key) =>
            T[Lang].TryGetValue(key, out var v) ? v : T["en"].TryGetValue(key, out var e) ? e : key;

        static readonly Dictionary<string, Dictionary<string, string>> T = new()
        {
            ["en"] = new()
            {
                ["tagline"] = "AI writing assistant for Windows",
                ["install"] = "Install", ["update"] = "Update", ["uninstall"] = "Uninstall", ["close"] = "Close", ["open"] = "Open Paster", ["retry"] = "Try again", ["cancel"] = "Cancel",
                ["opt.desktop"] = "Create a desktop shortcut", ["opt.startup"] = "Start with Windows", ["opt.launch"] = "Open Paster when finished", ["opt.data"] = "Also delete my settings and saved sign-in",
                ["location"] = "Installs for your user only, no administrator rights needed:",
                ["features"] = "Fix, rewrite and translate text in any app · Voice dictation with GPT · Automatic updates",
                ["step.closing"] = "Closing Paster…", ["step.files"] = "Copying files…", ["step.runtime.check"] = "Checking .NET 10…",
                ["step.runtime.dl"] = "Downloading .NET 10 Desktop Runtime ({0} of {1} MB)…", ["step.runtime.unzip"] = "Setting up .NET 10…",
                ["step.shortcuts"] = "Creating shortcuts…", ["step.register"] = "Registering Paster…", ["step.removing"] = "Removing files…", ["step.finishing"] = "Finishing…",
                ["installing"] = "Installing Paster", ["updating"] = "Updating Paster", ["uninstalling"] = "Uninstalling Paster",
                ["done.install"] = "Paster is ready", ["done.update"] = "Paster is up to date", ["done.uninstall"] = "Paster was removed",
                ["done.install.sub"] = "Select text anywhere and press Ctrl+Alt+Space, or click the blue floating button.",
                ["done.update.sub"] = "Version {0} is installed. Paster is starting again.",
                ["done.uninstall.sub"] = "Thanks for trying Paster.",
                ["error"] = "Something went wrong", ["uninstall.q"] = "Remove Paster from this PC?",
                ["uninstall.sub"] = "Your shortcuts and the program files will be deleted.",
                ["nopayload"] = "This copy has no program files. Download the full installer.",
                ["net.error"] = "Could not download .NET 10. Check your internet connection and try again.",
                ["inuse.error"] = "A Paster file is still in use by another program. Close Paster (and any window showing its folder), or restart Windows, then run the installer again.",
            },
            ["es"] = new()
            {
                ["tagline"] = "Asistente de escritura con IA para Windows",
                ["install"] = "Instalar", ["update"] = "Actualizar", ["uninstall"] = "Desinstalar", ["close"] = "Cerrar", ["open"] = "Abrir Paster", ["retry"] = "Reintentar", ["cancel"] = "Cancelar",
                ["opt.desktop"] = "Crear acceso directo en el escritorio", ["opt.startup"] = "Iniciar con Windows", ["opt.launch"] = "Abrir Paster al terminar", ["opt.data"] = "Borrar también mi configuración y la sesión guardada",
                ["location"] = "Se instala solo para tu usuario, sin permisos de administrador:",
                ["features"] = "Corrige, reescribe y traduce en cualquier programa · Dictado por voz con GPT · Actualizaciones automáticas",
                ["step.closing"] = "Cerrando Paster…", ["step.files"] = "Copiando archivos…", ["step.runtime.check"] = "Comprobando .NET 10…",
                ["step.runtime.dl"] = "Descargando .NET 10 Desktop Runtime ({0} de {1} MB)…", ["step.runtime.unzip"] = "Preparando .NET 10…",
                ["step.shortcuts"] = "Creando accesos directos…", ["step.register"] = "Registrando Paster…", ["step.removing"] = "Eliminando archivos…", ["step.finishing"] = "Terminando…",
                ["installing"] = "Instalando Paster", ["updating"] = "Actualizando Paster", ["uninstalling"] = "Desinstalando Paster",
                ["done.install"] = "Paster está listo", ["done.update"] = "Paster está actualizado", ["done.uninstall"] = "Paster se ha eliminado",
                ["done.install.sub"] = "Selecciona texto en cualquier programa y pulsa Ctrl+Alt+Espacio, o haz clic en el botón azul flotante.",
                ["done.update.sub"] = "La versión {0} está instalada. Paster se está iniciando de nuevo.",
                ["done.uninstall.sub"] = "Gracias por probar Paster.",
                ["error"] = "Algo salió mal", ["uninstall.q"] = "¿Quitar Paster de este PC?",
                ["uninstall.sub"] = "Se eliminarán los accesos directos y los archivos del programa.",
                ["nopayload"] = "Esta copia no contiene los archivos del programa. Descarga el instalador completo.",
                ["net.error"] = "No se pudo descargar .NET 10. Revisa tu conexión a internet e inténtalo de nuevo.",
                ["inuse.error"] = "Otro programa está usando un archivo de Paster. Cierra Paster (y cualquier ventana que muestre su carpeta) o reinicia Windows, y vuelve a ejecutar el instalador.",
            },
            ["pt"] = new()
            {
                ["tagline"] = "Assistente de escrita com IA para Windows",
                ["install"] = "Instalar", ["update"] = "Atualizar", ["uninstall"] = "Desinstalar", ["close"] = "Fechar", ["open"] = "Abrir o Paster", ["retry"] = "Tentar novamente", ["cancel"] = "Cancelar",
                ["opt.desktop"] = "Criar atalho na área de trabalho", ["opt.startup"] = "Iniciar com o Windows", ["opt.launch"] = "Abrir o Paster ao terminar", ["opt.data"] = "Apagar também minhas configurações e login salvo",
                ["location"] = "Instala só para o seu usuário, sem permissões de administrador:",
                ["features"] = "Corrija, reescreva e traduza em qualquer app · Ditado por voz com GPT · Atualizações automáticas",
                ["step.closing"] = "Fechando o Paster…", ["step.files"] = "Copiando arquivos…", ["step.runtime.check"] = "Verificando o .NET 10…",
                ["step.runtime.dl"] = "Baixando o .NET 10 Desktop Runtime ({0} de {1} MB)…", ["step.runtime.unzip"] = "Configurando o .NET 10…",
                ["step.shortcuts"] = "Criando atalhos…", ["step.register"] = "Registrando o Paster…", ["step.removing"] = "Removendo arquivos…", ["step.finishing"] = "Finalizando…",
                ["installing"] = "Instalando o Paster", ["updating"] = "Atualizando o Paster", ["uninstalling"] = "Desinstalando o Paster",
                ["done.install"] = "O Paster está pronto", ["done.update"] = "O Paster está atualizado", ["done.uninstall"] = "O Paster foi removido",
                ["done.install.sub"] = "Selecione um texto em qualquer app e pressione Ctrl+Alt+Espaço, ou clique no botão azul flutuante.",
                ["done.update.sub"] = "A versão {0} está instalada. O Paster está iniciando de novo.",
                ["done.uninstall.sub"] = "Obrigado por experimentar o Paster.",
                ["error"] = "Algo deu errado", ["uninstall.q"] = "Remover o Paster deste PC?",
                ["uninstall.sub"] = "Os atalhos e os arquivos do programa serão apagados.",
                ["nopayload"] = "Esta cópia não contém os arquivos do programa. Baixe o instalador completo.",
                ["net.error"] = "Não foi possível baixar o .NET 10. Verifique sua conexão e tente novamente.",
                ["inuse.error"] = "Outro programa está usando um arquivo do Paster. Feche o Paster (e qualquer janela que mostre a pasta dele) ou reinicie o Windows, e execute o instalador novamente.",
            },
            ["fr"] = new()
            {
                ["tagline"] = "Assistant d’écriture IA pour Windows",
                ["install"] = "Installer", ["update"] = "Mettre à jour", ["uninstall"] = "Désinstaller", ["close"] = "Fermer", ["open"] = "Ouvrir Paster", ["retry"] = "Réessayer", ["cancel"] = "Annuler",
                ["opt.desktop"] = "Créer un raccourci sur le bureau", ["opt.startup"] = "Lancer avec Windows", ["opt.launch"] = "Ouvrir Paster à la fin", ["opt.data"] = "Supprimer aussi mes réglages et ma connexion enregistrée",
                ["location"] = "S’installe pour votre utilisateur uniquement, sans droits d’administrateur :",
                ["features"] = "Corrigez, reformulez et traduisez dans n’importe quelle app · Dictée vocale avec GPT · Mises à jour automatiques",
                ["step.closing"] = "Fermeture de Paster…", ["step.files"] = "Copie des fichiers…", ["step.runtime.check"] = "Vérification de .NET 10…",
                ["step.runtime.dl"] = "Téléchargement de .NET 10 Desktop Runtime ({0} sur {1} Mo)…", ["step.runtime.unzip"] = "Préparation de .NET 10…",
                ["step.shortcuts"] = "Création des raccourcis…", ["step.register"] = "Enregistrement de Paster…", ["step.removing"] = "Suppression des fichiers…", ["step.finishing"] = "Finalisation…",
                ["installing"] = "Installation de Paster", ["updating"] = "Mise à jour de Paster", ["uninstalling"] = "Désinstallation de Paster",
                ["done.install"] = "Paster est prêt", ["done.update"] = "Paster est à jour", ["done.uninstall"] = "Paster a été supprimé",
                ["done.install.sub"] = "Sélectionnez du texte n’importe où et appuyez sur Ctrl+Alt+Espace, ou cliquez sur le bouton bleu flottant.",
                ["done.update.sub"] = "La version {0} est installée. Paster redémarre.",
                ["done.uninstall.sub"] = "Merci d’avoir essayé Paster.",
                ["error"] = "Un problème est survenu", ["uninstall.q"] = "Supprimer Paster de ce PC ?",
                ["uninstall.sub"] = "Les raccourcis et les fichiers du programme seront supprimés.",
                ["nopayload"] = "Cette copie ne contient pas les fichiers du programme. Téléchargez l’installateur complet.",
                ["net.error"] = "Impossible de télécharger .NET 10. Vérifiez votre connexion et réessayez.",
                ["inuse.error"] = "Un autre programme utilise un fichier de Paster. Fermez Paster (et toute fenêtre affichant son dossier) ou redémarrez Windows, puis relancez l’installation.",
            },
            ["de"] = new()
            {
                ["tagline"] = "KI-Schreibassistent für Windows",
                ["install"] = "Installieren", ["update"] = "Aktualisieren", ["uninstall"] = "Deinstallieren", ["close"] = "Schließen", ["open"] = "Paster öffnen", ["retry"] = "Erneut versuchen", ["cancel"] = "Abbrechen",
                ["opt.desktop"] = "Desktop-Verknüpfung erstellen", ["opt.startup"] = "Mit Windows starten", ["opt.launch"] = "Paster nach der Installation öffnen", ["opt.data"] = "Auch meine Einstellungen und gespeicherte Anmeldung löschen",
                ["location"] = "Wird nur für Ihr Benutzerkonto installiert, ohne Administratorrechte:",
                ["features"] = "Texte in jeder App korrigieren, umschreiben und übersetzen · Sprachdiktat mit GPT · Automatische Updates",
                ["step.closing"] = "Paster wird geschlossen…", ["step.files"] = "Dateien werden kopiert…", ["step.runtime.check"] = ".NET 10 wird geprüft…",
                ["step.runtime.dl"] = ".NET 10 Desktop Runtime wird geladen ({0} von {1} MB)…", ["step.runtime.unzip"] = ".NET 10 wird eingerichtet…",
                ["step.shortcuts"] = "Verknüpfungen werden erstellt…", ["step.register"] = "Paster wird registriert…", ["step.removing"] = "Dateien werden entfernt…", ["step.finishing"] = "Abschluss…",
                ["installing"] = "Paster wird installiert", ["updating"] = "Paster wird aktualisiert", ["uninstalling"] = "Paster wird deinstalliert",
                ["done.install"] = "Paster ist bereit", ["done.update"] = "Paster ist aktuell", ["done.uninstall"] = "Paster wurde entfernt",
                ["done.install.sub"] = "Markieren Sie Text in einer beliebigen App und drücken Sie Strg+Alt+Leertaste oder klicken Sie auf die blaue Schaltfläche.",
                ["done.update.sub"] = "Version {0} ist installiert. Paster startet neu.",
                ["done.uninstall.sub"] = "Danke, dass Sie Paster ausprobiert haben.",
                ["error"] = "Etwas ist schiefgelaufen", ["uninstall.q"] = "Paster von diesem PC entfernen?",
                ["uninstall.sub"] = "Die Verknüpfungen und Programmdateien werden gelöscht.",
                ["nopayload"] = "Diese Kopie enthält keine Programmdateien. Laden Sie das vollständige Installationsprogramm herunter.",
                ["net.error"] = ".NET 10 konnte nicht geladen werden. Prüfen Sie Ihre Internetverbindung und versuchen Sie es erneut.",
                ["inuse.error"] = "Eine Paster-Datei wird noch von einem anderen Programm verwendet. Schließen Sie Paster (und jedes Fenster, das seinen Ordner zeigt) oder starten Sie Windows neu und führen Sie das Setup erneut aus.",
            },
            ["it"] = new()
            {
                ["tagline"] = "Assistente di scrittura con IA per Windows",
                ["install"] = "Installa", ["update"] = "Aggiorna", ["uninstall"] = "Disinstalla", ["close"] = "Chiudi", ["open"] = "Apri Paster", ["retry"] = "Riprova", ["cancel"] = "Annulla",
                ["opt.desktop"] = "Crea un collegamento sul desktop", ["opt.startup"] = "Avvia con Windows", ["opt.launch"] = "Apri Paster al termine", ["opt.data"] = "Elimina anche le mie impostazioni e l’accesso salvato",
                ["location"] = "Si installa solo per il tuo utente, senza diritti di amministratore:",
                ["features"] = "Correggi, riscrivi e traduci in qualsiasi app · Dettatura vocale con GPT · Aggiornamenti automatici",
                ["step.closing"] = "Chiusura di Paster…", ["step.files"] = "Copia dei file…", ["step.runtime.check"] = "Verifica di .NET 10…",
                ["step.runtime.dl"] = "Download di .NET 10 Desktop Runtime ({0} di {1} MB)…", ["step.runtime.unzip"] = "Configurazione di .NET 10…",
                ["step.shortcuts"] = "Creazione dei collegamenti…", ["step.register"] = "Registrazione di Paster…", ["step.removing"] = "Rimozione dei file…", ["step.finishing"] = "Completamento…",
                ["installing"] = "Installazione di Paster", ["updating"] = "Aggiornamento di Paster", ["uninstalling"] = "Disinstallazione di Paster",
                ["done.install"] = "Paster è pronto", ["done.update"] = "Paster è aggiornato", ["done.uninstall"] = "Paster è stato rimosso",
                ["done.install.sub"] = "Seleziona del testo in qualsiasi app e premi Ctrl+Alt+Spazio, oppure fai clic sul pulsante blu mobile.",
                ["done.update.sub"] = "La versione {0} è installata. Paster si sta riavviando.",
                ["done.uninstall.sub"] = "Grazie per aver provato Paster.",
                ["error"] = "Qualcosa è andato storto", ["uninstall.q"] = "Rimuovere Paster da questo PC?",
                ["uninstall.sub"] = "I collegamenti e i file del programma verranno eliminati.",
                ["nopayload"] = "Questa copia non contiene i file del programma. Scarica il programma di installazione completo.",
                ["net.error"] = "Impossibile scaricare .NET 10. Controlla la connessione e riprova.",
                ["inuse.error"] = "Un altro programma sta usando un file di Paster. Chiudi Paster (e qualsiasi finestra che mostra la sua cartella) o riavvia Windows, poi esegui di nuovo l’installazione.",
            },
        };
    }
}
