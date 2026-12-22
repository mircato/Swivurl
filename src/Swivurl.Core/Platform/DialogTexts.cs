namespace Swivurl.Core.Platform;

/// <summary>
/// The message boxes of the launcher and the setup, in the languages other than English and Arabic (those two
/// are written at the call). In code, not in files: these boxes appear when something is broken or missing, and
/// the launcher stays small. The app's own texts are in src/Swivurl.App/Languages.
/// </summary>
public static class DialogTexts
{
    /// <summary>The translation of an English text ({0}, {1} … for its values), or null when there is none.</summary>
    public static string? Find(string language, string english) => language switch
    {
        "de" => De(english),
        "es" => Es(english),
        "fr" => Fr(english),
        "pt-BR" => Pt(english),
        "ru" => Ru(english),
        "tr" => Tr(english),
        "zh-Hans" => Zh(english),
        _ => null,
    };

    private static string? De(string english) => english switch
    {
        "Swivurl could not open this link." =>
            "Swivurl konnte diesen Link nicht öffnen.",
        "Uninstall Swivurl?\n\nLinks will open in another browser again. Your settings are kept, in case you reinstall." =>
            "Swivurl deinstallieren?\n\nLinks werden wieder in einem anderen Browser geöffnet. Ihre Einstellungen bleiben erhalten, falls Sie es erneut installieren.",
        "Swivurl was uninstalled.\n\nChoose another default browser in Windows Settings if it asks." =>
            "Swivurl wurde deinstalliert.\n\nWählen Sie in den Windows-Einstellungen einen anderen Standardbrowser, falls Windows danach fragt.",
        "Swivurl is not running and could not be started." =>
            "Swivurl läuft nicht und konnte nicht gestartet werden.",
        "Swivurl could not find any browser to open this link." =>
            "Swivurl hat keinen Browser gefunden, um diesen Link zu öffnen.",
        "Swivurl could not open this link in any browser." =>
            "Swivurl konnte diesen Link in keinem Browser öffnen.",
        "Details: " =>
            "Details: ",
        "Update Swivurl to version {0}?\n\nYour settings and rules stay as they are." =>
            "Swivurl auf Version {0} aktualisieren?\n\nIhre Einstellungen und Regeln bleiben unverändert.",
        "Install Swivurl {0}?\n\nIt is installed for you only, in:\n{1}\n\nNo administrator rights are needed." =>
            "Swivurl {0} installieren?\n\nEs wird nur für Sie installiert, in:\n{1}\n\nEs sind keine Administratorrechte erforderlich.",
        "Swivurl could not be installed.\n\n{0}" =>
            "Swivurl konnte nicht installiert werden.\n\n{0}",
        _ => null,
    };

    private static string? Es(string english) => english switch
    {
        "Swivurl could not open this link." =>
            "Swivurl no ha podido abrir este enlace.",
        "Uninstall Swivurl?\n\nLinks will open in another browser again. Your settings are kept, in case you reinstall." =>
            "¿Desinstalar Swivurl?\n\nLos enlaces volverán a abrirse en otro navegador. Tu configuración se conserva por si lo vuelves a instalar.",
        "Swivurl was uninstalled.\n\nChoose another default browser in Windows Settings if it asks." =>
            "Swivurl se ha desinstalado.\n\nElige otro navegador predeterminado en Configuración de Windows si se te pide.",
        "Swivurl is not running and could not be started." =>
            "Swivurl no está en ejecución y no se ha podido iniciar.",
        "Swivurl could not find any browser to open this link." =>
            "Swivurl no ha encontrado ningún navegador para abrir este enlace.",
        "Swivurl could not open this link in any browser." =>
            "Swivurl no ha podido abrir este enlace en ningún navegador.",
        "Details: " =>
            "Detalles: ",
        "Update Swivurl to version {0}?\n\nYour settings and rules stay as they are." =>
            "¿Actualizar Swivurl a la versión {0}?\n\nTu configuración y tus reglas se quedan como están.",
        "Install Swivurl {0}?\n\nIt is installed for you only, in:\n{1}\n\nNo administrator rights are needed." =>
            "¿Instalar Swivurl {0}?\n\nSe instala solo para ti, en:\n{1}\n\nNo se necesitan permisos de administrador.",
        "Swivurl could not be installed.\n\n{0}" =>
            "No se ha podido instalar Swivurl.\n\n{0}",
        _ => null,
    };

    private static string? Fr(string english) => english switch
    {
        "Swivurl could not open this link." =>
            "Swivurl n’a pas pu ouvrir ce lien.",
        "Uninstall Swivurl?\n\nLinks will open in another browser again. Your settings are kept, in case you reinstall." =>
            "Désinstaller Swivurl\u00A0?\n\nLes liens s’ouvriront de nouveau dans un autre navigateur. Vos paramètres sont conservés au cas où vous le réinstalleriez.",
        "Swivurl was uninstalled.\n\nChoose another default browser in Windows Settings if it asks." =>
            "Swivurl a été désinstallé.\n\nChoisissez un autre navigateur par défaut dans les Paramètres Windows si Windows vous le demande.",
        "Swivurl is not running and could not be started." =>
            "Swivurl n’est pas en cours d’exécution et n’a pas pu démarrer.",
        "Swivurl could not find any browser to open this link." =>
            "Swivurl n’a trouvé aucun navigateur pour ouvrir ce lien.",
        "Swivurl could not open this link in any browser." =>
            "Swivurl n’a pu ouvrir ce lien dans aucun navigateur.",
        "Details: " =>
            "Détails\u00A0: ",
        "Update Swivurl to version {0}?\n\nYour settings and rules stay as they are." =>
            "Mettre à jour Swivurl vers la version {0}\u00A0?\n\nVos paramètres et vos règles restent tels quels.",
        "Install Swivurl {0}?\n\nIt is installed for you only, in:\n{1}\n\nNo administrator rights are needed." =>
            "Installer Swivurl {0}\u00A0?\n\nIl est installé pour vous uniquement, dans\u00A0:\n{1}\n\nAucun droit d’administrateur n’est requis.",
        "Swivurl could not be installed.\n\n{0}" =>
            "Swivurl n’a pas pu être installé.\n\n{0}",
        _ => null,
    };

    private static string? Pt(string english) => english switch
    {
        "Swivurl could not open this link." =>
            "O Swivurl não conseguiu abrir este link.",
        "Uninstall Swivurl?\n\nLinks will open in another browser again. Your settings are kept, in case you reinstall." =>
            "Desinstalar o Swivurl?\n\nOs links voltarão a abrir em outro navegador. Suas configurações são mantidas, caso você reinstale.",
        "Swivurl was uninstalled.\n\nChoose another default browser in Windows Settings if it asks." =>
            "O Swivurl foi desinstalado.\n\nEscolha outro navegador padrão nas Configurações do Windows, se for solicitado.",
        "Swivurl is not running and could not be started." =>
            "O Swivurl não está em execução e não pôde ser iniciado.",
        "Swivurl could not find any browser to open this link." =>
            "O Swivurl não encontrou nenhum navegador para abrir este link.",
        "Swivurl could not open this link in any browser." =>
            "O Swivurl não conseguiu abrir este link em nenhum navegador.",
        "Details: " =>
            "Detalhes: ",
        "Update Swivurl to version {0}?\n\nYour settings and rules stay as they are." =>
            "Atualizar o Swivurl para a versão {0}?\n\nSuas configurações e regras permanecem como estão.",
        "Install Swivurl {0}?\n\nIt is installed for you only, in:\n{1}\n\nNo administrator rights are needed." =>
            "Instalar o Swivurl {0}?\n\nEle é instalado somente para você, em:\n{1}\n\nNão são necessários direitos de administrador.",
        "Swivurl could not be installed.\n\n{0}" =>
            "Não foi possível instalar o Swivurl.\n\n{0}",
        _ => null,
    };

    private static string? Ru(string english) => english switch
    {
        "Swivurl could not open this link." =>
            "Swivurl не удалось открыть эту ссылку.",
        "Uninstall Swivurl?\n\nLinks will open in another browser again. Your settings are kept, in case you reinstall." =>
            "Удалить Swivurl?\n\nСсылки снова будут открываться в другом браузере. Настройки сохранятся на случай повторной установки.",
        "Swivurl was uninstalled.\n\nChoose another default browser in Windows Settings if it asks." =>
            "Swivurl удалён.\n\nЕсли Windows попросит, выберите другой браузер по умолчанию в параметрах Windows.",
        "Swivurl is not running and could not be started." =>
            "Swivurl не запущен, и запустить его не удалось.",
        "Swivurl could not find any browser to open this link." =>
            "Swivurl не нашёл браузера, чтобы открыть эту ссылку.",
        "Swivurl could not open this link in any browser." =>
            "Swivurl не удалось открыть эту ссылку ни в одном браузере.",
        "Details: " =>
            "Подробности: ",
        "Update Swivurl to version {0}?\n\nYour settings and rules stay as they are." =>
            "Обновить Swivurl до версии {0}?\n\nНастройки и правила останутся без изменений.",
        "Install Swivurl {0}?\n\nIt is installed for you only, in:\n{1}\n\nNo administrator rights are needed." =>
            "Установить Swivurl {0}?\n\nПрограмма устанавливается только для вас, в папку:\n{1}\n\nПрава администратора не нужны.",
        "Swivurl could not be installed.\n\n{0}" =>
            "Не удалось установить Swivurl.\n\n{0}",
        _ => null,
    };

    private static string? Tr(string english) => english switch
    {
        "Swivurl could not open this link." =>
            "Swivurl bu bağlantıyı açamadı.",
        "Uninstall Swivurl?\n\nLinks will open in another browser again. Your settings are kept, in case you reinstall." =>
            "Swivurl kaldırılsın mı?\n\nBağlantılar yeniden başka bir tarayıcıda açılacak. Yeniden yüklerseniz diye ayarlarınız saklanır.",
        "Swivurl was uninstalled.\n\nChoose another default browser in Windows Settings if it asks." =>
            "Swivurl kaldırıldı.\n\nİstenirse Windows Ayarları'ndan başka bir varsayılan tarayıcı seçin.",
        "Swivurl is not running and could not be started." =>
            "Swivurl çalışmıyor ve başlatılamadı.",
        "Swivurl could not find any browser to open this link." =>
            "Swivurl bu bağlantıyı açacak bir tarayıcı bulamadı.",
        "Swivurl could not open this link in any browser." =>
            "Swivurl bu bağlantıyı hiçbir tarayıcıda açamadı.",
        "Details: " =>
            "Ayrıntılar: ",
        "Update Swivurl to version {0}?\n\nYour settings and rules stay as they are." =>
            "Swivurl {0} sürümüne güncellensin mi?\n\nAyarlarınız ve kurallarınız olduğu gibi kalır.",
        "Install Swivurl {0}?\n\nIt is installed for you only, in:\n{1}\n\nNo administrator rights are needed." =>
            "Swivurl {0} yüklensin mi?\n\nYalnızca sizin için şuraya yüklenir:\n{1}\n\nYönetici hakları gerekmez.",
        "Swivurl could not be installed.\n\n{0}" =>
            "Swivurl yüklenemedi.\n\n{0}",
        _ => null,
    };

    private static string? Zh(string english) => english switch
    {
        "Swivurl could not open this link." =>
            "Swivurl 无法打开此链接。",
        "Uninstall Swivurl?\n\nLinks will open in another browser again. Your settings are kept, in case you reinstall." =>
            "卸载 Swivurl？\n\n链接将重新在其他浏览器中打开。你的设置会保留，以便日后重新安装。",
        "Swivurl was uninstalled.\n\nChoose another default browser in Windows Settings if it asks." =>
            "Swivurl 已卸载。\n\n如果 Windows 询问，请在 Windows 设置中选择其他默认浏览器。",
        "Swivurl is not running and could not be started." =>
            "Swivurl 未运行，且无法启动。",
        "Swivurl could not find any browser to open this link." =>
            "Swivurl 找不到可打开此链接的浏览器。",
        "Swivurl could not open this link in any browser." =>
            "Swivurl 无法在任何浏览器中打开此链接。",
        "Details: " =>
            "详细信息：",
        "Update Swivurl to version {0}?\n\nYour settings and rules stay as they are." =>
            "将 Swivurl 更新到版本 {0}？\n\n你的设置和规则保持不变。",
        "Install Swivurl {0}?\n\nIt is installed for you only, in:\n{1}\n\nNo administrator rights are needed." =>
            "安装 Swivurl {0}？\n\n仅为你安装，位置：\n{1}\n\n无需管理员权限。",
        "Swivurl could not be installed.\n\n{0}" =>
            "无法安装 Swivurl。\n\n{0}",
        _ => null,
    };
}
