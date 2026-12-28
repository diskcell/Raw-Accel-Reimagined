using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using IOPath = System.IO.Path;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;
using MessageBox = RawAccelModern.AppDialog;

namespace RawAccelModern
{
    public partial class MainWindow : Window
    {
        internal bool IsPortugueseLanguage { get { return currentLanguage == "pt-BR"; } }
        private string rootDirectory;
        private string settingsPath;
        private JObject settings;
        private bool loading;
        private int displayDpi = 800;
        private int pollRate = 1000;
        private HwndSource windowSource;
        private byte[] rawInputBuffer;
        private GCHandle rawInputBufferHandle;
        private bool writerOperationInProgress;
        private long lastRawTimestamp;
        private long lastMarkerTimestamp;
        private double smoothedOutputSpeed;
        private double smoothedInputSpeed;
        private bool hasSmoothedSpeed;
        private List<double> displayedCurve = new List<double>();
        private double chartPlotLeft;
        private double chartPlotTop;
        private double chartPlotWidth;
        private double chartPlotHeight;
        private double chartYMin;
        private double chartYMax;
        private double chartXMax = 40.0;
        private double manualLutChartInputMaximum;
        private double lastMarkerInputSpeed;
        private double lastMarkerRatio;
        private bool hasMouseMarker;
        private Ellipse mouseMarker;
        private Line mouseGuide;
        private Border mouseMarkerLabel;
        private WinForms.NotifyIcon trayIcon;
        private WinForms.ToolStripMenuItem trayOpenItem;
        private WinForms.ToolStripMenuItem trayExitItem;
        private bool allowApplicationExit;
        private bool trayMessageShown;
        private WindowState stateBeforeTray = WindowState.Maximized;
        private string currentLanguage = "en";
        private bool changingLanguage;
        private bool autoCheckUpdates = true;
        private bool updateCheckRunning;
        private string whatsNewReleaseUrl;
        private string currentTheme = "dark-blue";
        private readonly HashSet<string> ignoredDeviceIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private int lastMouseDx;
        private int lastMouseDy;
        private string activeCurveHandle;
        private Point curveDragStart;
        private double curveDragStartValue;
        private double curveDragStartSecondaryValue;
        private int lastCurveDragRenderTick;
        private readonly List<Point> lutWorkingPoints = new List<Point>();
        private int activeLutPointIndex = -1;
        private int selectedLutPointIndex = -1;
        private Point lutDragStartValue;
        private const int InitialRawInputBufferSize = 128;
        private const double DefaultChartInputMaximum = 40.0;
        private const double MinimumLutChartInputMaximum = 80.0;
        private const double MinimumLutPointGap = 0.001;
        private const int MaximumLutPoints = 64;
        private static readonly double[] LutChartZoomSteps = { 10, 20, 40, 80, 100, 150, 200, 300, 500, 1000 };
        private readonly Stack<List<Point>> lutUndoHistory = new Stack<List<Point>>();
        private readonly Stack<List<Point>> lutRedoHistory = new Stack<List<Point>>();

        private sealed class ThemePalette
        {
            public string Key;
            public string DisplayName;
            public readonly Dictionary<string, Color> Colors = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase);
        }

        private static readonly Dictionary<string, ThemePalette> ThemePalettes = CreateThemePalettes();
        private static readonly Dictionary<string, string> OriginalThemeRoles = CreateOriginalThemeRoles();

        private static readonly Dictionary<string, string> PortugueseText = new Dictionary<string, string>
        {
            { "Connected Devices", "Dispositivos conectados" },
            { "Read-only mouse detection; no driver settings are changed", "Detecção de mouse somente leitura; nenhuma configuração do driver é alterada" },
            { "Detect mice and associate profiles safely", "Detecte mouses e associe perfis com segurança" },
            { "Waiting for device scan", "Aguardando detecção de dispositivos" },
            { "Refresh Devices", "Atualizar dispositivos" },
            { "No mouse devices were detected.", "Nenhum dispositivo de mouse foi detectado." },
            { "Detection failed", "Falha na detecção" },
            { "Connected", "Conectado" },
            { "Uses default settings", "Usa configurações padrão" },
            { "Specific configuration found", "Configuração específica encontrada" },
            { "Device identifier", "Identificador do dispositivo" },
            { "Associate Profile", "Associar perfil" },
            { "Use Default", "Usar padrão" },
            { "Assigned profile", "Perfil associado" },
            { "Mouse profile assignment", "Associação de perfil do mouse" },
            { "A mouse associated with a profile only uses that assigned profile.", "Um mouse associado a um perfil utiliza somente o perfil atribuído a ele." },
            { "Checking the selected profile...", "Verificando o perfil selecionado..." },
            { "Device profile applied", "Perfil do dispositivo aplicado" },
            { "Device returned to default settings", "Dispositivo retornou às configurações padrão" },
            { "Device association was not applied", "A associação do dispositivo não foi aplicada" },
            { "Device Association", "Associação de dispositivo" },
            { "Show ignored devices", "Mostrar dispositivos ignorados" },
            { "Not a Mouse", "Não é mouse" },
            { "Restore Device", "Restaurar dispositivo" },
            { "Ignored in this app", "Ignorado neste aplicativo" },
            { "All detected devices are ignored.", "Todos os dispositivos detectados estão ignorados." },
            { "Profile Management", "Gerenciamento de perfis" },
            { "Create a clean profile or duplicate the selected profile", "Crie um perfil limpo ou duplique o perfil selecionado" },
            { "Create, duplicate or rename the selected profile", "Crie, duplique ou renomeie o perfil selecionado" },
            { "Create, duplicate, rename or delete profiles safely", "Crie, duplique, renomeie ou exclua perfis com segurança" },
            { "Manage and transfer profiles safely", "Gerencie e transfira perfis com segurança" },
            { "Selected profile", "Perfil selecionado" },
            { "New profile name", "Nome do novo perfil" },
            { "Create Clean Profile", "Criar perfil limpo" },
            { "Duplicate Selected", "Duplicar selecionado" },
            { "Rename Selected", "Renomear selecionado" },
            { "Replacement profile when deleting", "Perfil substituto ao excluir" },
            { "Delete Selected", "Excluir selecionado" },
            { "Export Selected", "Exportar selecionado" },
            { "Import Profile", "Importar perfil" },
            { "Profile created", "Perfil criado" },
            { "Profile duplicated", "Perfil duplicado" },
            { "Profile renamed", "Perfil renomeado" },
            { "Profile deleted", "Perfil excluído" },
            { "Profile exported", "Perfil exportado" },
            { "Profile export failed", "Falha ao exportar perfil" },
            { "Profile imported", "Perfil importado" },
            { "Profile import failed", "Falha ao importar perfil" },
            { "Unsupported profile file.", "Arquivo de perfil não compatível." },
            { "The imported profile is missing or invalid.", "O perfil importado está ausente ou é inválido." },
            { "This profile name already exists. Enter a different name in New profile name and import again.", "Este nome de perfil já existe. Informe outro nome em Nome do novo perfil e importe novamente." },
            { "Profile operation failed", "Falha na operação de perfil" },
            { "Profile name is required.", "O nome do perfil é obrigatório." },
            { "A profile with this name already exists.", "Já existe um perfil com este nome." },
            { "Profile name contains invalid characters.", "O nome do perfil contém caracteres inválidos." },
            { "The last profile cannot be deleted.", "O último perfil não pode ser excluído." },
            { "Select a replacement profile before deleting.", "Selecione um perfil substituto antes de excluir." },
            { "Smoothing & Stability", "Suavização e estabilidade" },
            { "Controls acceleration stability and abnormal speed spikes", "Controla a estabilidade da aceleração e picos anormais de velocidade" },
            { "Input Smoothing (ms)", "Suavização de entrada (ms)" },
            { "Sensitivity Smoothing (ms)", "Suavização da sensibilidade (ms)" },
            { "Output Smoothing (ms)", "Suavização de saída (ms)" },
            { "Input Speed Cap", "Limite da velocidade de entrada" },
            { "Visual Preview", "Prévia visual" },
            { "Illustrative preview — changing a value updates this view only.", "Prévia ilustrativa — alterar um valor atualiza somente esta visualização." },
            { "Raw input", "Entrada bruta" },
            { "Stabilized response", "Resposta estabilizada" },
            { "Input cap", "Limite de entrada" },
            { "Direction Preview", "Prévia direcional" },
            { "Relative output by direction. This preview does not modify the driver.", "Saída relativa por direção. Esta prévia não altera o driver." },
            { "Example: movement 8° above horizontal", "Exemplo: movimento 8° acima da horizontal" },
            { "Corrected to horizontal", "Corrigido para horizontal" },
            { "No correction at this angle", "Sem correção neste ângulo" },
            { "0 disables each option. Output smoothing can add input latency.", "0 desativa cada opção. A suavização de saída pode adicionar latência." },
            { "Apply Smoothing Settings", "Aplicar suavização" },
            { "Smoothing settings applied", "Configurações de suavização aplicadas" },
            { "Smoothing settings were not applied", "As configurações de suavização não foram aplicadas" },
            { "Smoothing values must be between 0 and 100 ms.", "Os valores de suavização devem estar entre 0 e 100 ms." },
            { "Input Speed Cap must be 0 or between 0.10 and 1000.00 counts/ms.", "O limite da velocidade de entrada deve ser 0 ou estar entre 0,10 e 1000,00 counts/ms." },
            { "Input speed calculation parameters were not found.", "Os parâmetros de cálculo da velocidade de entrada não foram encontrados." },
            { "Vertical Response", "Resposta vertical" },
            { "Axis Tuning", "Ajuste de eixos" },
            { "Directional Adjustments (Advanced)", "Ajustes direcionais (avançado)" },
            { "Optional separate tuning for left, right, up and down", "Ajustes opcionais separados para esquerda, direita, cima e baixo" },
            { "Directional sensitivity and vertical response", "Sensibilidade direcional e resposta vertical" },
            { "Directional controls not shown on Charts", "Controles direcionais não exibidos em Gráficos" },
            { "Base Y/X Ratio", "Proporção base Y/X" },
            { "Left / Right Ratio", "Proporção esquerda / direita" },
            { "Up / Down Ratio", "Proporção cima / baixo" },
            { "Rotation (degrees)", "Rotação (graus)" },
            { "Angle Snapping (degrees)", "Ajuste angular (graus)" },
            { "Values above 1.00 increase the named direction. Rotation and snapping are limited for safety.", "Valores acima de 1,00 aumentam a direção indicada. A rotação e o ajuste angular são limitados por segurança." },
            { "Values above 1.00 increase the named direction. Angle snapping is limited for safety.", "Valores acima de 1,00 aumentam a direção indicada. O ajuste angular é limitado por segurança." },
            { "Apply Axis Settings", "Aplicar ajustes de eixo" },
            { "Axis settings applied", "Ajustes de eixo aplicados" },
            { "Axis settings were not applied", "Os ajustes de eixo não foram aplicados" },
            { "Directional ratios must be between 0.10 and 10.00.", "As proporções direcionais devem estar entre 0,10 e 10,00." },
            { "Vertical Activation and Strength must be between 0.10 and 5.00.", "A Ativação vertical e a Intensidade vertical devem estar entre 0,10 e 5,00." },
            { "Rotation must be between -180 and 180 degrees.", "A rotação deve estar entre -180 e 180 graus." },
            { "Angle Snapping must be between 0 and 45 degrees.", "O ajuste angular deve estar entre 0 e 45 graus." },
            { "The selected profile was not found.", "O perfil selecionado não foi encontrado." },
            { "Charts", "Gráficos" },
            { "Advanced", "Avançado" },
            { "Themes", "Temas" },
            { "Appearance & Themes", "Aparência e temas" },
            { "Choose a visual style. This does not change mouse acceleration settings.", "Escolha um estilo visual. Isso não altera as configurações de aceleração do mouse." },
            { "Current theme: Dark Blue", "Tema atual: Azul escuro" },
            { "Dark Blue", "Azul escuro" },
            { "Dark", "Escuro" },
            { "Light", "Claro" },
            { "Midnight Purple", "Roxo meia-noite" },
            { "Emerald", "Esmeralda" },
            { "Deep navy surfaces with vivid blue accents", "Superfícies azul-marinho com detalhes em azul vivo" },
            { "Neutral black and graphite for fewer distractions", "Preto e grafite neutros para reduzir distrações" },
            { "Bright surfaces with clear contrast for daytime use", "Superfícies claras com bom contraste para uso durante o dia" },
            { "A deep purple style with softer highlights", "Um estilo roxo profundo com destaques mais suaves" },
            { "Dark green surfaces with an energetic accent", "Superfícies verde-escuras com um destaque vibrante" },
            { "Help", "Ajuda" },
            { "Help Center", "Central de ajuda" },
            { "Learn the essentials, solve common problems and find project resources.", "Aprenda o essencial, resolva problemas comuns e encontre recursos do projeto." },
            { "Getting Started", "Primeiros passos" },
            { "A safe first configuration in four steps", "Uma primeira configuração segura em quatro etapas" },
            { "Choose or create a profile", "Escolha ou crie um perfil" },
            { "Use the profile selector at the top. Device associations can be managed in Advanced.", "Use o seletor de perfil na parte superior. As associações de dispositivos podem ser gerenciadas em Avançado." },
            { "Set your base sensitivity", "Defina sua sensibilidade base" },
            { "Start with Sens Multiplier at 1.00 and select the curve that best matches the response you want.", "Comece com o Multiplicador de sensibilidade em 1,00 e selecione a curva que melhor corresponde à resposta desejada." },
            { "Adjust gradually and watch the graph", "Ajuste gradualmente e observe o gráfico" },
            { "Small changes are easier to evaluate. The mouse marker shows where your current movement reaches the curve.", "Pequenas alterações são mais fáceis de avaliar. O marcador do mouse mostra onde o movimento atual alcança a curva." },
            { "Save and apply", "Salve e aplique" },
            { "Changes only reach the driver after Save & Apply. Test the result before making another large adjustment.", "As mudanças só chegam ao driver após Salvar e aplicar. Teste o resultado antes de fazer outro ajuste grande." },
            { "Curve Guide", "Guia de curvas" },
            { "Choose a curve based on the behavior you want", "Escolha uma curva com base no comportamento desejado" },
            { "Smooth and progressive. Recommended as a comfortable starting point.", "Suave e progressiva. Recomendada como um ponto de partida confortável." },
            { "Precise mathematical control over rate, exponent, threshold and cap.", "Controle matemático preciso sobre taxa, expoente, limiar e limite." },
            { "Free point-by-point editing. The vertical value is the output-to-input ratio.", "Edição livre ponto a ponto. O valor vertical é a proporção entre saída e entrada." },
            { "Common Questions", "Dúvidas comuns" },
            { "Why did my change not affect the mouse?", "Por que minha alteração não afetou o mouse?" },
            { "Confirm that you pressed Save & Apply and that the mouse is using the selected profile. An associated mouse only uses its assigned profile.", "Confirme que você clicou em Salvar e aplicar e que o mouse está usando o perfil selecionado. Um mouse associado utiliza somente o perfil atribuído a ele." },
            { "Why does the LUT graph show a high value without making the mouse faster?", "Por que o gráfico LUT mostra um valor alto sem deixar o mouse mais rápido?" },
            { "The selected profile may not control that mouse, or the high point may be outside the speed you actually reach. Watch the live marker and profile assignment notice.", "O perfil selecionado pode não controlar esse mouse, ou o ponto alto pode estar fora da velocidade que você realmente alcança. Observe o marcador ao vivo e o aviso de associação de perfil." },
            { "Does closing the window disable acceleration?", "Fechar a janela desativa a aceleração?" },
            { "The close button hides the app in the notification area. Use the tray menu and choose Close (disable acceleration) to stop the driver effect.", "O botão de fechar oculta o aplicativo na área de notificação. Use o menu da bandeja e escolha Fechar (desativar aceleração) para interromper o efeito do driver." },
            { "Quick Actions", "Ações rápidas" },
            { "Documentation and project links", "Documentação e links do projeto" },
            { "Open Complete Guide", "Abrir guia completo" },
            { "Open FAQ", "Abrir perguntas frequentes" },
            { "Open GitHub Project", "Abrir projeto no GitHub" },
            { "View Releases", "Ver versões" },
            { "Application Status", "Status do aplicativo" },
            { "Snapshot taken when this page was opened", "Resumo atualizado quando esta página foi aberta" },
            { "Go to Charts", "Ir para Gráficos" },
            { "Open Driver & Recovery", "Abrir Driver e recuperação" },
            { "Safety Tips", "Dicas de segurança" },
            { "- Export important profiles before major experiments.", "- Exporte perfis importantes antes de grandes experimentos." },
            { "- Change one parameter at a time and test it.", "- Altere um parâmetro por vez e teste o resultado." },
            { "- Use Restore Defaults for a safe preview, then Save & Apply only if desired.", "- Use Restaurar padrões para uma prévia segura e depois Salvar e aplicar somente se desejar." },
            { "Unable to open help", "Não foi possível abrir a ajuda" },
            { "The requested help resource could not be found.", "O recurso de ajuda solicitado não foi encontrado." },
            { "Complete Guide", "Guia completo" },
            { "Frequently Asked Questions", "Perguntas frequentes" },
            { "Built-in documentation", "Documentação integrada" },
            { "This viewer keeps the documentation inside the application.", "Este visualizador mantém a documentação dentro do aplicativo." },
            { "Close Guide", "Fechar guia" },
            { "Application Updates", "Atualizações do aplicativo" },
            { "Automatically check for updates", "Verificar atualizações automaticamente" },
            { "Check for Updates", "Verificar atualizações" },
            { "What's New", "Novidades" },
            { "Updated successfully", "Atualizado com sucesso" },
            { "Your profiles and settings were preserved.", "Seus perfis e configurações foram preservados." },
            { "View release details", "Ver detalhes da versão" },
            { "Continue", "Continuar" },
            { "This update was installed successfully. Open the release details to see the complete list of changes.", "Esta atualização foi instalada com sucesso. Abra os detalhes da versão para ver a lista completa de mudanças." },
            { "Acceleration", "Aceleração" },
            { "Last (x, y): (0, 0)", "Último (x, y): (0, 0)" },
            { "Current", "Atual" },
            { "Lock", "Travar" },
            { "Sens Multiplier", "Multiplicador de sensibilidade" },
            { "Y / X Ratio", "Proporção Y / X" },
            { "Rotation", "Rotação" },
            { "Curve / Profile", "Curva / Perfil" },
            { "Natural", "Natural" },
            { "Natural Curve Parameters", "Parâmetros da curva Natural" },
            { "Smooth progressive curve with a configurable start, rise and ceiling", "Curva progressiva suave com início, subida e limite configuráveis" },
            { "Classic Curve Parameters", "Parâmetros da curva Clássica" },
            { "Quake-style curve with configurable rate, exponent, threshold and cap", "Curva no estilo Quake com taxa, expoente, limiar e limite configuráveis" },
            { "Mode-specific editor pending", "Editor específico do modo pendente" },
            { "Existing parameters are preserved when applying. A dedicated editor will be added in a separate tested stage.", "Os parâmetros existentes são preservados ao aplicar. Um editor dedicado será adicionado em uma etapa separada e testada." },
            { "No acceleration parameters", "Sem parâmetros de aceleração" },
            { "No Accel uses only the base sensitivity and directional settings. Curve parameters are not applied.", "Sem aceleração usa somente a sensibilidade base e os ajustes direcionais. Parâmetros de curva não são aplicados." },
            { "Classic", "Clássico" },
            { "Jump", "Salto" },
            { "Synchronous", "Síncrono" },
            { "Power", "Potência" },
            { "No Accel", "Sem aceleração" },
            { "Gain", "Ganho" },
            { "Acceleration Rate", "Taxa de aceleração" },
            { "Classic Exponent", "Expoente clássico" },
            { "Cap Mode", "Modo do limite" },
            { "Input & Output", "Entrada e saída" },
            { "Input Cap", "Limite de entrada" },
            { "Output Cap", "Limite de saída" },
            { "Decay Rate", "Taxa de decaimento" },
            { "Input Offset", "Deslocamento de entrada" },
            { "Limit", "Limite" },
            { "Vertical Activation", "Ativação vertical" },
            { "Starts vertical accel earlier", "Inicia a aceleração vertical mais cedo" },
            { "Vertical Accel Strength", "Intensidade da aceleração vertical" },
            { "Extra vertical curve range", "Aumenta a faixa da curva vertical" },
            { "Decimals: 1.05 or 1,05", "Decimais: 1.05 ou 1,05" },
            { "Apply", "Aplicar" },
            { "Reset", "Redefinir" },
            { "↻  Restore Defaults", "↻  Restaurar padrões" },
            { "Restore Defaults", "Restaurar padrões" },
            { "Sensitivity", "Sensibilidade" },
            { "✓  Save & Apply", "✓  Salvar e aplicar" },
            { "Save & Apply", "Salvar e aplicar" },
            { "Drag Natural handles, then press Save & Apply", "Arraste os controles Natural e depois clique em Salvar e aplicar" },
            { "Drag Classic handles, then press Save & Apply", "Arraste os controles Clássicos e depois clique em Salvar e aplicar" },
            { "Drag LUT points freely, then press Save & Apply", "Arraste livremente os pontos LUT e depois clique em Salvar e aplicar" },
            { "Convert this curve to LUT for free editing", "Converta esta curva para LUT para editar livremente" },
            { "Pending — press Save & Apply", "Pendente — clique em Salvar e aplicar" },
            { "Curve Start", "Início da curva" },
            { "Curve Rise", "Subida da curva" },
            { "Curve Limit", "Limite da curva" },
            { "Classic Start", "Início Clássico" },
            { "Classic Rate", "Taxa Clássica" },
            { "Classic Shape", "Formato Clássico" },
            { "Classic Cap", "Limite Clássico" },
            { "Convert to Free Edit (LUT)", "Converter para edição livre (LUT)" },
            { "Free Curve Editor (LUT)", "Editor de curva livre (LUT)" },
            { "Drag points in any direction. Values are saved only after Save & Apply.", "Arraste os pontos em qualquer direção. Os valores são salvos somente após Salvar e aplicar." },
            { "The final point controls where the curve ends.", "O ponto final controla onde a curva termina." },
            { "The final point controls where the curve ends. Input speeds above 40 counts/ms are supported.", "O ponto final controla onde a curva termina. Velocidades de entrada acima de 40 counts/ms são compatíveis." },
            { "Paste points as x,y;x,y. Input speeds above 40 counts/ms are supported.", "Cole os pontos como x,y;x,y. Velocidades de entrada acima de 40 counts/ms são compatíveis." },
            { "Use Typed Points", "Usar pontos digitados" },
            { "Values are stored as original x,y points; no ratio conversion is applied.", "Os valores são salvos como pontos x,y originais; nenhuma conversão de proporção é aplicada." },
            { "Undo", "Desfazer" },
            { "Redo", "Refazer" },
            { "Zoom In", "Ampliar" },
            { "Zoom Out", "Reduzir" },
            { "Chart View Range (counts/ms)", "Faixa de visualização do gráfico (counts/ms)" },
            { "0 uses the automatic LUT scale. This only changes the chart view; it does not change the driver or LUT points.", "0 usa a escala LUT automática. Isso altera somente a visualização; não muda o driver nem os pontos LUT." },
            { "Invalid LUT points. Use x,y;x,y with at least two points in ascending input-speed order.", "Pontos LUT inválidos. Use x,y;x,y com pelo menos dois pontos em velocidade de entrada crescente." },
            { "Typed LUT points loaded — press Save & Apply", "Pontos LUT digitados carregados — clique em Salvar e aplicar" },
            { "Final Level", "Nível final" },
            { "The LUT points could not be persisted correctly.", "Os pontos LUT não puderam ser salvos corretamente." },
            { "editable points", "pontos editáveis" },
            { "Add Point", "Adicionar ponto" },
            { "Remove Selected", "Remover selecionado" },
            { "Free Edit Conversion", "Conversão para edição livre" },
            { "The current curve will be converted to LUT points. Its shape will be preserved approximately, but the original mathematical mode will be replaced. Continue?", "A curva atual será convertida em pontos LUT. Seu formato será preservado aproximadamente, mas o modo matemático original será substituído. Continuar?" },
            { "Accelerated Sensitivity", "Sensibilidade acelerada" },
            { "Last Mouse Move", "Último movimento do mouse" },
            { "Ratio", "Proporção" },
            { "Output @ 10", "Saída @ 10" },
            { "Input Speed (counts/ms)", "Velocidade de entrada (counts/ms)" },
            { "Ratio of Output to Input", "Proporção entre saída e entrada" },
            { "Driver status:", "Status do driver:" },
            { "Input:", "Entrada:" },
            { "Output:", "Saída:" },
            { "Device & Input", "Dispositivo e entrada" },
            { "Default settings used for connected mouse devices", "Configurações padrão para os mouses conectados" },
            { "Mouse DPI", "DPI do mouse" },
            { "0 disables DPI normalization", "0 desativa a normalização de DPI" },
            { "Polling Rate (Hz)", "Taxa de polling (Hz)" },
            { "0 uses automatic detection; valid manual range 125–8000", "0 usa detecção automática; faixa manual válida 125–8000" },
            { "Use a constant interval based on polling rate", "Usar intervalo constante baseado na taxa de polling" },
            { "Disable acceleration for default devices", "Desativar aceleração nos dispositivos padrão" },
            { "DPI normalization changes the speed unit used by the curve. Polling rate should remain 0 unless automatic timing causes stutter. These settings do not change the acceleration formulas.", "A normalização de DPI altera a unidade de velocidade usada pela curva. Mantenha o polling em 0, exceto se a detecção automática causar travamentos. Estas opções não alteram as fórmulas de aceleração." },
            { "Apply Device Settings", "Aplicar configurações do dispositivo" },
            { "Driver Control", "Controle do driver" },
            { "Driver & Recovery", "Driver e recuperação" },
            { "Check the driver or reapply settings already saved on disk", "Verifique o driver ou reaplique as configurações já salvas no disco" },
            { "Not tested", "Não testado" },
            { "Test Driver Connection", "Testar conexão do driver" },
            { "Reapply Saved Configuration", "Reaplicar configuração salva" },
            { "Disable Acceleration", "Desativar aceleração" },
            { "Advanced — Stage 1", "Avançado — Etapa 1" },
            { "This first stage contains only device timing and safe driver controls. Axis tuning, smoothing and per-device profiles will be added and tested separately.", "Esta primeira etapa contém apenas temporização do dispositivo e controles seguros do driver. Ajustes de eixo, suavização e perfis por dispositivo serão adicionados e testados separadamente." },
            { "Ready", "Pronto" },
            { "Checking for updates...", "Verificando atualizações..." },
            { "Downloading update...", "Baixando atualização..." },
            { "Preparing installation...", "Preparando instalação..." },
            { "Active", "Ativo" },
            { "Disabled", "Desativado" },
            { "Configuration error", "Erro de configuração" },
            { "Apply failed", "Falha ao aplicar" },
            { "Connected — acceleration active", "Conectado — aceleração ativa" },
            { "Connected — acceleration disabled", "Conectado — aceleração desativada" },
            { "Connected — saved configuration reapplied", "Conectado — configuração salva reaplicada" },
            { "Device settings applied", "Configurações do dispositivo aplicadas" },
            { "Values reloaded from settings.json", "Valores recarregados do settings.json" },
            { "Device settings were not applied", "As configurações do dispositivo não foram aplicadas" },
            { "Driver communication failed", "Falha na comunicação com o driver" },
            { "Profile apply failed", "Falha ao aplicar o perfil" },
            { "Could not disable acceleration", "Não foi possível desativar a aceleração" },
            { "Open", "Abrir" },
            { "Close (disable acceleration)", "Fechar (desativar aceleração)" },
            { "Raw Accel is still active", "Raw Accel continua ativo" },
            { "Double-click to open or right-click to close.", "Clique duas vezes para abrir ou use o botão direito para fechar." },
            { "The modern interface uses the selected modern palette.", "A interface moderna usa a paleta moderna selecionada." },
            { "Unable to load the Raw Accel configuration.", "Não foi possível carregar a configuração do Raw Accel." },
            { "The program was not closed because it could not disable acceleration in the driver.", "O programa não foi encerrado porque não conseguiu desativar a aceleração no driver." },
            { "No configuration was applied.", "Nenhuma configuração foi aplicada." },
            { "Invalid value in {0}.", "Valor inválido em {0}." },
            { "{0} must be an integer.", "{0} deve ser um número inteiro." },
            { "{0} is outside the allowed range.", "{0} está fora do intervalo permitido." },
            { "Mouse DPI must be 0 or between 50 and 100000.", "O DPI do mouse deve ser 0 ou estar entre 50 e 100000." },
            { "Polling Rate must be 0 or between 125 and 8000 Hz.", "A taxa de polling deve ser 0 ou estar entre 125 e 8000 Hz." },
            { "Enter a Polling Rate to use a constant interval.", "Informe uma taxa de polling para usar intervalo constante." },
            { "The original engine rejected the configuration.", "O motor original recusou a configuração." },
            { "Could not start writer.exe.", "Não foi possível iniciar writer.exe." },
            { "The driver did not respond within the expected time.", "O driver não respondeu dentro do tempo esperado." }
            ,{ "Unable to connect the window to Raw Input.", "Não foi possível conectar a janela ao Raw Input." }
            ,{ "Windows rejected Raw Input registration.", "O Windows recusou o registro de Raw Input." }
            ,{ "No profiles were found in settings.json.", "Nenhum perfil foi encontrado em settings.json." }
            ,{ "defaultDeviceConfig was not found.", "defaultDeviceConfig não foi encontrado." }
            ,{ "The configuration was rejected by the original Raw Accel engine.", "A configuração foi recusada pelo motor original do Raw Accel." }
            ,{ "Classic parameters cannot be negative, and the exponent must be greater than zero.", "Os parâmetros Clássicos não podem ser negativos e o expoente deve ser maior que zero." }
        };

        private static readonly Dictionary<string, string> HelpTextEnglish = new Dictionary<string, string>
        {
            { "Connected Devices", "Lists mouse-capable HID interfaces using the original Raw Accel enumerator. Some keyboards also expose a mouse interface; use Not a Mouse to hide them locally. Refresh and ignore do not edit settings.json. Profile association requires confirmation, backup and complete validation." },
            { "Profile Management", "Create, duplicate, rename and delete profiles with complete validation and backups. Deleting requires a replacement profile for device associations. Export and import transfer only profile values and never include device IDs or local preferences." },
            { "Rename Selected", "Renames the profile currently selected at the top using the name entered in New profile name. Device associations are updated automatically. The curve values are not changed, and confirmation is required before saving." },
            { "Delete Selected", "Deletes the profile selected at the top. You must explicitly choose another profile as its replacement. Devices assigned to the deleted profile are moved to that replacement. The last remaining profile cannot be deleted." },
            { "Export Selected", "Saves only the selected profile in a portable Raw Accel Reimagined file. Device IDs, device associations and local preferences are never included. Exporting does not change settings.json or the driver." },
            { "Import Profile", "Loads a Raw Accel Reimagined profile file after complete validation. If its name already exists, enter a different name in New profile name before importing. Import creates a backup, never imports device IDs and requires confirmation before applying to the driver." },
            { "Input Smoothing (ms)", "Smooths the input values used to calculate mouse speed and acceleration. Higher half-life values reduce sensor noise but make acceleration react more slowly. Start between 1 and 3 ms; 0 disables it." },
            { "Sensitivity Smoothing (ms)", "Smooths rapid changes in the acceleration multiplier without directly averaging the final cursor movement. It can make transitions steadier with less latency than output smoothing. Start between 1 and 3 ms; 0 disables it." },
            { "Output Smoothing (ms)", "Averages the final mouse output. This can make movement look smoother, but it adds direct input latency and reduces the immediate connection to the mouse. Keep it at 0 for competitive aiming." },
            { "Input Speed Cap", "Limits the speed value used by the acceleration calculation to prevent abnormal sensor spikes from jumping far along the curve. 0 disables the cap. The unit is counts per millisecond." },
            { "Sens Multiplier", "Multiplies the final mouse output at every speed. 1.00 keeps the base sensitivity; 1.20 makes all movement about 20% faster." },
            { "Y / X Ratio", "Changes vertical sensitivity relative to horizontal sensitivity, equally for up and down. 1.05 makes vertical output about 5% faster." },
            { "Rotation", "Rotates the reference axes used by horizontal, vertical and directional adjustments. Keep it at 0 unless your natural mouse movement is tilted." },
            { "Curve / Profile", "Selects the mathematical acceleration curve. Natural and Classic have dedicated parameter editors. No Accel hides curve parameters. Jump, Synchronous and Power preserve their stored parameters until their dedicated editors are implemented." },
            { "Convert to Free Edit (LUT)", "Samples the curve currently visible and converts it to editable LUT points. This works from Natural, Classic, Jump, Synchronous, Power or LUT. Arbitrary point editing cannot remain mathematically Classic or Natural, so conversion requires confirmation and is not saved until Apply." },
            { "Gain", "When enabled, the selected shape is applied as gain—the rate at which output velocity changes—instead of directly as sensitivity. This can significantly change the feel of the same curve." },
            { "Decay Rate", "Controls how quickly the Natural curve rises toward its limit after acceleration begins. Higher values make the transition happen sooner and more aggressively." },
            { "Input Offset", "Sets the input speed threshold before acceleration begins. Below this speed, movement stays close to the base sensitivity." },
            { "Limit", "Sets the upper strength or ceiling approached by the acceleration curve. Higher values allow a larger difference between slow and fast movements." },
            { "Acceleration Rate", "Controls how strongly the Classic curve rises as mouse speed increases. Small changes can have a large effect when combined with a high exponent." },
            { "Classic Exponent", "Controls the mathematical shape of the Classic curve. 2.00 reproduces a linear-style rise; higher values make acceleration increase more sharply at high speed." },
            { "Cap Mode", "Chooses whether the Classic cap is defined by input speed, output ratio, or both. Input & Output lets the original engine reconcile both values." },
            { "Input Cap", "Sets the input speed at which the Classic curve stops adding acceleration. It is used according to the selected Cap Mode." },
            { "Output Cap", "Sets the maximum output ratio for the Classic curve. It is used according to the selected Cap Mode." },
            { "Vertical Activation", "Changes how quickly vertical movement advances through the acceleration curve. Above 1.00 makes vertical acceleration activate earlier; below 1.00 makes it activate later. It affects both up and down." },
            { "Vertical Accel Strength", "Scales only the accelerated part of vertical movement. Above 1.00 makes fast vertical movement gain more acceleration without directly increasing the base vertical sensitivity." },
            { "Mouse DPI", "Normalizes input speed using the physical DPI of the mouse. Set the real DPI to make profiles more consistent between mice; use 0 to disable normalization." },
            { "Polling Rate (Hz)", "Defines the expected mouse report rate. Leave it at 0 for automatic detection. Set a manual value only when automatic timing causes stutter or inconsistent acceleration." },
            { "Use a constant interval based on polling rate", "Forces calculations to use a fixed time interval derived from the configured polling rate. It requires a manual polling rate and is mainly a troubleshooting option." },
            { "Disable acceleration for default devices", "Prevents acceleration on devices that do not have a specific device profile. Enable it only when you want Raw Accel active exclusively on configured devices." },
            { "Test Driver Connection", "Checks whether the application can read the active configuration from the Raw Accel driver. It does not save or change your profile." },
            { "Reapply Saved Configuration", "Sends the configuration already stored in settings.json to the driver again. It does not save unsaved fields currently open on Charts. Use Save & Apply there when you change values." },
            { "Disable Acceleration", "Deactivates acceleration in the driver immediately. The saved profile remains available and can be applied again later." },
            { "Left / Right Ratio", "Changes leftward sensitivity relative to rightward sensitivity. 1.00 keeps both equal; 1.05 makes left movement about 5% faster than right." },
            { "Up / Down Ratio", "Changes upward sensitivity relative to downward sensitivity. 1.00 keeps both equal; 1.05 makes upward movement about 5% faster than downward movement." },
            { "Angle Snapping (degrees)", "Straightens movements that are close to the horizontal or vertical axes. 0 disables it; 1–3 is subtle; high values strongly correct the movement and can reduce free aim." }
        };

        private static readonly Dictionary<string, string> HelpTextPortuguese = new Dictionary<string, string>
        {
            { "Connected Devices", "Lista interfaces HID capazes de gerar movimentos de mouse usando o enumerador original do Raw Accel. Alguns teclados também expõem uma interface de mouse; use Não é mouse para ocultá-los localmente. Atualizar e ignorar não editam o settings.json. Associar perfil exige confirmação, backup e validação completa." },
            { "Profile Management", "Crie, duplique, renomeie e exclua perfis com validação completa e backups. Excluir exige um perfil substituto para as associações de dispositivos. Exportar e importar transferem somente os valores do perfil, sem IDs de dispositivos ou preferências locais." },
            { "Rename Selected", "Renomeia o perfil escolhido no topo usando o texto informado em Nome do novo perfil. As associações de dispositivos são atualizadas automaticamente. Os valores da curva não são alterados e uma confirmação é exigida antes de salvar." },
            { "Delete Selected", "Exclui o perfil escolhido no topo. Você deve selecionar explicitamente outro perfil como substituto. Dispositivos associados ao perfil excluído são movidos para o substituto. O último perfil restante não pode ser excluído." },
            { "Export Selected", "Salva somente o perfil selecionado em um arquivo portátil do Raw Accel Reimagined. IDs e associações de dispositivos e preferências locais nunca são incluídos. Exportar não altera o settings.json nem o driver." },
            { "Import Profile", "Carrega um arquivo de perfil do Raw Accel Reimagined após validação completa. Se o nome já existir, informe outro nome em Nome do novo perfil antes de importar. A importação cria backup, nunca importa IDs de dispositivos e exige confirmação antes de aplicar ao driver." },
            { "Input Smoothing (ms)", "Suaviza os valores de entrada usados para calcular a velocidade e a aceleração do mouse. Tempos maiores reduzem ruídos do sensor, mas fazem a aceleração reagir mais lentamente. Comece entre 1 e 3 ms; 0 desativa." },
            { "Sensitivity Smoothing (ms)", "Suaviza mudanças rápidas no multiplicador de aceleração sem calcular uma média direta do movimento final. Pode estabilizar as transições com menos latência que a suavização de saída. Comece entre 1 e 3 ms; 0 desativa." },
            { "Output Smoothing (ms)", "Calcula uma média da saída final do mouse. O movimento pode parecer mais suave, mas isso adiciona latência direta e reduz a resposta imediata. Mantenha em 0 para jogos competitivos." },
            { "Input Speed Cap", "Limita a velocidade usada no cálculo da aceleração para impedir que picos anormais do sensor avancem demais pela curva. 0 desativa o limite. A unidade é counts por milissegundo." },
            { "Sens Multiplier", "Multiplica a saída final do mouse em qualquer velocidade. 1,00 mantém a sensibilidade base; 1,20 deixa todos os movimentos aproximadamente 20% mais rápidos." },
            { "Y / X Ratio", "Altera a sensibilidade vertical em relação à horizontal, igualmente para cima e para baixo. 1,05 deixa a saída vertical aproximadamente 5% mais rápida." },
            { "Rotation", "Gira os eixos de referência usados nos ajustes horizontais, verticais e direcionais. Mantenha em 0, exceto se o movimento natural da sua mão for inclinado." },
            { "Curve / Profile", "Seleciona a curva matemática de aceleração. Natural e Clássico possuem editores de parâmetros dedicados. Sem aceleração oculta os parâmetros da curva. Salto, Síncrono e Potência preservam seus valores até receberem editores dedicados." },
            { "Convert to Free Edit (LUT)", "Amostra a curva atualmente visível e a converte em pontos LUT editáveis. Funciona a partir de Natural, Clássico, Salto, Síncrono, Potência ou LUT. Uma edição arbitrária não pode continuar matematicamente Clássica ou Natural, por isso a conversão exige confirmação e só é salva após Aplicar." },
            { "Gain", "Quando ativado, o formato selecionado é aplicado como ganho — a taxa de mudança da velocidade de saída — em vez de ser aplicado diretamente como sensibilidade. Isso pode mudar bastante a sensação da mesma curva." },
            { "Decay Rate", "Controla a rapidez com que a curva Natural sobe em direção ao limite após o início da aceleração. Valores maiores tornam a transição mais rápida e agressiva." },
            { "Input Offset", "Define a velocidade de entrada necessária para a aceleração começar. Abaixo dessa velocidade, o movimento permanece próximo da sensibilidade base." },
            { "Limit", "Define a força máxima ou o teto aproximado pela curva de aceleração. Valores maiores permitem uma diferença maior entre movimentos lentos e rápidos." },
            { "Acceleration Rate", "Controla a intensidade com que a curva Clássica sobe conforme a velocidade do mouse aumenta. Pequenas alterações podem causar grande efeito quando combinadas com um expoente alto." },
            { "Classic Exponent", "Controla o formato matemático da curva Clássica. 2,00 reproduz uma subida do tipo linear; valores maiores concentram mais aceleração nas velocidades altas." },
            { "Cap Mode", "Escolhe se o limite Clássico será definido pela velocidade de entrada, pela proporção de saída ou por ambos. Entrada e saída permite que o motor original concilie os dois valores." },
            { "Input Cap", "Define a velocidade de entrada na qual a curva Clássica para de adicionar aceleração. É usado conforme o Modo do limite selecionado." },
            { "Output Cap", "Define a proporção máxima de saída da curva Clássica. É usado conforme o Modo do limite selecionado." },
            { "Vertical Activation", "Muda a rapidez com que o movimento vertical avança pela curva de aceleração. Acima de 1,00 faz a aceleração vertical começar antes; abaixo de 1,00 faz começar depois. Afeta igualmente cima e baixo." },
            { "Vertical Accel Strength", "Multiplica somente a parte acelerada do movimento vertical. Acima de 1,00 adiciona mais aceleração aos movimentos verticais rápidos sem aumentar diretamente a sensibilidade vertical base." },
            { "Mouse DPI", "Normaliza a velocidade de entrada usando o DPI físico do mouse. Informe o DPI real para tornar os perfis mais consistentes entre mouses; use 0 para desativar a normalização." },
            { "Polling Rate (Hz)", "Define a taxa esperada de envio de dados do mouse. Mantenha em 0 para detecção automática. Use um valor manual somente se a temporização automática causar travamentos ou aceleração inconsistente." },
            { "Use a constant interval based on polling rate", "Força os cálculos a usarem um intervalo fixo derivado da taxa de polling configurada. Exige uma taxa manual e serve principalmente para solucionar problemas." },
            { "Disable acceleration for default devices", "Impede a aceleração em dispositivos que não possuem um perfil específico. Ative somente se quiser usar o Raw Accel exclusivamente nos dispositivos configurados." },
            { "Test Driver Connection", "Verifica se o aplicativo consegue ler a configuração ativa do driver Raw Accel. Esse teste não salva nem altera o perfil." },
            { "Reapply Saved Configuration", "Envia novamente ao driver a configuração que já está armazenada no settings.json. Não salva campos ainda não aplicados na página Gráficos. Quando alterar valores, use Salvar e aplicar nessa página." },
            { "Disable Acceleration", "Desativa imediatamente a aceleração no driver. O perfil salvo continua disponível e pode ser aplicado novamente depois." },
            { "Left / Right Ratio", "Altera a sensibilidade para a esquerda em relação à direita. 1,00 mantém os dois lados iguais; 1,05 deixa o movimento para a esquerda aproximadamente 5% mais rápido." },
            { "Up / Down Ratio", "Altera a sensibilidade para cima em relação à sensibilidade para baixo. 1,00 mantém as duas direções iguais; 1,05 deixa o movimento para cima aproximadamente 5% mais rápido." },
            { "Angle Snapping (degrees)", "Endireita movimentos próximos dos eixos horizontal ou vertical. 0 desativa; 1–3 produz uma correção leve; valores altos corrigem fortemente o movimento e podem prejudicar a mira livre." }
        };

        private const int WM_INPUT = 0x00FF;
        private const uint RID_INPUT = 0x10000003;
        private const uint RIM_TYPEMOUSE = 0;
        private const uint RIDEV_INPUTSINK = 0x00000100;

        [StructLayout(LayoutKind.Sequential)]
        private struct RAWINPUTDEVICE
        {
            public ushort usUsagePage;
            public ushort usUsage;
            public uint dwFlags;
            public IntPtr hwndTarget;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RAWINPUTHEADER
        {
            public uint dwType;
            public uint dwSize;
            public IntPtr hDevice;
            public IntPtr wParam;
        }

        private sealed class DetectedMouseDevice
        {
            public string DisplayName;
            public string HardwareId;
            public string DevicePath;
            public bool HasSpecificConfiguration;
            public string ConfiguredProfile;
            public bool IsIgnored;
        }

        private sealed class DeviceAssociationContext
        {
            public DetectedMouseDevice Device;
            public ComboBox ProfileSelector;
        }

        private static ThemePalette CreatePalette(string key, string name, string background, string chrome, string surface,
            string card, string control, string chart, string border, string grid, string text, string subtext,
            string muted, string accent, string accentHover, string accentSoft, string hover)
        {
            ThemePalette palette = new ThemePalette { Key = key, DisplayName = name };
            palette.Colors["Background"] = ParseColor(background);
            palette.Colors["Chrome"] = ParseColor(chrome);
            palette.Colors["Surface"] = ParseColor(surface);
            palette.Colors["Card"] = ParseColor(card);
            palette.Colors["Control"] = ParseColor(control);
            palette.Colors["Chart"] = ParseColor(chart);
            palette.Colors["Border"] = ParseColor(border);
            palette.Colors["Grid"] = ParseColor(grid);
            palette.Colors["Text"] = ParseColor(text);
            palette.Colors["Subtext"] = ParseColor(subtext);
            palette.Colors["Muted"] = ParseColor(muted);
            palette.Colors["Accent"] = ParseColor(accent);
            palette.Colors["AccentHover"] = ParseColor(accentHover);
            palette.Colors["AccentSoft"] = ParseColor(accentSoft);
            palette.Colors["Hover"] = ParseColor(hover);
            return palette;
        }

        private static Dictionary<string, ThemePalette> CreateThemePalettes()
        {
            Dictionary<string, ThemePalette> palettes = new Dictionary<string, ThemePalette>(StringComparer.OrdinalIgnoreCase);
            palettes["dark-blue"] = CreatePalette("dark-blue", "Dark Blue", "#07111F", "#081321", "#0B1627", "#0E1A2C", "#111D31", "#0D182A", "#22334D", "#253752", "#E7EDF6", "#CBD5E5", "#93A2B8", "#1594FB", "#1DA2FF", "#112844", "#17304E");
            palettes["dark"] = CreatePalette("dark", "Dark", "#0F1013", "#121318", "#15171B", "#191B20", "#22252B", "#14161A", "#30333A", "#343842", "#F0F2F5", "#C8CDD6", "#8E96A4", "#8D9AAF", "#AAB5C8", "#272B33", "#30343C");
            palettes["light"] = CreatePalette("light", "Light", "#E9EEF5", "#FFFFFF", "#F3F6FA", "#FFFFFF", "#E8EDF4", "#F7F9FC", "#CAD3DF", "#D6DEE8", "#172033", "#35435A", "#66758A", "#1976D2", "#2196F3", "#D8EAFB", "#DCE8F7");
            palettes["midnight"] = CreatePalette("midnight", "Midnight Purple", "#0C0915", "#100C1B", "#130E20", "#171126", "#211831", "#151022", "#35294D", "#3D3057", "#F0EAFB", "#D4C8E8", "#9A8CAD", "#9B7BFF", "#B49CFF", "#2D2047", "#332652");
            palettes["emerald"] = CreatePalette("emerald", "Emerald", "#071511", "#091B16", "#0A1D17", "#0C211A", "#112B23", "#0D241D", "#214A3D", "#285649", "#E8F5F0", "#C7DED6", "#88A89D", "#27C98B", "#45DDA2", "#123D30", "#164737");
            return palettes;
        }

        private static Dictionary<string, string> CreateOriginalThemeRoles()
        {
            Dictionary<string, string> roles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            AddThemeAliases(roles, "Background", "#07111F");
            AddThemeAliases(roles, "Chrome", "#081321");
            AddThemeAliases(roles, "Surface", "#0B1627");
            AddThemeAliases(roles, "Card", "#0E1A2C", "#101D31", "#0B1728", "#0C1728");
            AddThemeAliases(roles, "Control", "#111D31");
            AddThemeAliases(roles, "Chart", "#0D182A");
            AddThemeAliases(roles, "Border", "#22334D", "#26364E", "#293A55", "#263A58", "#20334F", "#263751", "#31547B", "#6B4933");
            AddThemeAliases(roles, "Grid", "#253752", "#1B2B42", "#263852");
            AddThemeAliases(roles, "Text", "#E7EDF6", "#F5F8FC", "#DDE7F5", "#DCE6F4", "#DDE6F4", "#FFFFFF");
            AddThemeAliases(roles, "Subtext", "#CBD5E5", "#B9C6D8", "#AAB7CA", "#A8B4C7");
            AddThemeAliases(roles, "Muted", "#94A2B8", "#93A2B8", "#8FA0B8", "#8391A7", "#8291A8", "#718198", "#7C8CA3", "#8F9CB0");
            AddThemeAliases(roles, "Accent", "#1594FB", "#0B8FF5");
            AddThemeAliases(roles, "AccentHover", "#1DA2FF", "#9DCFFF", "#174C78");
            AddThemeAliases(roles, "AccentSoft", "#112844", "#12538A", "#173B60");
            AddThemeAliases(roles, "Hover", "#17304E");
            return roles;
        }

        private static void AddThemeAliases(Dictionary<string, string> roles, string role, params string[] colors)
        {
            foreach (string color in colors) roles[NormalizeColor(ParseColor(color))] = role;
        }

        private static Color ParseColor(string value)
        {
            return (Color)ColorConverter.ConvertFromString(value);
        }

        private static string NormalizeColor(Color color)
        {
            return color.R.ToString("X2", CultureInfo.InvariantCulture) + color.G.ToString("X2", CultureInfo.InvariantCulture) + color.B.ToString("X2", CultureInfo.InvariantCulture);
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterRawInputDevices([In] RAWINPUTDEVICE[] devices, uint count, uint size);

        [DllImport("user32.dll")]
        private static extern uint GetRawInputData(IntPtr rawInput, uint command, IntPtr data, ref uint size, uint headerSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr minimumWorkingSetSize, IntPtr maximumWorkingSetSize);

        public MainWindow()
        {
            InitializeComponent();
            AppVersionText.Text = "v" + UpdateService.CurrentVersionText;
            InitializeTrayIcon();
            rootDirectory = FindRootDirectory();
            settingsPath = IOPath.Combine(rootDirectory, "settings.json");
            string exampleSettingsPath = IOPath.Combine(rootDirectory, "settings.example.json");
            if (!File.Exists(settingsPath) && File.Exists(exampleSettingsPath))
                File.Copy(exampleSettingsPath, settingsPath);
            Loaded += MainWindow_Loaded;
        }

        private void InitializeTrayIcon()
        {
            trayIcon = new WinForms.NotifyIcon();
            try
            {
                trayIcon.Icon = Drawing.Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName);
            }
            catch
            {
                trayIcon.Icon = Drawing.SystemIcons.Application;
            }
            trayIcon.Text = "Raw Accel Reimagined";
            trayIcon.Visible = true;

            WinForms.ContextMenuStrip menu = new WinForms.ContextMenuStrip();
            trayOpenItem = new WinForms.ToolStripMenuItem("Open");
            trayOpenItem.Font = new Drawing.Font(trayOpenItem.Font, Drawing.FontStyle.Bold);
            trayOpenItem.Click += delegate { Dispatcher.BeginInvoke(new Action(ShowFromTray)); };
            trayExitItem = new WinForms.ToolStripMenuItem("Close (disable acceleration)");
            trayExitItem.Click += delegate { Dispatcher.BeginInvoke(new Action(ExitFromTray)); };
            menu.Items.Add(trayOpenItem);
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add(trayExitItem);
            trayIcon.ContextMenuStrip = menu;
            trayIcon.MouseDoubleClick += delegate(object sender, WinForms.MouseEventArgs args)
            {
                if (args.Button == WinForms.MouseButtons.Left)
                    Dispatcher.BeginInvoke(new Action(ShowFromTray));
            };
        }

        private string FindRootDirectory()
        {
            DirectoryInfo current = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (current != null)
            {
                if (File.Exists(IOPath.Combine(current.FullName, "writer.exe")) &&
                    (File.Exists(IOPath.Combine(current.FullName, "settings.json")) ||
                     File.Exists(IOPath.Combine(current.FullName, "settings.example.json"))))
                    return current.FullName;
                current = current.Parent;
            }
            return new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory).FullName;
        }

        private string T(string english)
        {
            if (String.IsNullOrEmpty(english)) return english;
            string trimmed = english.Trim();
            string translated;
            if (currentLanguage == "pt-BR")
            {
                if (PortugueseText.TryGetValue(trimmed, out translated))
                    return english.Substring(0, english.IndexOf(trimmed, StringComparison.Ordinal)) + translated;
                foreach (KeyValuePair<string, string> item in PortugueseText)
                    if (trimmed.EndsWith(item.Key, StringComparison.Ordinal))
                        return english.Substring(0, english.Length - item.Key.Length) + item.Value;
            }
            else
            {
                foreach (KeyValuePair<string, string> item in PortugueseText)
                {
                    if (trimmed == item.Value)
                        return english.Substring(0, english.IndexOf(trimmed, StringComparison.Ordinal)) + item.Key;
                    if (trimmed.EndsWith(item.Value, StringComparison.Ordinal))
                        return english.Substring(0, english.Length - item.Value.Length) + item.Key;
                }
            }
            return english;
        }

        private void HelpInfo_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            string key = button == null ? String.Empty : Convert.ToString(button.Tag);
            string message;
            Dictionary<string, string> catalog = currentLanguage == "pt-BR" ? HelpTextPortuguese : HelpTextEnglish;
            if (String.IsNullOrEmpty(key) || !catalog.TryGetValue(key, out message))
                message = currentLanguage == "pt-BR" ? "Nenhuma explicação está disponível para esta função." : "No explanation is available for this function.";
            string title = (currentLanguage == "pt-BR" ? "Sobre " : "About ") + T(key);
            MessageBox.Show(this, message, title, MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void TranslateVisualTree(DependencyObject element)
        {
            if (element == null) return;
            TextBlock textBlock = element as TextBlock;
            if (textBlock != null) textBlock.Text = T(textBlock.Text);
            ContentControl contentControl = element as ContentControl;
            if (contentControl != null && contentControl.Content is string)
                contentControl.Content = T((string)contentControl.Content);
            foreach (object child in LogicalTreeHelper.GetChildren(element))
            {
                DependencyObject dependencyChild = child as DependencyObject;
                if (dependencyChild != null) TranslateVisualTree(dependencyChild);
            }
        }

        private void ApplyLanguage()
        {
            TranslateVisualTree(this);
            UpdateVersionLabels();
            UpdateLastMoveText();
            if (ChartZoomInButton != null) ChartZoomInButton.ToolTip = T("Zoom In");
            if (ChartZoomOutButton != null) ChartZoomOutButton.ToolTip = T("Zoom Out");
            if (trayOpenItem != null) trayOpenItem.Text = currentLanguage == "pt-BR" ? "Abrir" : "Open";
            if (trayExitItem != null) trayExitItem.Text = currentLanguage == "pt-BR" ? "Fechar (desativar aceleração)" : "Close (disable acceleration)";
            DrawChart();
            UpdateCurveEditor();
            UpdateManagedProfileSource();
            if (IsLoaded && settings != null && DetectedDevicesPanel != null) RefreshConnectedDevices();
            UpdateThemeSelection();
            UpdateNavigationAppearance();
            UpdateProfileAssignmentNotice();
            DrawSmoothingPreview();
            DrawAxisPreview();
            UpdateHelpStatus();
        }

        private Color ThemeColor(string role)
        {
            ThemePalette palette;
            if (!ThemePalettes.TryGetValue(currentTheme, out palette)) palette = ThemePalettes["dark-blue"];
            Color color;
            return palette.Colors.TryGetValue(role, out color) ? color : Colors.Transparent;
        }

        private void SetThemeResource(string key, string role)
        {
            Resources[key] = new SolidColorBrush(ThemeColor(role));
        }

        private string ResolveThemeRole(Color color)
        {
            ThemePalette active;
            if (ThemePalettes.TryGetValue(currentTheme, out active))
            {
                foreach (KeyValuePair<string, Color> entry in active.Colors)
                    if (entry.Value.R == color.R && entry.Value.G == color.G && entry.Value.B == color.B) return entry.Key;
            }
            string role;
            if (OriginalThemeRoles.TryGetValue(NormalizeColor(color), out role)) return role;
            foreach (ThemePalette palette in ThemePalettes.Values)
                foreach (KeyValuePair<string, Color> entry in palette.Colors)
                    if (entry.Value.R == color.R && entry.Value.G == color.G && entry.Value.B == color.B) return entry.Key;
            return null;
        }

        private Brush ConvertThemeBrush(Brush brush)
        {
            SolidColorBrush solid = brush as SolidColorBrush;
            if (solid == null) return brush;
            string role = ResolveThemeRole(solid.Color);
            if (String.IsNullOrEmpty(role)) return brush;
            Color target = ThemeColor(role);
            target.A = solid.Color.A;
            return new SolidColorBrush(target);
        }

        private void ApplyThemeToVisualTree(DependencyObject element)
        {
            if (element == null) return;
            FrameworkElement frameworkElement = element as FrameworkElement;
            if (frameworkElement != null && String.Equals(Convert.ToString(frameworkElement.Tag), "ThemePreview", StringComparison.Ordinal)) return;

            Control control = element as Control;
            if (control != null)
            {
                control.SetCurrentValue(Control.ForegroundProperty, ConvertThemeBrush(control.Foreground));
            }
            TextBlock text = element as TextBlock;
            if (text != null) text.SetCurrentValue(TextBlock.ForegroundProperty, ConvertThemeBrush(text.Foreground));
            Shape shape = element as Shape;
            if (shape != null)
            {
                shape.SetCurrentValue(Shape.FillProperty, ConvertThemeBrush(shape.Fill));
                shape.SetCurrentValue(Shape.StrokeProperty, ConvertThemeBrush(shape.Stroke));
            }

            int count = VisualTreeHelper.GetChildrenCount(element);
            for (int i = 0; i < count; i++) ApplyThemeToVisualTree(VisualTreeHelper.GetChild(element, i));
        }

        private void ApplyTheme(string themeKey, bool savePreference)
        {
            if (!ThemePalettes.ContainsKey(themeKey)) themeKey = "dark-blue";
            currentTheme = themeKey;
            SetThemeResource("BackgroundBrush", "Background");
            SetThemeResource("SurfaceBrush", "Surface");
            SetThemeResource("CardBrush", "Card");
            SetThemeResource("CardAltBrush", "Card");
            SetThemeResource("BorderBrush", "Border");
            SetThemeResource("MutedBrush", "Muted");
            SetThemeResource("AccentBrush", "Accent");
            SetThemeResource("TextBrush", "Text");
            SetThemeResource("ControlBrush", "Control");
            SetThemeResource("ControlBorderBrush", "Border");
            SetThemeResource("HoverBrush", "Hover");
            SetThemeResource("AccentHoverBrush", "AccentHover");
            SetThemeResource("AccentSoftBrush", "AccentSoft");
            SetThemeResource("ChromeBrush", "Chrome");
            SetThemeResource("ChartBrush", "Chart");
            SetThemeResource("GridBrush", "Grid");
            ApplyThemeToVisualTree(this);
            UpdateNavigationAppearance();
            UpdateThemeSelection();
            if (IsLoaded && settings != null) DrawChart();
            if (savePreference) SaveReimaginedPreferences();
        }

        private void ThemeChoice_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            string key = button == null ? null : Convert.ToString(button.Tag);
            if (!String.IsNullOrEmpty(key)) ApplyTheme(key, true);
        }

        private void UpdateThemeSelection()
        {
            if (CurrentThemeText == null) return;
            ThemePalette palette;
            if (!ThemePalettes.TryGetValue(currentTheme, out palette)) palette = ThemePalettes["dark-blue"];
            CurrentThemeText.Text = (currentLanguage == "pt-BR" ? "Tema atual: " : "Current theme: ") + T(palette.DisplayName);
            Button[] buttons = { DarkBlueThemeButton, DarkThemeButton, LightThemeButton, MidnightThemeButton, EmeraldThemeButton };
            foreach (Button button in buttons)
            {
                if (button == null) continue;
                bool selected = String.Equals(Convert.ToString(button.Tag), currentTheme, StringComparison.OrdinalIgnoreCase);
                button.BorderThickness = selected ? new Thickness(2) : new Thickness(1);
                button.BorderBrush = new SolidColorBrush(selected ? ThemeColor("Accent") : ThemeColor("Border"));
            }
        }

        private void InitializeLanguageSelector()
        {
            changingLanguage = true;
            try
            {
                for (int i = 0; i < LanguageBox.Items.Count; i++)
                {
                    ComboBoxItem item = LanguageBox.Items[i] as ComboBoxItem;
                    if (item != null && String.Equals(Convert.ToString(item.Tag), currentLanguage, StringComparison.OrdinalIgnoreCase))
                    {
                        LanguageBox.SelectedIndex = i;
                        break;
                    }
                }
                if (LanguageBox.SelectedIndex < 0) LanguageBox.SelectedIndex = 0;
            }
            finally
            {
                changingLanguage = false;
            }
            ApplyLanguage();
        }

        private void LanguageBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (changingLanguage || LanguageBox.SelectedItem == null) return;
            ComboBoxItem item = LanguageBox.SelectedItem as ComboBoxItem;
            if (item == null) return;
            string language = Convert.ToString(item.Tag);
            if (String.IsNullOrEmpty(language) || language == currentLanguage) return;
            currentLanguage = language;
            SaveReimaginedPreferences();
            ApplyLanguage();
        }

        private void UpdateVersionLabels()
        {
            if (AppVersionText != null) AppVersionText.Text = "v" + UpdateService.CurrentVersionText;
            if (InstalledVersionText != null)
                InstalledVersionText.Text = (currentLanguage == "pt-BR" ? "Versão instalada: " : "Installed version: ") +
                    UpdateService.CurrentVersionText + (currentLanguage == "pt-BR" ? " • Canal estável" : " • Stable channel");
            UpdateHelpStatus();
        }

        private void UpdateHelpStatus()
        {
            if (HelpVersionBadge == null) return;
            string version = UpdateService.CurrentVersionText;
            string selectedProfile = ProfileBox == null || ProfileBox.SelectedItem == null
                ? "—"
                : Convert.ToString(ProfileBox.SelectedItem);
            string driverState = DriverStatus == null || String.IsNullOrWhiteSpace(DriverStatus.Text)
                ? T("Not tested")
                : DriverStatus.Text;

            HelpVersionBadge.Text = (currentLanguage == "pt-BR" ? "Versão " : "Version ") + version;
            HelpInstalledVersionText.Text = (currentLanguage == "pt-BR" ? "Versão instalada: " : "Installed version: ") + version;
            HelpSelectedProfileText.Text = (currentLanguage == "pt-BR" ? "Perfil selecionado: " : "Selected profile: ") + selectedProfile;
            HelpDriverStatusText.Text = (currentLanguage == "pt-BR" ? "Status do driver: " : "Driver status: ") + driverState;
        }

        private void AutoUpdateCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (AutoUpdateCheckBox == null) return;
            autoCheckUpdates = AutoUpdateCheckBox.IsChecked == true;
            if (IsLoaded && !String.IsNullOrEmpty(rootDirectory)) SaveReimaginedPreferences();
        }

        private async void CheckForUpdatesOnStartup()
        {
            if (!autoCheckUpdates) return;
            await Task.Delay(1800);
            await CheckForUpdatesAsync(false);
        }

        private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
        {
            await CheckForUpdatesAsync(true);
        }

        private async Task CheckForUpdatesAsync(bool manual)
        {
            if (updateCheckRunning) return;
            updateCheckRunning = true;
            if (CheckUpdatesButton != null)
            {
                CheckUpdatesButton.IsEnabled = false;
                CheckUpdatesButton.Content = T("Checking for updates...");
            }
            if (InstalledVersionText != null) InstalledVersionText.Text = T("Checking for updates...");

            try
            {
                UpdateInfo update = await UpdateService.GetLatestReleaseAsync();
                if (update == null || update.Version.CompareTo(UpdateService.CurrentVersion) <= 0)
                {
                    UpdateVersionLabels();
                    if (manual)
                    {
                        string currentMessage = currentLanguage == "pt-BR"
                            ? "Você já está usando a versão mais recente: " + UpdateService.CurrentVersionText + "."
                            : "You are already using the latest version: " + UpdateService.CurrentVersionText + ".";
                        MessageBox.Show(this, currentMessage, "Raw Accel Reimagined", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    return;
                }

                string versionText = UpdateService.FormatVersion(update.Version);
                if (InstalledVersionText != null)
                    InstalledVersionText.Text = (currentLanguage == "pt-BR" ? "Atualização disponível: " : "Update available: ") + versionText;

                string notes = String.IsNullOrWhiteSpace(update.ReleaseNotes) ? String.Empty : update.ReleaseNotes.Trim();
                if (notes.Length > 900) notes = notes.Substring(0, 900) + "…";
                string question = currentLanguage == "pt-BR"
                    ? "A versão " + versionText + " está disponível.\n\nDeseja baixar e instalar agora? O programa será fechado e aberto novamente. Seus perfis e configurações pessoais serão preservados."
                    : "Version " + versionText + " is available.\n\nDownload and install it now? The application will close and reopen. Your profiles and personal settings will be preserved.";
                if (!String.IsNullOrEmpty(notes)) question += "\n\n" + notes;

                if (MessageBox.Show(this, question, "Raw Accel Reimagined", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;

                if (CheckUpdatesButton != null) CheckUpdatesButton.Content = T("Downloading update...");
                Progress<int> progress = new Progress<int>(percentage =>
                {
                    if (InstalledVersionText != null)
                        InstalledVersionText.Text = T("Downloading update...") + " " + percentage.ToString(CultureInfo.InvariantCulture) + "%";
                });
                UpdateDownload download = await UpdateService.DownloadAsync(update, progress);
                if (InstalledVersionText != null) InstalledVersionText.Text = T("Preparing installation...");
                StartUpdateInstaller(download.PackagePath, update);
            }
            catch (Exception ex)
            {
                UpdateVersionLabels();
                if (manual)
                {
                    string failure = currentLanguage == "pt-BR"
                        ? "Não foi possível verificar ou baixar a atualização.\n\n" + ex.Message
                        : "The update could not be checked or downloaded.\n\n" + ex.Message;
                    MessageBox.Show(this, failure, "Raw Accel Reimagined", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            finally
            {
                updateCheckRunning = false;
                if (CheckUpdatesButton != null)
                {
                    CheckUpdatesButton.IsEnabled = true;
                    CheckUpdatesButton.Content = T("Check for Updates");
                }
            }
        }

        private void StartUpdateInstaller(string packagePath, UpdateInfo update)
        {
            string installedUpdater = IOPath.Combine(rootDirectory, "RawAccelUpdater.exe");
            if (!File.Exists(installedUpdater))
                throw new FileNotFoundException(currentLanguage == "pt-BR"
                    ? "O componente RawAccelUpdater.exe não foi encontrado."
                    : "RawAccelUpdater.exe was not found.", installedUpdater);

            string temporaryDirectory = IOPath.Combine(IOPath.GetTempPath(), "RawAccelReimagined-Updater-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temporaryDirectory);
            string temporaryUpdater = IOPath.Combine(temporaryDirectory, "RawAccelUpdater.exe");
            File.Copy(installedUpdater, temporaryUpdater, true);

            string version = UpdateService.FormatVersion(update.Version);
            SavePendingUpdateAnnouncement(update);
            string normalizedRoot = new DirectoryInfo(rootDirectory).FullName;
            string arguments = "--package " + WindowsCommandLine.QuoteArgument(packagePath) +
                " --target " + WindowsCommandLine.QuoteArgument(normalizedRoot) +
                " --pid " + Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture) +
                " --launch " + WindowsCommandLine.QuoteArgument("RawAccelReimagined.exe") +
                " --version " + WindowsCommandLine.QuoteArgument(version);
            Process.Start(new ProcessStartInfo(temporaryUpdater, arguments)
            {
                WorkingDirectory = temporaryDirectory,
                UseShellExecute = true
            });

            allowApplicationExit = true;
            if (trayIcon != null) trayIcon.Visible = false;
            Close();
        }

        private static string GetUpdateAnnouncementPath()
        {
            return IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "RawAccelReimagined", "pending-update-announcement.json");
        }

        private static void SavePendingUpdateAnnouncement(UpdateInfo update)
        {
            try
            {
                string path = GetUpdateAnnouncementPath();
                Directory.CreateDirectory(IOPath.GetDirectoryName(path));
                string notes = update.ReleaseNotes ?? String.Empty;
                if (notes.Length > 30000) notes = notes.Substring(0, 30000);
                JObject announcement = new JObject();
                announcement["version"] = UpdateService.FormatVersion(update.Version);
                announcement["releaseName"] = update.ReleaseName ?? String.Empty;
                announcement["releaseNotes"] = notes;
                announcement["releaseUrl"] = update.ReleaseUrl ?? String.Empty;
                announcement["savedUtc"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                string temporaryPath = path + ".tmp";
                File.WriteAllText(temporaryPath, announcement.ToString(Formatting.Indented));
                if (File.Exists(path)) File.Delete(path);
                File.Move(temporaryPath, path);
            }
            catch
            {
                // Release notes are optional and must never prevent a verified update.
            }
        }

        private void ShowUpdatedConfirmation()
        {
            string argument = Environment.GetCommandLineArgs().FirstOrDefault(value => value.StartsWith("--updated=", StringComparison.OrdinalIgnoreCase));
            if (String.IsNullOrEmpty(argument)) return;
            string version = argument.Substring("--updated=".Length).Trim('"');
            string releaseNotes = String.Empty;
            string releaseUrl = String.Empty;
            string announcementPath = GetUpdateAnnouncementPath();
            try
            {
                if (File.Exists(announcementPath) && new FileInfo(announcementPath).Length <= 131072)
                {
                    JObject announcement = JObject.Parse(File.ReadAllText(announcementPath));
                    if (String.Equals(announcement.Value<string>("version"), version, StringComparison.OrdinalIgnoreCase))
                    {
                        releaseNotes = announcement.Value<string>("releaseNotes") ?? String.Empty;
                        releaseUrl = announcement.Value<string>("releaseUrl") ?? String.Empty;
                    }
                }
            }
            catch
            {
                releaseNotes = String.Empty;
                releaseUrl = String.Empty;
            }
            finally
            {
                try { if (File.Exists(announcementPath)) File.Delete(announcementPath); }
                catch { }
            }

            string bundledNotes;
            string bundledUrl;
            if (TryLoadBundledReleaseNotes(version, out bundledNotes, out bundledUrl))
            {
                releaseNotes = bundledNotes;
                releaseUrl = bundledUrl;
            }

            ShowWhatsNew(version, releaseNotes, releaseUrl);
        }

        private bool TryLoadBundledReleaseNotes(string version, out string releaseNotes, out string releaseUrl)
        {
            releaseNotes = String.Empty;
            releaseUrl = String.Empty;
            try
            {
                string path = IOPath.Combine(rootDirectory, "release-notes.json");
                if (!File.Exists(path) || new FileInfo(path).Length > 131072) return false;
                JObject document = JObject.Parse(File.ReadAllText(path));
                if (!String.Equals(document.Value<string>("version"), version, StringComparison.OrdinalIgnoreCase)) return false;
                JObject localizedNotes = document["notes"] as JObject;
                if (localizedNotes == null) return false;
                JArray selectedNotes = localizedNotes[currentLanguage == "pt-BR" ? "pt-BR" : "en"] as JArray;
                if (selectedNotes == null || selectedNotes.Count == 0) return false;
                releaseNotes = String.Join("\n", selectedNotes.Values<string>()
                    .Where(note => !String.IsNullOrWhiteSpace(note))
                    .Select(note => "- " + note.Trim()).ToArray());
                releaseUrl = document.Value<string>("releaseUrl") ?? String.Empty;
                return !String.IsNullOrWhiteSpace(releaseNotes);
            }
            catch
            {
                releaseNotes = String.Empty;
                releaseUrl = String.Empty;
                return false;
            }
        }

        private void ShowWhatsNew(string version, string releaseNotes, string releaseUrl)
        {
            whatsNewReleaseUrl = IsTrustedReleaseUrl(releaseUrl) ? releaseUrl : String.Empty;
            WhatsNewTitle.Text = T("What's New");
            WhatsNewSubtitle.Text = currentLanguage == "pt-BR"
                ? "Versão " + version + " instalada com sucesso"
                : "Version " + version + " installed successfully";
            WhatsNewVersion.Text = "v" + version;
            WhatsNewNotes.Text = String.IsNullOrWhiteSpace(releaseNotes)
                ? T("This update was installed successfully. Open the release details to see the complete list of changes.")
                : FormatReleaseNotes(releaseNotes);
            WhatsNewReleaseButton.Visibility = String.IsNullOrEmpty(whatsNewReleaseUrl) ? Visibility.Collapsed : Visibility.Visible;
            WhatsNewOverlay.Visibility = Visibility.Visible;
            Activate();
        }

        private static string FormatReleaseNotes(string releaseNotes)
        {
            string text = releaseNotes.Replace("\r\n", "\n").Replace('\r', '\n');
            text = Regex.Replace(text, @"!\[[^\]]*\]\([^\)]+\)", String.Empty);
            text = Regex.Replace(text, @"\[([^\]]+)\]\([^\)]+\)", "$1");
            text = Regex.Replace(text, @"`([^`]+)`", "$1");
            List<string> lines = new List<string>();
            foreach (string sourceLine in text.Split('\n'))
            {
                string line = sourceLine.TrimEnd();
                string trimmed = line.TrimStart();
                if (trimmed.StartsWith("---", StringComparison.Ordinal)) continue;
                if (trimmed.StartsWith("#", StringComparison.Ordinal))
                    line = trimmed.TrimStart('#').Trim();
                else if (trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed.StartsWith("* ", StringComparison.Ordinal))
                    line = "• " + trimmed.Substring(2).Trim();
                else if (trimmed.StartsWith("> ", StringComparison.Ordinal))
                    line = trimmed.Substring(2).Trim();
                lines.Add(line);
            }
            return String.Join("\n", lines).Trim();
        }

        private static bool IsTrustedReleaseUrl(string value)
        {
            Uri uri;
            return Uri.TryCreate(value, UriKind.Absolute, out uri) &&
                String.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
                String.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase) &&
                uri.AbsolutePath.StartsWith("/diskcell/Raw-Accel-Reimagined/", StringComparison.OrdinalIgnoreCase);
        }

        private void CloseWhatsNew_Click(object sender, RoutedEventArgs e)
        {
            WhatsNewOverlay.Visibility = Visibility.Collapsed;
        }

        private void WhatsNewRelease_Click(object sender, RoutedEventArgs e)
        {
            if (!IsTrustedReleaseUrl(whatsNewReleaseUrl)) return;
            Process.Start(new ProcessStartInfo(whatsNewReleaseUrl) { UseShellExecute = true });
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                LoadGuiPreferences();
                ApplyTheme(currentTheme, false);
                LoadSettings(null);
                LoadAdvancedSettings();
                if (AutoUpdateCheckBox != null) AutoUpdateCheckBox.IsChecked = autoCheckUpdates;
                UpdateVersionLabels();
                DriverStatus.Text = T("Ready");
                InputRateText.Text = " " + pollRate.ToString(CultureInfo.InvariantCulture) + " Hz";
                OutputRateText.Text = " " + pollRate.ToString(CultureInfo.InvariantCulture) + " Hz";
                InitializeLanguageSelector();
                InitializeRawInput();
            }
            catch (Exception ex)
            {
                DriverStatus.Text = T("Configuration error");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(255, 59, 78));
                MessageBox.Show(T("Unable to load the Raw Accel configuration.") + "\n\n" + ex.Message,
                    "Raw Accel Reimagined", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            ShowUpdatedConfirmation();
            CheckForUpdatesOnStartup();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!allowApplicationExit)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            if (windowSource != null) windowSource.RemoveHook(WindowMessageHook);
            ReleaseRawInputBuffer();
            if (trayIcon != null)
            {
                trayIcon.Visible = false;
                if (trayIcon.ContextMenuStrip != null) trayIcon.ContextMenuStrip.Dispose();
                trayIcon.Dispose();
            }
            base.OnClosed(e);
        }

        private void HideToTray()
        {
            if (WindowState != WindowState.Minimized) stateBeforeTray = WindowState;
            ShowInTaskbar = false;
            Hide();
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(TrimProcessWorkingSet));
            if (!trayMessageShown && trayIcon != null)
            {
                trayMessageShown = true;
                trayIcon.BalloonTipTitle = T("Raw Accel is still active");
                trayIcon.BalloonTipText = T("Double-click to open or right-click to close.");
                trayIcon.BalloonTipIcon = WinForms.ToolTipIcon.Info;
                trayIcon.ShowBalloonTip(3500);
            }
        }

        private static void TrimProcessWorkingSet()
        {
            try
            {
                using (Process process = Process.GetCurrentProcess())
                    SetProcessWorkingSetSize(process.Handle, new IntPtr(-1), new IntPtr(-1));
            }
            catch
            {
                // Memory trimming is an optional optimization and must never affect tray behavior.
            }
        }

        private void ShowFromTray()
        {
            ShowInTaskbar = true;
            Show();
            WindowState = stateBeforeTray == WindowState.Minimized ? WindowState.Normal : stateBeforeTray;
            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
        }

        private void ExitFromTray()
        {
            try
            {
                if (trayIcon != null) trayIcon.Text = currentLanguage == "pt-BR" ? "Raw Accel - desativando..." : "Raw Accel - disabling...";
                DriverConfig.Deactivate();
                allowApplicationExit = true;
                if (trayIcon != null) trayIcon.Visible = false;
                Close();
            }
            catch (Exception ex)
            {
                if (trayIcon != null) trayIcon.Text = "Raw Accel Reimagined";
                ShowFromTray();
                MessageBox.Show(T("The program was not closed because it could not disable acceleration in the driver.") + "\n\n" + ex.Message,
                    "Raw Accel Reimagined", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void InitializeRawInput()
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;
            windowSource = HwndSource.FromHwnd(handle);
            if (windowSource == null) throw new InvalidOperationException(T("Unable to connect the window to Raw Input."));
            windowSource.AddHook(WindowMessageHook);
            RAWINPUTDEVICE[] devices = new RAWINPUTDEVICE[1];
            devices[0].usUsagePage = 0x01;
            devices[0].usUsage = 0x02;
            devices[0].dwFlags = RIDEV_INPUTSINK;
            devices[0].hwndTarget = handle;
            if (!RegisterRawInputDevices(devices, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE))))
                throw new InvalidOperationException(T("Windows rejected Raw Input registration."));
        }

        private IntPtr WindowMessageHook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == WM_INPUT) ProcessRawMouseInput(lParam);
            return IntPtr.Zero;
        }

        private void ProcessRawMouseInput(IntPtr rawInputHandle)
        {
            uint size = 0;
            uint headerSize = (uint)Marshal.SizeOf(typeof(RAWINPUTHEADER));
            if (GetRawInputData(rawInputHandle, RID_INPUT, IntPtr.Zero, ref size, headerSize) == UInt32.MaxValue || size < headerSize + 24) return;
            EnsureRawInputBuffer((int)size);
            IntPtr pointer = rawInputBufferHandle.AddrOfPinnedObject();
            if (GetRawInputData(rawInputHandle, RID_INPUT, pointer, ref size, headerSize) == UInt32.MaxValue) return;
            RAWINPUTHEADER header = (RAWINPUTHEADER)Marshal.PtrToStructure(pointer, typeof(RAWINPUTHEADER));
            if (header.dwType != RIM_TYPEMOUSE) return;
            int offset = (int)headerSize;
            int dx = BitConverter.ToInt32(rawInputBuffer, offset + 12);
            int dy = BitConverter.ToInt32(rawInputBuffer, offset + 16);
            uint extra = BitConverter.ToUInt32(rawInputBuffer, offset + 20);
            if (dx == 0 && dy == 0) return;
            HandleMousePacket(dx, dy, extra);
        }

        private void EnsureRawInputBuffer(int requiredSize)
        {
            if (rawInputBuffer != null && rawInputBuffer.Length >= requiredSize) return;
            ReleaseRawInputBuffer();
            rawInputBuffer = new byte[Math.Max(InitialRawInputBufferSize, requiredSize)];
            rawInputBufferHandle = GCHandle.Alloc(rawInputBuffer, GCHandleType.Pinned);
        }

        private void ReleaseRawInputBuffer()
        {
            if (rawInputBufferHandle.IsAllocated) rawInputBufferHandle.Free();
            rawInputBuffer = null;
        }

        private void HandleMousePacket(int dx, int dy, uint extraInformation)
        {
            long now = Stopwatch.GetTimestamp();
            if (lastRawTimestamp == 0)
            {
                lastRawTimestamp = now;
                return;
            }
            double elapsedMs = (now - lastRawTimestamp) * 1000.0 / Stopwatch.Frequency;
            lastRawTimestamp = now;
            if (elapsedMs <= 0 || elapsedMs > 100) elapsedMs = 1000.0 / Math.Max(125, pollRate);

            double packetOutputSpeed = Math.Sqrt((double)dx * dx + (double)dy * dy) / elapsedMs;
            if (!hasSmoothedSpeed)
            {
                smoothedOutputSpeed = packetOutputSpeed;
                hasSmoothedSpeed = true;
            }
            else smoothedOutputSpeed = smoothedOutputSpeed * 0.72 + packetOutputSpeed * 0.28;

            double directInputSpeed = 0;
            double directRatio = 0;
            bool hasOriginalPacket = TryReadOriginalPacket(extraInformation, elapsedMs, packetOutputSpeed, out directInputSpeed, out directRatio);
            if (hasOriginalPacket)
            {
                smoothedInputSpeed = smoothedInputSpeed <= 0 ? directInputSpeed : smoothedInputSpeed * 0.72 + directInputSpeed * 0.28;
            }

            lastMouseDx = dx;
            lastMouseDy = dy;
            UpdateLastMoveText();
            if ((now - lastMarkerTimestamp) * 1000.0 / Stopwatch.Frequency < 14) return;
            lastMarkerTimestamp = now;

            if (hasOriginalPacket)
            {
                lastMarkerInputSpeed = smoothedInputSpeed;
                lastMarkerRatio = CurveRatioAt(lastMarkerInputSpeed);
            }
            else
            {
                FindCurvePositionFromOutput(smoothedOutputSpeed, out lastMarkerInputSpeed, out lastMarkerRatio);
            }
            hasMouseMarker = true;
            PositionMouseMarker();
        }

        private void UpdateLastMoveText()
        {
            string label = currentLanguage == "pt-BR" ? "Último" : "Last";
            LastMoveText.Text = label + " (x, y): (" + lastMouseDx.ToString(CultureInfo.InvariantCulture) + ", " + lastMouseDy.ToString(CultureInfo.InvariantCulture) + ")";
        }

        private bool TryReadOriginalPacket(uint extra, double elapsedMs, double outputSpeed, out double inputSpeed, out double ratio)
        {
            inputSpeed = 0;
            ratio = 0;
            if (extra == 0 || displayedCurve.Count < 2) return false;
            short originalX = unchecked((short)(extra & 0xFFFF));
            short originalY = unchecked((short)((extra >> 16) & 0xFFFF));
            double magnitude = Math.Sqrt((double)originalX * originalX + (double)originalY * originalY);
            if (magnitude < 0.5) return false;
            inputSpeed = magnitude / elapsedMs;
            if (inputSpeed <= 0 || inputSpeed > Math.Max(160, chartXMax * 2.0)) return false;
            ratio = outputSpeed / inputSpeed;
            double expected = CurveRatioAt(inputSpeed);
            return ratio > 0 && Math.Abs(ratio - expected) <= Math.Max(0.75, expected * 0.55);
        }

        private void FindCurvePositionFromOutput(double outputSpeed, out double inputSpeed, out double ratio)
        {
            CurveMath.FindCurvePositionFromOutput(displayedCurve, chartXMax, outputSpeed, out inputSpeed, out ratio);
        }

        private double CurveRatioAt(double inputSpeed)
        {
            return CurveMath.CurveRatioAt(displayedCurve, chartXMax, inputSpeed);
        }

        private void LoadGuiPreferences()
        {
            string path = IOPath.Combine(rootDirectory, ".config");
            JObject gui = File.Exists(path) ? JObject.Parse(File.ReadAllText(path)) : new JObject();
            if (gui["DPI"] != null) displayDpi = gui["DPI"].Value<int>();
            if (gui["PollRate"] != null) pollRate = gui["PollRate"].Value<int>();

            string reimaginedPath = IOPath.Combine(rootDirectory, ".reimagined.config");
            bool hasReimaginedPreferences = File.Exists(reimaginedPath);
            JObject reimagined = hasReimaginedPreferences
                ? JObject.Parse(File.ReadAllText(reimaginedPath))
                : new JObject();
            JToken language = reimagined["Language"] ?? gui["Language"];
            if (language != null && language.ToString() == "pt-BR") currentLanguage = "pt-BR";
            JToken theme = reimagined["Theme"] ?? gui["Theme"];
            if (theme != null && ThemePalettes.ContainsKey(theme.ToString())) currentTheme = theme.ToString();
            JToken autoUpdates = reimagined["AutoCheckUpdates"] ?? gui["AutoCheckUpdates"];
            if (autoUpdates != null && autoUpdates.Type == JTokenType.Boolean) autoCheckUpdates = autoUpdates.Value<bool>();
            double savedChartRange;
            if (TryReadJsonDouble(reimagined["LutChartViewRange"], out savedChartRange) && savedChartRange >= 0 && savedChartRange <= 1000)
                manualLutChartInputMaximum = savedChartRange;
            ignoredDeviceIds.Clear();
            JArray ignored = (reimagined["IgnoredDeviceIds"] ?? gui["IgnoredDeviceIds"]) as JArray;
            if (ignored != null)
                foreach (JToken id in ignored)
                    if (!String.IsNullOrWhiteSpace(id.ToString())) ignoredDeviceIds.Add(id.ToString());
            if (!hasReimaginedPreferences && (language != null || ignored != null || theme != null)) SaveReimaginedPreferences();
        }

        private void LoadSettings(string profileToSelect)
        {
            loading = true;
            try
            {
                settings = ReadSettingsWithRecovery();
                JArray profiles = settings["profiles"] as JArray;
                if (profiles == null || profiles.Count == 0) throw new InvalidDataException(T("No profiles were found in settings.json."));

                ProfileBox.Items.Clear();
                int selected = 0;
                for (int i = 0; i < profiles.Count; i++)
                {
                    string name = profiles[i]["name"] == null ? "Profile " + (i + 1) : profiles[i]["name"].ToString();
                    ProfileBox.Items.Add(name);
                    if (!String.IsNullOrEmpty(profileToSelect) && name == profileToSelect) selected = i;
                }
                ProfileBox.SelectedIndex = selected;
                LoadProfile(selected);
            }
            finally
            {
                loading = false;
            }
        }

        private JObject ReadSettingsWithRecovery()
        {
            return SettingsStore.ReadSettingsWithRecovery(
                settingsPath,
                IOPath.Combine(rootDirectory, "backups", "modern-ui"),
                delegate(string backupPath, Exception loadError)
                {
                    CrashReporter.Log("settings.json could not be read; restored from backup: " + backupPath, loadError);
                });
        }

        private void LoadProfile(int index)
        {
            JArray profiles = settings["profiles"] as JArray;
            if (profiles == null || index < 0 || index >= profiles.Count) return;
            JObject profile = (JObject)profiles[index];
            JObject accel = (JObject)profile["Whole or horizontal accel parameters"];
            JObject domain = (JObject)profile["Stretches domain for horizontal vs vertical inputs"];
            JObject range = (JObject)profile["Stretches accel range for horizontal vs vertical inputs"];

            double sens = GetDouble(profile, "Output DPI", 1000) / 1000.0;
            double ratio = GetDouble(profile, "Y/X output DPI ratio (vertical sens multiplier)", 1);
            double rotation = GetDouble(profile, "Degrees of rotation", 0);
            double decay = GetDouble(accel, "decayRate", 1);
            double offset = GetDouble(accel, "inputOffset", 0);
            double limit = GetDouble(accel, "limit", 0);
            double classicAcceleration = GetDouble(accel, "acceleration", 0.005);
            double classicExponent = GetDouble(accel, "exponentClassic", 2);
            JObject cap = accel == null ? null : accel["Cap / Jump"] as JObject;
            double classicCapInput = GetDouble(cap, "x", 15);
            double classicCapOutput = GetDouble(cap, "y", 1.5);
            double anisotropy = domain == null ? 1 : GetDouble(domain, "y", 1);
            double verticalRange = range == null ? 1 : GetDouble(range, "y", 1);

            SensBox.Text = FormatNumber(sens);
            RatioBox.Text = FormatNumber(ratio);
            RotationBox.Text = FormatNumber(rotation);
            DecayBox.Text = FormatNumber(decay);
            OffsetBox.Text = FormatNumber(offset);
            LimitBox.Text = FormatNumber(limit);
            ClassicAccelerationBox.Text = FormatFlexibleNumber(classicAcceleration);
            ClassicExponentBox.Text = FormatNumber(classicExponent);
            ClassicOffsetBox.Text = FormatNumber(offset);
            ClassicCapInputBox.Text = FormatNumber(classicCapInput);
            ClassicCapOutputBox.Text = FormatNumber(classicCapOutput);
            AnisotropyBox.Text = FormatNumber(anisotropy);
            VerticalRangeBox.Text = FormatNumber(verticalRange);
            SensCurrent.Text = FormatNumber(sens);
            RatioCurrent.Text = FormatNumber(ratio);
            RotationCurrent.Text = FormatNumber(rotation);
            DecayCurrent.Text = FormatNumber(decay);
            OffsetCurrent.Text = FormatNumber(offset);
            LimitCurrent.Text = FormatNumber(limit);
            ClassicAccelerationCurrent.Text = FormatFlexibleNumber(classicAcceleration);
            ClassicExponentCurrent.Text = FormatNumber(classicExponent);
            ClassicOffsetCurrent.Text = FormatNumber(offset);
            ClassicCapInputCurrent.Text = FormatNumber(classicCapInput);
            ClassicCapOutputCurrent.Text = FormatNumber(classicCapOutput);
            GainToggle.IsChecked = accel != null && accel["Gain / Velocity"] != null && accel["Gain / Velocity"].Value<bool>();
            ClassicGainToggle.IsChecked = GainToggle.IsChecked;
            SelectClassicCapMode(accel == null || accel["Cap mode"] == null ? "output" : accel["Cap mode"].ToString());

            string mode = accel == null || accel["mode"] == null ? "natural" : accel["mode"].ToString();
            LoadLutWorkingPoints(accel, mode, profile["name"] == null ? null : profile["name"].ToString());
            SelectMode(mode);
            UpdateCurveEditor();
            StatRatio.Text = ratio.ToString("0.00", CultureInfo.InvariantCulture);
            StatDpi.Text = displayDpi.ToString(CultureInfo.InvariantCulture);
            UpdateManagedProfileSource();
            UpdateProfileAssignmentNotice();
            DrawChart();
        }

        private void UpdateManagedProfileSource()
        {
            if (ManagedProfileSourceText == null) return;
            string selected = ProfileBox == null || ProfileBox.SelectedItem == null ? "—" : ProfileBox.SelectedItem.ToString();
            ManagedProfileSourceText.Text = T("Selected profile") + ": " + selected;
            if (ReplacementProfileBox == null || settings == null) return;
            string previousReplacement = ReplacementProfileBox.SelectedItem == null ? null : ReplacementProfileBox.SelectedItem.ToString();
            ReplacementProfileBox.Items.Clear();
            JArray profiles = settings["profiles"] as JArray;
            if (profiles != null)
            {
                foreach (JObject profile in profiles.OfType<JObject>())
                {
                    string name = profile["name"] == null ? null : profile["name"].ToString();
                    if (!String.IsNullOrWhiteSpace(name) && !String.Equals(name, selected, StringComparison.Ordinal))
                        ReplacementProfileBox.Items.Add(name);
                }
            }
            int previousIndex = String.IsNullOrEmpty(previousReplacement) ? -1 : ReplacementProfileBox.Items.IndexOf(previousReplacement);
            ReplacementProfileBox.SelectedIndex = previousIndex >= 0 ? previousIndex : (ReplacementProfileBox.Items.Count > 0 ? 0 : -1);
            if (DeleteProfileButton != null) DeleteProfileButton.IsEnabled = ReplacementProfileBox.Items.Count > 0;
        }

        private void UpdateProfileAssignmentNotice()
        {
            if (ProfileAssignmentNotice == null || ProfileAssignmentStatus == null || settings == null ||
                ProfileBox == null || ProfileBox.SelectedItem == null) return;

            string selectedProfile = ProfileBox.SelectedItem.ToString();
            List<Tuple<string, string>> associations = new List<Tuple<string, string>>();
            JArray devices = settings["devices"] as JArray;
            if (devices != null)
            {
                foreach (JObject device in devices.OfType<JObject>())
                {
                    string assignedProfile = device["profile"] == null ? String.Empty : device["profile"].ToString();
                    if (String.IsNullOrWhiteSpace(assignedProfile)) continue;
                    string deviceName = device["name"] == null ? String.Empty : device["name"].ToString();
                    if (String.IsNullOrWhiteSpace(deviceName))
                        deviceName = device["id"] == null ? "Mouse" : device["id"].ToString();
                    associations.Add(Tuple.Create(deviceName, assignedProfile));
                }
            }

            List<string> controlledDevices = associations
                .Where(item => String.Equals(item.Item2, selectedProfile, StringComparison.OrdinalIgnoreCase))
                .Select(item => item.Item1).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (controlledDevices.Count > 0)
            {
                ProfileAssignmentStatus.Text = currentLanguage == "pt-BR"
                    ? "Este perfil controla: " + String.Join(", ", controlledDevices) + "."
                    : "This profile controls: " + String.Join(", ", controlledDevices) + ".";
                ProfileAssignmentNotice.BorderBrush = new SolidColorBrush(Color.FromRgb(32, 197, 107));
                ProfileAssignmentStatus.Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107));
                return;
            }

            List<Tuple<string, string>> otherAssociations = associations
                .Where(item => !String.Equals(item.Item2, selectedProfile, StringComparison.OrdinalIgnoreCase)).ToList();
            if (otherAssociations.Count == 1)
            {
                Tuple<string, string> association = otherAssociations[0];
                ProfileAssignmentStatus.Text = currentLanguage == "pt-BR"
                    ? "O mouse \"" + association.Item1 + "\" usa o perfil \"" + association.Item2 + "\". Alterações em \"" + selectedProfile + "\" não terão efeito nele."
                    : "Mouse \"" + association.Item1 + "\" uses profile \"" + association.Item2 + "\". Changes to \"" + selectedProfile + "\" will not affect it.";
                ProfileAssignmentNotice.BorderBrush = new SolidColorBrush(Color.FromRgb(255, 188, 82));
                ProfileAssignmentStatus.Foreground = new SolidColorBrush(Color.FromRgb(255, 188, 82));
                return;
            }
            if (otherAssociations.Count > 1)
            {
                ProfileAssignmentStatus.Text = currentLanguage == "pt-BR"
                    ? otherAssociations.Count.ToString(CultureInfo.InvariantCulture) + " mouses usam outros perfis. Alterações em \"" + selectedProfile + "\" não terão efeito neles."
                    : otherAssociations.Count.ToString(CultureInfo.InvariantCulture) + " mice use other profiles. Changes to \"" + selectedProfile + "\" will not affect them.";
                ProfileAssignmentNotice.BorderBrush = new SolidColorBrush(Color.FromRgb(255, 188, 82));
                ProfileAssignmentStatus.Foreground = new SolidColorBrush(Color.FromRgb(255, 188, 82));
                return;
            }

            bool isDefaultProfile = ProfileBox.SelectedIndex == 0;
            ProfileAssignmentStatus.Text = currentLanguage == "pt-BR"
                ? (isDefaultProfile
                    ? "Este é o perfil padrão usado por mouses sem uma associação específica."
                    : "Nenhum mouse está associado a este perfil; suas alterações não afetarão um mouse atribuído a outro perfil.")
                : (isDefaultProfile
                    ? "This is the default profile used by mice without a specific association."
                    : "No mouse is associated with this profile; its changes will not affect a mouse assigned to another profile.");
            ProfileAssignmentNotice.BorderBrush = new SolidColorBrush(ThemeColor("Accent"));
            ProfileAssignmentStatus.Foreground = new SolidColorBrush(ThemeColor("AccentHover"));
        }

        private static double GetDouble(JObject obj, string key, double fallback)
        {
            if (obj == null || obj[key] == null) return fallback;
            try
            {
                return obj[key].Value<double>();
            }
            catch
            {
                double result;
                string text = obj[key].ToString().Trim().Replace(',', '.');
                return Double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out result) ? result : fallback;
            }
        }

        private static string FormatNumber(double value)
        {
            return value.ToString("0.00", CultureInfo.InvariantCulture);
        }

        private static string FormatFlexibleNumber(double value)
        {
            return value.ToString("0.#####", CultureInfo.InvariantCulture);
        }

        private void SelectClassicCapMode(string mode)
        {
            if (ClassicCapModeBox == null) return;
            for (int index = 0; index < ClassicCapModeBox.Items.Count; index++)
            {
                ComboBoxItem item = ClassicCapModeBox.Items[index] as ComboBoxItem;
                if (item != null && String.Equals(Convert.ToString(item.Tag), mode, StringComparison.OrdinalIgnoreCase))
                {
                    ClassicCapModeBox.SelectedIndex = index;
                    return;
                }
            }
            ClassicCapModeBox.SelectedIndex = 2;
        }

        private string SelectedClassicCapMode()
        {
            ComboBoxItem item = ClassicCapModeBox == null ? null : ClassicCapModeBox.SelectedItem as ComboBoxItem;
            string value = item == null ? null : Convert.ToString(item.Tag);
            return String.IsNullOrEmpty(value) ? "output" : value;
        }

        private void SelectMode(string mode)
        {
            for (int i = 0; i < ModeBox.Items.Count; i++)
            {
                ComboBoxItem item = ModeBox.Items[i] as ComboBoxItem;
                if (item != null && String.Equals(Convert.ToString(item.Tag), mode, StringComparison.OrdinalIgnoreCase))
                {
                    ModeBox.SelectedIndex = i;
                    return;
                }
            }
            ModeBox.SelectedIndex = 0;
        }

        private string SelectedMode()
        {
            ComboBoxItem item = ModeBox.SelectedItem as ComboBoxItem;
            if (item == null) return "natural";
            string value = Convert.ToString(item.Tag);
            return String.IsNullOrEmpty(value) ? "natural" : value;
        }

        private void ModeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (String.Equals(SelectedMode(), "lut", StringComparison.OrdinalIgnoreCase) && lutWorkingPoints.Count < 2)
                InitializeIdentityLutPoints();
            UpdateCurveEditor();
            if (!loading && settings != null && IsLoaded) DrawChart();
        }

        private void UpdateCurveEditor()
        {
            if (CurveParametersCard == null || ClassicParametersCard == null || CurveModeNotice == null || LutEditorCard == null || ModeBox == null) return;
            string mode = SelectedMode();
            if (String.Equals(mode, "natural", StringComparison.OrdinalIgnoreCase))
            {
                CurveParametersCard.Visibility = Visibility.Visible;
                ClassicParametersCard.Visibility = Visibility.Collapsed;
                CurveModeNotice.Visibility = Visibility.Collapsed;
                LutEditorCard.Visibility = Visibility.Collapsed;
                CurveParameterTitle.Text = T("Natural Curve Parameters");
                CurveParameterDescription.Text = T("Smooth progressive curve with a configurable start, rise and ceiling");
                if (CurveDragHint != null) CurveDragHint.Text = T("Drag Natural handles, then press Save & Apply");
                return;
            }

            if (String.Equals(mode, "classic", StringComparison.OrdinalIgnoreCase))
            {
                CurveParametersCard.Visibility = Visibility.Collapsed;
                ClassicParametersCard.Visibility = Visibility.Visible;
                CurveModeNotice.Visibility = Visibility.Collapsed;
                LutEditorCard.Visibility = Visibility.Collapsed;
                if (CurveDragHint != null) CurveDragHint.Text = T("Drag Classic handles, then press Save & Apply");
                return;
            }

            CurveParametersCard.Visibility = Visibility.Collapsed;
            ClassicParametersCard.Visibility = Visibility.Collapsed;
            LutEditorCard.Visibility = String.Equals(mode, "lut", StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
            CurveModeNotice.Visibility = String.Equals(mode, "lut", StringComparison.OrdinalIgnoreCase) ? Visibility.Collapsed : Visibility.Visible;
            if (String.Equals(mode, "lut", StringComparison.OrdinalIgnoreCase))
            {
                if (CurveDragHint != null) CurveDragHint.Text = T("Drag LUT points freely, then press Save & Apply");
                UpdateLutPointsDisplay();
                return;
            }
            if (CurveDragHint != null) CurveDragHint.Text = T("Convert this curve to LUT for free editing");
            if (String.Equals(mode, "noaccel", StringComparison.OrdinalIgnoreCase))
            {
                CurveModeNoticeTitle.Text = T("No acceleration parameters");
                CurveModeNoticeText.Text = T("No Accel uses only the base sensitivity and directional settings. Curve parameters are not applied.");
                return;
            }

            ComboBoxItem item = ModeBox.SelectedItem as ComboBoxItem;
            string displayName = item == null ? mode : Convert.ToString(item.Content);
            CurveModeNoticeTitle.Text = T("Mode-specific editor pending") + ": " + displayName;
            CurveModeNoticeText.Text = T("Existing parameters are preserved when applying. A dedicated editor will be added in a separate tested stage.");
        }

        private void LoadLutWorkingPoints(JObject accel, string mode, string profileName)
        {
            lutWorkingPoints.Clear();
            lutUndoHistory.Clear();
            lutRedoHistory.Clear();
            selectedLutPointIndex = -1;
            activeLutPointIndex = -1;
            if (accel != null && String.Equals(mode, "lut", StringComparison.OrdinalIgnoreCase))
            {
                JArray data = accel["data"] as JArray;
                if (data != null)
                {
                    for (int i = 0; i + 1 < data.Count; i += 2)
                    {
                        double x;
                        double y;
                        if (TryReadJsonDouble(data[i], out x) && TryReadJsonDouble(data[i + 1], out y) && x >= 0 && y >= 0)
                            lutWorkingPoints.Add(new Point(x, y));
                    }
                }
            }
            if (String.Equals(mode, "lut", StringComparison.OrdinalIgnoreCase) && lutWorkingPoints.Count < 2)
                InitializeIdentityLutPoints();
            NormalizeLutPoints();
            UpdateLutPointsDisplay();
            UpdateLutHistoryButtons();
        }

        private static bool TryReadJsonDouble(JToken token, out double value)
        {
            value = 0;
            if (token == null) return false;
            try
            {
                JValue scalar = token as JValue;
                object rawValue = scalar == null ? null : scalar.Value;
                if (rawValue == null) return false;
                value = Convert.ToDouble(rawValue, CultureInfo.InvariantCulture);
                return !Double.IsNaN(value) && !Double.IsInfinity(value);
            }
            catch (FormatException) { return false; }
            catch (InvalidCastException) { return false; }
            catch (OverflowException) { return false; }
        }

        private void InitializeIdentityLutPoints()
        {
            lutWorkingPoints.Clear();
            foreach (CurvePoint point in CurveMath.CreateIdentityLutPoints(5.0, 8))
                lutWorkingPoints.Add(new Point(point.X, point.Y));
            selectedLutPointIndex = -1;
            UpdateLutPointsDisplay();
        }

        private void NormalizeLutPoints()
        {
            List<CurvePoint> normalized = CurveMath.NormalizeLutPoints(
                lutWorkingPoints.Select(point => new CurvePoint(point.X, point.Y)).ToList(),
                MaximumLutPoints,
                MinimumLutPointGap);
            lutWorkingPoints.Clear();
            foreach (CurvePoint point in normalized) lutWorkingPoints.Add(new Point(point.X, point.Y));
        }

        private void UpdateLutPointsDisplay()
        {
            if (LutPointsBox == null || LutPointsSummary == null) return;
            LutPointsBox.Text = String.Join("; ", lutWorkingPoints.Select(point =>
                point.X.ToString("0.######", CultureInfo.InvariantCulture) + "," + point.Y.ToString("0.######", CultureInfo.InvariantCulture)).ToArray());
            LutPointsBox.ToolTip = T("Paste points as x,y;x,y. Input speeds above 40 counts/ms are supported.");
            LutPointsSummary.Text = lutWorkingPoints.Count.ToString(CultureInfo.InvariantCulture) + " " + T("editable points");
            LutPointsSummary.Foreground = new SolidColorBrush(Color.FromRgb(143, 160, 184));
            if (RemoveLutPointButton != null)
                RemoveLutPointButton.IsEnabled = selectedLutPointIndex > 0 && selectedLutPointIndex < lutWorkingPoints.Count - 1 && lutWorkingPoints.Count > 2;
        }

        private double GetChartInputMaximum()
        {
            if (!String.Equals(SelectedMode(), "lut", StringComparison.OrdinalIgnoreCase)) return DefaultChartInputMaximum;
            if (manualLutChartInputMaximum > 0) return manualLutChartInputMaximum;
            double largestPoint = lutWorkingPoints.Count == 0 ? 0 : lutWorkingPoints.Max(point => point.X);
            double desired = Math.Max(MinimumLutChartInputMaximum, largestPoint * 1.15);
            return RoundUpChartInputMaximum(desired);
        }

        private static double RoundUpChartInputMaximum(double value)
        {
            return CurveMath.RoundUpChartInputMaximum(value, MinimumLutChartInputMaximum);
        }

        private void SetLutChartViewRange(double value, bool savePreference)
        {
            manualLutChartInputMaximum = value <= 0 ? 0 : Math.Max(10, Math.Min(1000, value));
            if (LutChartViewRangeBox != null)
                LutChartViewRangeBox.Text = FormatNumber(manualLutChartInputMaximum);
            if (savePreference) SaveReimaginedPreferences();
            if (IsLoaded && settings != null) DrawChart();
        }

        private void LutChartViewRangeBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            ApplyLutChartViewRange();
        }

        private void LutChartViewRangeBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            ApplyLutChartViewRange();
            e.Handled = true;
        }

        private void ApplyLutChartViewRange()
        {
            double value = ParseOrDefault(LutChartViewRangeBox == null ? null : LutChartViewRangeBox.Text, -1);
            if (value < 0 || value > 1000)
            {
                if (LutChartViewRangeBox != null) LutChartViewRangeBox.Text = FormatNumber(manualLutChartInputMaximum);
                return;
            }
            SetLutChartViewRange(value, true);
        }

        private void ChartZoomIn_Click(object sender, RoutedEventArgs e)
        {
            double current = chartXMax;
            for (int i = LutChartZoomSteps.Length - 1; i >= 0; i--)
            {
                if (LutChartZoomSteps[i] < current - 0.01)
                {
                    SetLutChartViewRange(LutChartZoomSteps[i], true);
                    return;
                }
            }
        }

        private void ChartZoomOut_Click(object sender, RoutedEventArgs e)
        {
            double current = chartXMax;
            for (int i = 0; i < LutChartZoomSteps.Length; i++)
            {
                if (LutChartZoomSteps[i] > current + 0.01)
                {
                    SetLutChartViewRange(LutChartZoomSteps[i], true);
                    return;
                }
            }
        }

        private List<Point> CopyLutPoints()
        {
            return lutWorkingPoints.Select(point => new Point(point.X, point.Y)).ToList();
        }

        private void PushLutUndoState()
        {
            lutUndoHistory.Push(CopyLutPoints());
            lutRedoHistory.Clear();
            UpdateLutHistoryButtons();
        }

        private void RestoreLutHistoryState(Stack<List<Point>> source, Stack<List<Point>> destination)
        {
            if (source.Count == 0) return;
            destination.Push(CopyLutPoints());
            List<Point> restored = source.Pop();
            lutWorkingPoints.Clear();
            lutWorkingPoints.AddRange(restored);
            selectedLutPointIndex = -1;
            activeLutPointIndex = -1;
            UpdateLutPointsDisplay();
            MarkCurvePendingAndRedraw();
            UpdateLutHistoryButtons();
        }

        private void LutUndo_Click(object sender, RoutedEventArgs e)
        {
            RestoreLutHistoryState(lutUndoHistory, lutRedoHistory);
        }

        private void LutRedo_Click(object sender, RoutedEventArgs e)
        {
            RestoreLutHistoryState(lutRedoHistory, lutUndoHistory);
        }

        private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (!String.Equals(SelectedMode(), "lut", StringComparison.OrdinalIgnoreCase) ||
                (LutPointsBox != null && LutPointsBox.IsKeyboardFocusWithin) ||
                (Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.Control) return;

            if (e.Key == Key.Z)
            {
                if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
                    RestoreLutHistoryState(lutRedoHistory, lutUndoHistory);
                else
                    RestoreLutHistoryState(lutUndoHistory, lutRedoHistory);
                e.Handled = true;
            }
            else if (e.Key == Key.Y)
            {
                RestoreLutHistoryState(lutRedoHistory, lutUndoHistory);
                e.Handled = true;
            }
        }

        private void UpdateLutHistoryButtons()
        {
            if (LutUndoButton != null) LutUndoButton.IsEnabled = lutUndoHistory.Count > 0;
            if (LutRedoButton != null) LutRedoButton.IsEnabled = lutRedoHistory.Count > 0;
        }

        private bool TryReadLutPointsFromEditor(out List<Point> points, out string error)
        {
            points = new List<Point>();
            error = null;
            string text = LutPointsBox == null ? String.Empty : LutPointsBox.Text;
            List<CurvePoint> parsed;
            if (!CurveMath.TryParseLutPoints(text, MaximumLutPoints, MinimumLutPointGap, out parsed))
            {
                error = T("Invalid LUT points. Use x,y;x,y with at least two points in ascending input-speed order.");
                return false;
            }
            foreach (CurvePoint point in parsed) points.Add(new Point(point.X, point.Y));
            return true;
        }

        private bool TryUseTypedLutPoints(bool recordHistory)
        {
            List<Point> points;
            string error;
            if (!TryReadLutPointsFromEditor(out points, out error))
            {
                if (LutPointsSummary != null)
                {
                    LutPointsSummary.Text = error;
                    LutPointsSummary.Foreground = new SolidColorBrush(Color.FromRgb(255, 98, 128));
                }
                return false;
            }

            if (recordHistory) PushLutUndoState();
            lutWorkingPoints.Clear();
            lutWorkingPoints.AddRange(points);
            selectedLutPointIndex = -1;
            activeLutPointIndex = -1;
            UpdateLutPointsDisplay();
            if (LutPointsSummary != null)
            {
                LutPointsSummary.Text = T("Typed LUT points loaded — press Save & Apply");
                LutPointsSummary.Foreground = new SolidColorBrush(Color.FromRgb(255, 188, 82));
            }
            MarkCurvePendingAndRedraw();
            return true;
        }

        private void UseTypedLutPoints_Click(object sender, RoutedEventArgs e)
        {
            TryUseTypedLutPoints(true);
        }

        private double ReadNumber(TextBox box, string label)
        {
            double value;
            string text = box.Text.Trim().Replace(',', '.');
            if (!Double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) || Double.IsNaN(value) || Double.IsInfinity(value))
                throw new InvalidDataException(String.Format(T("Invalid value in {0}."), T(label)));
            return value;
        }

        private void NumericBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            TextBox box = sender as TextBox;
            if (box != null) box.SelectAll();
        }

        private void NumericBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            TextBox box = sender as TextBox;
            if (box != null && !box.IsKeyboardFocusWithin)
            {
                e.Handled = true;
                box.Focus();
            }
        }

        private void NumericBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            TextBox box = sender as TextBox;
            if (box == null) return;
            if (e.Text == "." || e.Text == ",")
            {
                InsertDecimalSeparator(box);
                e.Handled = true;
                return;
            }
            foreach (char character in e.Text)
            {
                if (!Char.IsDigit(character) && character != '-')
                {
                    e.Handled = true;
                    return;
                }
            }
            if (e.Text == "-" && (box.SelectionStart != 0 || box.Text.Contains("-"))) e.Handled = true;
        }

        private void NumericBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            TextBox box = sender as TextBox;
            if (box != null && e.Key == Key.Decimal)
            {
                InsertDecimalSeparator(box);
                e.Handled = true;
            }
        }

        private static void InsertDecimalSeparator(TextBox box)
        {
            int start = box.SelectionStart;
            string text = box.Text ?? String.Empty;
            if (box.SelectionLength > 0) text = text.Remove(start, box.SelectionLength);
            text = text.Replace(',', '.');
            int existing = text.IndexOf('.');
            if (existing >= 0)
            {
                box.Text = text;
                box.CaretIndex = existing + 1;
                return;
            }
            if (text.Length == 0 || text == "-")
            {
                text += "0";
                start = text.Length;
            }
            box.Text = text.Insert(start, ".");
            box.CaretIndex = start + 1;
        }

        private void NumericBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            TextBox box = sender as TextBox;
            if (box == null) return;
            double value;
            if (Double.TryParse((box.Text ?? String.Empty).Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                box.Text = (box == DeviceDpiBox || box == DevicePollRateBox)
                    ? value.ToString("0", CultureInfo.InvariantCulture)
                    : (box == ClassicAccelerationBox ? FormatFlexibleNumber(value) : FormatNumber(value));
            if (IsLoaded && settings != null) DrawChart();
        }

        private void CurveParameter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!loading && IsLoaded && settings != null) DrawChart();
        }

        private void Charts_Click(object sender, RoutedEventArgs e)
        {
            ChartsPage.Visibility = Visibility.Visible;
            AdvancedPage.Visibility = Visibility.Collapsed;
            ThemesPage.Visibility = Visibility.Collapsed;
            HelpPage.Visibility = Visibility.Collapsed;
            UpdateNavigationAppearance();
        }

        private void Advanced_Click(object sender, RoutedEventArgs e)
        {
            ChartsPage.Visibility = Visibility.Collapsed;
            AdvancedPage.Visibility = Visibility.Visible;
            ThemesPage.Visibility = Visibility.Collapsed;
            HelpPage.Visibility = Visibility.Collapsed;
            UpdateNavigationAppearance();
            LoadAdvancedSettings();
            RefreshConnectedDevices();
        }

        private void UpdateNavigationAppearance()
        {
            if (ChartsNavText == null || AdvancedNavText == null || ThemesNavText == null || HelpNavText == null) return;
            bool charts = ChartsPage.Visibility == Visibility.Visible;
            bool advanced = AdvancedPage.Visibility == Visibility.Visible;
            bool themes = ThemesPage.Visibility == Visibility.Visible;
            bool help = HelpPage.Visibility == Visibility.Visible;
            SolidColorBrush accent = new SolidColorBrush(ThemeColor("Accent"));
            SolidColorBrush muted = new SolidColorBrush(ThemeColor("Muted"));
            ChartsNavText.Foreground = charts ? accent : muted;
            ChartsNavIcon.Foreground = ChartsNavText.Foreground;
            AdvancedNavText.Foreground = advanced ? accent : muted;
            AdvancedNavIcon.Foreground = AdvancedNavText.Foreground;
            ThemesNavText.Foreground = themes ? accent : muted;
            ThemesNavIcon.Foreground = ThemesNavText.Foreground;
            HelpNavText.Foreground = help ? accent : muted;
            HelpNavIcon.Foreground = HelpNavText.Foreground;
            ChartsNavIndicator.Visibility = charts ? Visibility.Visible : Visibility.Collapsed;
            AdvancedNavIndicator.Visibility = advanced ? Visibility.Visible : Visibility.Collapsed;
            ThemesNavIndicator.Visibility = themes ? Visibility.Visible : Visibility.Collapsed;
            HelpNavIndicator.Visibility = help ? Visibility.Visible : Visibility.Collapsed;
        }

        private void RefreshDevices_Click(object sender, RoutedEventArgs e)
        {
            RefreshConnectedDevices();
        }

        private void ShowIgnoredDevicesCheck_Changed(object sender, RoutedEventArgs e)
        {
            if (settings != null) RefreshConnectedDevices();
        }

        private void SaveIgnoredDevicePreferences()
        {
            SaveReimaginedPreferences();
        }

        private void SaveReimaginedPreferences()
        {
            string path = IOPath.Combine(rootDirectory, ".reimagined.config");
            JObject preferences = File.Exists(path) ? JObject.Parse(File.ReadAllText(path)) : new JObject();
            preferences["Language"] = currentLanguage;
            preferences["Theme"] = currentTheme;
            preferences["AutoCheckUpdates"] = autoCheckUpdates;
            preferences["LutChartViewRange"] = manualLutChartInputMaximum;
            preferences["IgnoredDeviceIds"] = new JArray(ignoredDeviceIds.OrderBy(id => id, StringComparer.OrdinalIgnoreCase));
            SettingsStore.WriteTextAtomically(path, preferences.ToString(Formatting.None));
        }

        private void RefreshConnectedDevices()
        {
            if (DetectedDevicesPanel == null || DeviceScanStatusText == null) return;
            DetectedDevicesPanel.Children.Clear();
            try
            {
                List<DetectedMouseDevice> allDevices = EnumerateMouseDevices();
                int ignoredCount = allDevices.Count(device => device.IsIgnored);
                bool showIgnored = ShowIgnoredDevicesCheck != null && ShowIgnoredDevicesCheck.IsChecked == true;
                List<DetectedMouseDevice> devices = showIgnored ? allDevices : allDevices.Where(device => !device.IsIgnored).ToList();
                DeviceScanStatusText.Text = currentLanguage == "pt-BR"
                    ? allDevices.Count.ToString(CultureInfo.InvariantCulture) + " interface(s) com capacidade de mouse • " + ignoredCount.ToString(CultureInfo.InvariantCulture) + " ignorada(s)"
                    : allDevices.Count.ToString(CultureInfo.InvariantCulture) + " mouse-capable interface(s) • " + ignoredCount.ToString(CultureInfo.InvariantCulture) + " ignored";
                DeviceScanStatusText.Foreground = new SolidColorBrush(allDevices.Count == 0 ? Color.FromRgb(255, 188, 82) : Color.FromRgb(32, 197, 107));

                if (devices.Count == 0)
                {
                    Border empty = CreateDeviceCard();
                    empty.Child = new TextBlock
                    {
                        Text = allDevices.Count == 0 ? T("No mouse devices were detected.") : T("All detected devices are ignored."),
                        Foreground = new SolidColorBrush(Color.FromRgb(147, 162, 184))
                    };
                    DetectedDevicesPanel.Children.Add(empty);
                    return;
                }

                for (int i = 0; i < devices.Count; i++)
                    DetectedDevicesPanel.Children.Add(CreateDeviceCard(devices[i]));
            }
            catch (Exception ex)
            {
                DeviceScanStatusText.Text = T("Detection failed") + ": " + ex.Message;
                DeviceScanStatusText.Foreground = new SolidColorBrush(Color.FromRgb(255, 91, 106));
            }
        }

        private List<DetectedMouseDevice> EnumerateMouseDevices()
        {
            List<DetectedMouseDevice> result = new List<DetectedMouseDevice>();
            IList<MultiHandleDevice> originalDevices = MultiHandleDevice.GetList();
            foreach (MultiHandleDevice originalDevice in originalDevices)
            {
                if (originalDevice == null || String.IsNullOrWhiteSpace(originalDevice.id)) continue;
                JObject configured = FindDeviceSettings(settings, originalDevice.id);
                result.Add(new DetectedMouseDevice
                {
                    DevicePath = originalDevice.id.Trim(),
                    HardwareId = ExtractHardwareId(originalDevice.id),
                    DisplayName = String.IsNullOrWhiteSpace(originalDevice.name) ? originalDevice.id.Trim() : originalDevice.name.Trim(),
                    HasSpecificConfiguration = configured != null,
                    ConfiguredProfile = configured == null || configured["profile"] == null ? null : configured["profile"].ToString(),
                    IsIgnored = ignoredDeviceIds.Contains(originalDevice.id.Trim())
                });
            }
            return result.OrderBy(device => device.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        private static JObject FindDeviceSettings(JObject source, string id)
        {
            JArray configuredDevices = source == null ? null : source["devices"] as JArray;
            if (configuredDevices == null || String.IsNullOrWhiteSpace(id)) return null;
            return configuredDevices.OfType<JObject>().FirstOrDefault(item =>
                item["id"] != null && String.Equals(item["id"].ToString(), id, StringComparison.OrdinalIgnoreCase));
        }

        private static string ExtractHardwareId(string devicePath)
        {
            string upper = (devicePath ?? String.Empty).ToUpperInvariant();
            int vid = upper.IndexOf("VID_", StringComparison.Ordinal);
            int pid = upper.IndexOf("PID_", StringComparison.Ordinal);
            if (vid >= 0 && vid + 8 <= upper.Length && pid >= 0 && pid + 8 <= upper.Length)
                return upper.Substring(vid, 8) + " / " + upper.Substring(pid, 8);
            if (String.IsNullOrWhiteSpace(upper)) return "RAW INPUT";
            int separator = upper.IndexOf('\\');
            return separator > 0 ? upper.Substring(0, separator) : upper;
        }

        private static Border CreateDeviceCard()
        {
            return new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(11, 23, 40)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(32, 51, 79)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 9)
            };
        }

        private Border CreateDeviceCard(DetectedMouseDevice device)
        {
            Border card = CreateDeviceCard();
            card.ToolTip = device.DevicePath;
            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(290) });

            Border icon = new Border
            {
                Width = 26,
                Height = 26,
                CornerRadius = new CornerRadius(13),
                Background = new SolidColorBrush(Color.FromRgb(18, 62, 99)),
                VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock
                {
                    Text = "●",
                    Foreground = new SolidColorBrush(Color.FromRgb(21, 148, 251)),
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            };
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            StackPanel details = new StackPanel();
            details.Children.Add(new TextBlock
            {
                Text = device.DisplayName,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(231, 237, 246))
            });
            details.Children.Add(new TextBlock
            {
                Text = device.HardwareId,
                Foreground = new SolidColorBrush(Color.FromRgb(147, 162, 184)),
                FontSize = 12,
                Margin = new Thickness(0, 3, 0, 0)
            });
            details.Children.Add(new TextBlock
            {
                Text = T("Device identifier") + ": " + device.DevicePath,
                Foreground = new SolidColorBrush(Color.FromRgb(96, 115, 142)),
                FontSize = 10,
                Margin = new Thickness(0, 3, 8, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = device.DevicePath
            });
            Grid.SetColumn(details, 1);
            grid.Children.Add(details);

            StackPanel status = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            status.Children.Add(new TextBlock
            {
                Text = T("Connected"),
                Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107)),
                HorizontalAlignment = HorizontalAlignment.Right,
                FontWeight = FontWeights.SemiBold
            });
            status.Children.Add(new TextBlock
            {
                Text = device.IsIgnored ? T("Ignored in this app") : device.HasSpecificConfiguration
                    ? T("Assigned profile") + ": " + device.ConfiguredProfile
                    : T("Uses default settings"),
                Foreground = new SolidColorBrush(device.IsIgnored ? Color.FromRgb(255, 188, 82) : device.HasSpecificConfiguration ? Color.FromRgb(21, 148, 251) : Color.FromRgb(147, 162, 184)),
                HorizontalAlignment = HorizontalAlignment.Right,
                FontSize = 11,
                Margin = new Thickness(0, 3, 0, 0)
            });

            DeviceAssociationContext context = new DeviceAssociationContext { Device = device };
            if (device.IsIgnored)
            {
                card.Opacity = 0.78;
                Button restore = new Button
                {
                    Content = T("Restore Device"),
                    Height = 32,
                    FontSize = 12,
                    Margin = new Thickness(0, 8, 0, 0),
                    Tag = context,
                    Style = (Style)FindResource("ModernButton")
                };
                restore.Click += RestoreIgnoredDevice_Click;
                status.Children.Add(restore);
                Grid.SetColumn(status, 2);
                grid.Children.Add(status);
                card.Child = grid;
                return card;
            }

            ComboBox profileSelector = new ComboBox { Height = 34, Margin = new Thickness(0, 7, 0, 6) };
            JArray profiles = settings == null ? null : settings["profiles"] as JArray;
            if (profiles != null)
            {
                foreach (JObject profile in profiles.OfType<JObject>())
                    if (profile["name"] != null) profileSelector.Items.Add(profile["name"].ToString());
            }
            string preferredProfile = device.HasSpecificConfiguration ? device.ConfiguredProfile :
                (ProfileBox.SelectedItem == null ? null : ProfileBox.SelectedItem.ToString());
            profileSelector.SelectedIndex = Math.Max(0, profileSelector.Items.IndexOf(preferredProfile));
            status.Children.Add(profileSelector);

            context.ProfileSelector = profileSelector;
            Grid actionRow = new Grid();
            actionRow.ColumnDefinitions.Add(new ColumnDefinition());
            actionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
            actionRow.ColumnDefinitions.Add(new ColumnDefinition());
            Button associate = new Button
            {
                Content = T("Associate Profile"),
                Height = 32,
                FontSize = 12,
                Tag = context,
                Style = (Style)FindResource("AccentButton")
            };
            associate.Click += AssociateDeviceProfile_Click;
            actionRow.Children.Add(associate);
            Button secondary = new Button
            {
                Content = T(device.HasSpecificConfiguration ? "Use Default" : "Not a Mouse"),
                Height = 32,
                FontSize = 12,
                Tag = context,
                Style = (Style)FindResource("ModernButton")
            };
            if (device.HasSpecificConfiguration) secondary.Click += UseDefaultDeviceSettings_Click;
            else secondary.Click += IgnoreDevice_Click;
            Grid.SetColumn(secondary, 2);
            actionRow.Children.Add(secondary);
            status.Children.Add(actionRow);
            Grid.SetColumn(status, 2);
            grid.Children.Add(status);
            card.Child = grid;
            return card;
        }

        private void AssociateDeviceProfile_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            DeviceAssociationContext context = button == null ? null : button.Tag as DeviceAssociationContext;
            if (context == null || context.Device == null || context.ProfileSelector == null || context.ProfileSelector.SelectedItem == null) return;
            string profileName = context.ProfileSelector.SelectedItem.ToString();
            string question = currentLanguage == "pt-BR"
                ? "Confirme que \"" + context.Device.DisplayName + "\" é um mouse físico.\n\nAssociar o perfil \"" + profileName + "\" a este dispositivo?"
                : "Confirm that \"" + context.Device.DisplayName + "\" is a physical mouse.\n\nAssociate profile \"" + profileName + "\" with this device?";
            if (MessageBox.Show(this, question, T("Device Association"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            SaveDeviceAssociation(context.Device, profileName, false);
        }

        private void UseDefaultDeviceSettings_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            DeviceAssociationContext context = button == null ? null : button.Tag as DeviceAssociationContext;
            if (context == null || context.Device == null) return;
            string question = currentLanguage == "pt-BR"
                ? "Remover a associação específica de \"" + context.Device.DisplayName + "\" e voltar às configurações padrão?"
                : "Remove the specific association for \"" + context.Device.DisplayName + "\" and return to default settings?";
            if (MessageBox.Show(this, question, T("Device Association"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            SaveDeviceAssociation(context.Device, null, true);
        }

        private void IgnoreDevice_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            DeviceAssociationContext context = button == null ? null : button.Tag as DeviceAssociationContext;
            if (context == null || context.Device == null) return;
            string question = currentLanguage == "pt-BR"
                ? "Marcar \"" + context.Device.DisplayName + "\" como não sendo mouse e ocultar este dispositivo da lista?\n\nIsso altera somente a interface e não modifica o driver."
                : "Mark \"" + context.Device.DisplayName + "\" as not a mouse and hide it from the list?\n\nThis changes only the interface and does not modify the driver.";
            if (MessageBox.Show(this, question, T("Connected Devices"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            ignoredDeviceIds.Add(context.Device.DevicePath);
            SaveIgnoredDevicePreferences();
            RefreshConnectedDevices();
        }

        private void RestoreIgnoredDevice_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            DeviceAssociationContext context = button == null ? null : button.Tag as DeviceAssociationContext;
            if (context == null || context.Device == null) return;
            ignoredDeviceIds.Remove(context.Device.DevicePath);
            SaveIgnoredDevicePreferences();
            RefreshConnectedDevices();
        }

        private async void SaveDeviceAssociation(DetectedMouseDevice device, string profileName, bool removeAssociation)
        {
            string backupPath = null;
            try
            {
                EnsureNoDriverOperationInProgress();
                JObject edited = JObject.Parse(File.ReadAllText(settingsPath));
                JArray configuredDevices = edited["devices"] as JArray;
                if (configuredDevices == null)
                {
                    configuredDevices = new JArray();
                    edited["devices"] = configuredDevices;
                }

                List<JObject> matches = configuredDevices.OfType<JObject>().Where(item =>
                    item["id"] != null && String.Equals(item["id"].ToString(), device.DevicePath, StringComparison.OrdinalIgnoreCase)).ToList();

                if (removeAssociation)
                {
                    foreach (JObject match in matches) match.Remove();
                    if (matches.Count == 0)
                    {
                        settings = edited;
                        RefreshConnectedDevices();
                        SetAdvancedDriverStatus("Device returned to default settings", true);
                        return;
                    }
                }
                else
                {
                    JArray profiles = edited["profiles"] as JArray;
                    bool profileExists = profiles != null && profiles.OfType<JObject>().Any(profile =>
                        profile["name"] != null && String.Equals(profile["name"].ToString(), profileName, StringComparison.Ordinal));
                    if (!profileExists) throw new InvalidDataException(T("The selected profile was not found."));

                    JObject association = matches.FirstOrDefault();
                    if (association == null)
                    {
                        JObject defaultConfig = edited["defaultDeviceConfig"] as JObject;
                        if (defaultConfig == null) throw new InvalidDataException(T("defaultDeviceConfig was not found."));
                        association = new JObject();
                        association["config"] = defaultConfig.DeepClone();
                        configuredDevices.Add(association);
                    }
                    association["name"] = device.DisplayName;
                    association["profile"] = profileName;
                    association["id"] = device.DevicePath;
                    if (!(association["config"] is JObject))
                    {
                        JObject defaultConfig = edited["defaultDeviceConfig"] as JObject;
                        if (defaultConfig == null) throw new InvalidDataException(T("defaultDeviceConfig was not found."));
                        association["config"] = defaultConfig.DeepClone();
                    }
                    foreach (JObject duplicate in matches.Skip(1)) duplicate.Remove();
                }

                Tuple<DriverConfig, string> validation = DriverConfig.Convert(edited.ToString(Formatting.None));
                if (validation == null || validation.Item1 == null)
                    throw new InvalidDataException(T("The original engine rejected the configuration.") + " " + (validation == null ? String.Empty : validation.Item2));

                string backupDirectory = IOPath.Combine(rootDirectory, "backups", "modern-ui");
                Directory.CreateDirectory(backupDirectory);
                backupPath = IOPath.Combine(backupDirectory, "device-association-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".json");
                File.Copy(settingsPath, backupPath, false);
                SettingsStore.PruneOldBackups(backupDirectory, SettingsStore.DefaultMaximumBackups);
                SettingsStore.WriteTextAtomically(settingsPath, edited.ToString(Formatting.Indented));
                int exitCode = await RunSettingsWriter();
                if (exitCode != 0) throw new InvalidOperationException("writer.exe retornou o código " + exitCode + ".");

                settings = JObject.Parse(File.ReadAllText(settingsPath));
                RefreshConnectedDevices();
                UpdateProfileAssignmentNotice();
                SetAdvancedDriverStatus(removeAssociation ? "Device returned to default settings" : "Device profile applied", true);
                DriverStatus.Text = T("Active");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107));
            }
            catch (Exception ex)
            {
                if (backupPath != null && File.Exists(backupPath)) File.Copy(backupPath, settingsPath, true);
                settings = JObject.Parse(File.ReadAllText(settingsPath));
                RefreshConnectedDevices();
                UpdateProfileAssignmentNotice();
                SetAdvancedDriverStatus("Device association was not applied", false);
                MessageBox.Show(this, ex.Message, T("Device Association"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void LoadAdvancedSettings()
        {
            if (settings == null) return;
            JObject device = settings["defaultDeviceConfig"] as JObject;
            if (device != null)
            {
                DeviceDpiBox.Text = GetDouble(device, "DPI (normalizes input speed unit: counts/ms -> in/s)", 0).ToString("0", CultureInfo.InvariantCulture);
                DevicePollRateBox.Text = GetDouble(device, "Polling rate Hz (keep at 0 for automatic adjustment)", 0).ToString("0", CultureInfo.InvariantCulture);
                ConstantIntervalCheck.IsChecked = device["Use constant time interval based on polling rate"] != null && device["Use constant time interval based on polling rate"].Value<bool>();
                DisableDefaultDeviceCheck.IsChecked = device["disable"] != null && device["disable"].Value<bool>();
            }
            if (LutChartViewRangeBox != null) LutChartViewRangeBox.Text = FormatNumber(manualLutChartInputMaximum);

            JArray profiles = settings["profiles"] as JArray;
            int index = ProfileBox.SelectedIndex < 0 ? 0 : ProfileBox.SelectedIndex;
            if (profiles == null || index < 0 || index >= profiles.Count) return;
            JObject profile = profiles[index] as JObject;
            if (profile == null) return;
            AxisLeftRightBox.Text = FormatNumber(GetDouble(profile, "L/R output DPI ratio (left sens multiplier)", 1));
            AxisUpDownBox.Text = FormatNumber(GetDouble(profile, "U/D output DPI ratio (up sens multiplier)", 1));
            AxisSnapBox.Text = FormatNumber(GetDouble(profile, "Degrees of angle snapping", 0));
            JObject speedCalculation = profile["Input speed calculation parameters"] as JObject;
            InputSmoothingBox.Text = FormatNumber(GetDouble(speedCalculation, "Time in ms after which an input is weighted at half its original value.", 0));
            SensitivitySmoothingBox.Text = FormatNumber(GetDouble(speedCalculation, "Time in ms after which scale is weighted at half its original value.", 0));
            OutputSmoothingBox.Text = FormatNumber(GetDouble(speedCalculation, "Time in ms after which an output is weighted at half its original value.", 0));
            InputSpeedCapBox.Text = FormatNumber(GetDouble(profile, "Input Speed Cap", 0));
            DrawSmoothingPreview();
            DrawAxisPreview();
        }

        private int ReadWholeNumber(TextBox box, string label)
        {
            double value = ReadNumber(box, label);
            if (Math.Abs(value - Math.Round(value)) > 0.000001)
                throw new InvalidDataException(String.Format(T("{0} must be an integer."), T(label)));
            if (value < Int32.MinValue || value > Int32.MaxValue)
                throw new InvalidDataException(String.Format(T("{0} is outside the allowed range."), T(label)));
            return (int)Math.Round(value);
        }

        private int RunSettingsWriterCore()
        {
            ProcessStartInfo start = new ProcessStartInfo();
            start.FileName = IOPath.Combine(rootDirectory, "writer.exe");
            start.Arguments = "\"" + settingsPath + "\"";
            start.WorkingDirectory = rootDirectory;
            start.UseShellExecute = false;
            start.CreateNoWindow = true;
            using (Process process = Process.Start(start))
            {
                if (process == null) throw new InvalidOperationException(T("Could not start writer.exe."));
                if (!process.WaitForExit(7000))
                {
                    // Do not leave an orphan writer.exe behind when the driver stops responding.
                    try
                    {
                        if (!process.HasExited)
                        {
                            process.Kill();
                            process.WaitForExit(1000);
                        }
                    }
                    catch
                    {
                        // Best effort: the process may have exited in the meantime or be inaccessible.
                    }
                    throw new TimeoutException(T("The driver did not respond within the expected time."));
                }
                return process.ExitCode;
            }
        }

        private void EnsureNoDriverOperationInProgress()
        {
            if (writerOperationInProgress)
                throw new InvalidOperationException(currentLanguage == "pt-BR"
                    ? "Uma operação do driver já está em andamento. Aguarde a conclusão."
                    : "A driver operation is already in progress. Please wait for it to finish.");
        }

        private async Task<int> RunSettingsWriter()
        {
            EnsureNoDriverOperationInProgress();
            writerOperationInProgress = true;
            try
            {
                // writer.exe can take several seconds to answer; keep the UI thread free while it runs.
                return await Task.Run(() => RunSettingsWriterCore());
            }
            finally
            {
                writerOperationInProgress = false;
            }
        }

        private void SetAdvancedDriverStatus(string text, bool success)
        {
            Color color = success ? Color.FromRgb(32, 197, 107) : Color.FromRgb(255, 91, 106);
            AdvancedDriverStatus.Text = T(text);
            AdvancedDriverStatus.Foreground = new SolidColorBrush(color);
            AdvancedStatusDot.Fill = new SolidColorBrush(color);
        }

        private void CreateCleanProfile_Click(object sender, RoutedEventArgs e)
        {
            CreateOrDuplicateProfile(false);
        }

        private void DuplicateProfile_Click(object sender, RoutedEventArgs e)
        {
            CreateOrDuplicateProfile(true);
        }

        private async void RenameProfile_Click(object sender, RoutedEventArgs e)
        {
            string backupPath = null;
            string previousProfile = ProfileBox.SelectedItem == null ? null : ProfileBox.SelectedItem.ToString();
            try
            {
                EnsureNoDriverOperationInProgress();
                if (String.IsNullOrWhiteSpace(previousProfile))
                    throw new InvalidDataException(T("The selected profile was not found."));

                string newName = ValidateNewProfileName(NewProfileNameBox.Text);
                JObject edited = JObject.Parse(File.ReadAllText(settingsPath));
                JArray profiles = edited["profiles"] as JArray;
                int index = ProfileBox.SelectedIndex;
                if (profiles == null || index < 0 || index >= profiles.Count)
                    throw new InvalidDataException(T("The selected profile was not found."));

                JObject selectedProfile = profiles[index] as JObject;
                if (selectedProfile == null || selectedProfile["name"] == null)
                    throw new InvalidDataException(T("The selected profile was not found."));
                string oldName = selectedProfile["name"].ToString();
                if (String.Equals(oldName, newName, StringComparison.Ordinal))
                    throw new InvalidDataException(T("A profile with this name already exists."));
                if (profiles.OfType<JObject>().Where((profile, profileIndex) => profileIndex != index).Any(profile =>
                    profile["name"] != null && String.Equals(profile["name"].ToString(), newName, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException(T("A profile with this name already exists."));

                JArray devices = edited["devices"] as JArray;
                List<JObject> associatedDevices = devices == null
                    ? new List<JObject>()
                    : devices.OfType<JObject>().Where(device => device["profile"] != null &&
                        String.Equals(device["profile"].ToString(), oldName, StringComparison.Ordinal)).ToList();

                string associationNote = associatedDevices.Count == 0
                    ? String.Empty
                    : (currentLanguage == "pt-BR"
                        ? "\n\n" + associatedDevices.Count + " associação(ões) de dispositivo também será(ão) atualizada(s)."
                        : "\n\n" + associatedDevices.Count + " device association(s) will also be updated.");
                string confirmation = currentLanguage == "pt-BR"
                    ? "Renomear o perfil \"" + oldName + "\" para \"" + newName + "\"?" + associationNote
                    : "Rename profile \"" + oldName + "\" to \"" + newName + "\"?" + associationNote;
                if (MessageBox.Show(this, confirmation, T("Profile Management"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;

                selectedProfile["name"] = newName;
                foreach (JObject device in associatedDevices) device["profile"] = newName;

                Tuple<DriverConfig, string> validation = DriverConfig.Convert(edited.ToString(Formatting.None));
                if (validation == null || validation.Item1 == null)
                    throw new InvalidDataException(T("The original engine rejected the configuration.") + " " + (validation == null ? String.Empty : validation.Item2));

                string backupDirectory = IOPath.Combine(rootDirectory, "backups", "modern-ui");
                Directory.CreateDirectory(backupDirectory);
                backupPath = IOPath.Combine(backupDirectory, "profile-rename-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".json");
                File.Copy(settingsPath, backupPath, false);
                SettingsStore.PruneOldBackups(backupDirectory, SettingsStore.DefaultMaximumBackups);
                SettingsStore.WriteTextAtomically(settingsPath, edited.ToString(Formatting.Indented));
                int exitCode = await RunSettingsWriter();
                if (exitCode != 0) throw new InvalidOperationException("writer.exe returned code " + exitCode + ".");

                NewProfileNameBox.Clear();
                LoadSettings(newName);
                LoadAdvancedSettings();
                RefreshConnectedDevices();
                SetAdvancedDriverStatus("Profile renamed", true);
                DriverStatus.Text = T("Active");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107));
            }
            catch (Exception ex)
            {
                if (backupPath != null && File.Exists(backupPath))
                {
                    File.Copy(backupPath, settingsPath, true);
                    try { RunSettingsWriterCore(); } catch { }
                }
                if (File.Exists(settingsPath)) LoadSettings(previousProfile);
                LoadAdvancedSettings();
                RefreshConnectedDevices();
                SetAdvancedDriverStatus("Profile operation failed", false);
                MessageBox.Show(this, ex.Message, T("Profile Management"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void DeleteProfile_Click(object sender, RoutedEventArgs e)
        {
            string backupPath = null;
            string previousProfile = ProfileBox.SelectedItem == null ? null : ProfileBox.SelectedItem.ToString();
            try
            {
                EnsureNoDriverOperationInProgress();
                JObject edited = JObject.Parse(File.ReadAllText(settingsPath));
                JArray profiles = edited["profiles"] as JArray;
                int index = ProfileBox.SelectedIndex;
                if (profiles == null || index < 0 || index >= profiles.Count)
                    throw new InvalidDataException(T("The selected profile was not found."));
                if (profiles.Count <= 1) throw new InvalidDataException(T("The last profile cannot be deleted."));

                JObject selectedProfile = profiles[index] as JObject;
                string deletedName = selectedProfile == null || selectedProfile["name"] == null ? null : selectedProfile["name"].ToString();
                string replacementName = ReplacementProfileBox.SelectedItem == null ? null : ReplacementProfileBox.SelectedItem.ToString();
                if (String.IsNullOrWhiteSpace(deletedName)) throw new InvalidDataException(T("The selected profile was not found."));
                if (String.IsNullOrWhiteSpace(replacementName) || String.Equals(deletedName, replacementName, StringComparison.Ordinal))
                    throw new InvalidDataException(T("Select a replacement profile before deleting."));
                bool replacementExists = profiles.OfType<JObject>().Any(profile => profile["name"] != null &&
                    String.Equals(profile["name"].ToString(), replacementName, StringComparison.Ordinal));
                if (!replacementExists) throw new InvalidDataException(T("Select a replacement profile before deleting."));

                JArray devices = edited["devices"] as JArray;
                List<JObject> associatedDevices = devices == null
                    ? new List<JObject>()
                    : devices.OfType<JObject>().Where(device => device["profile"] != null &&
                        String.Equals(device["profile"].ToString(), deletedName, StringComparison.Ordinal)).ToList();
                string associationNote = associatedDevices.Count == 0
                    ? String.Empty
                    : (currentLanguage == "pt-BR"
                        ? "\n\n" + associatedDevices.Count + " associação(ões) de dispositivo será(ão) movida(s) para \"" + replacementName + "\"."
                        : "\n\n" + associatedDevices.Count + " device association(s) will be moved to \"" + replacementName + "\".");
                string confirmation = currentLanguage == "pt-BR"
                    ? "Excluir permanentemente o perfil \"" + deletedName + "\"?\n\nPerfil substituto: \"" + replacementName + "\"." + associationNote
                    : "Permanently delete profile \"" + deletedName + "\"?\n\nReplacement profile: \"" + replacementName + "\"." + associationNote;
                if (MessageBox.Show(this, confirmation, T("Profile Management"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                    return;

                foreach (JObject device in associatedDevices) device["profile"] = replacementName;
                selectedProfile.Remove();

                Tuple<DriverConfig, string> validation = DriverConfig.Convert(edited.ToString(Formatting.None));
                if (validation == null || validation.Item1 == null)
                    throw new InvalidDataException(T("The original engine rejected the configuration.") + " " + (validation == null ? String.Empty : validation.Item2));

                string backupDirectory = IOPath.Combine(rootDirectory, "backups", "modern-ui");
                Directory.CreateDirectory(backupDirectory);
                backupPath = IOPath.Combine(backupDirectory, "profile-delete-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".json");
                File.Copy(settingsPath, backupPath, false);
                SettingsStore.PruneOldBackups(backupDirectory, SettingsStore.DefaultMaximumBackups);
                SettingsStore.WriteTextAtomically(settingsPath, edited.ToString(Formatting.Indented));
                int exitCode = await RunSettingsWriter();
                if (exitCode != 0) throw new InvalidOperationException("writer.exe returned code " + exitCode + ".");

                NewProfileNameBox.Clear();
                LoadSettings(replacementName);
                LoadAdvancedSettings();
                RefreshConnectedDevices();
                SetAdvancedDriverStatus("Profile deleted", true);
                DriverStatus.Text = T("Active");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107));
            }
            catch (Exception ex)
            {
                if (backupPath != null && File.Exists(backupPath))
                {
                    File.Copy(backupPath, settingsPath, true);
                    try { RunSettingsWriterCore(); } catch { }
                }
                if (File.Exists(settingsPath)) LoadSettings(previousProfile);
                LoadAdvancedSettings();
                RefreshConnectedDevices();
                SetAdvancedDriverStatus("Profile operation failed", false);
                MessageBox.Show(this, ex.Message, T("Profile Management"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ExportProfile_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                JArray profiles = settings == null ? null : settings["profiles"] as JArray;
                int index = ProfileBox.SelectedIndex;
                if (profiles == null || index < 0 || index >= profiles.Count)
                    throw new InvalidDataException(T("The selected profile was not found."));
                JObject selectedProfile = profiles[index] as JObject;
                if (selectedProfile == null || selectedProfile["name"] == null)
                    throw new InvalidDataException(T("The selected profile was not found."));

                string profileName = selectedProfile["name"].ToString();
                SaveFileDialog dialog = new SaveFileDialog
                {
                    Title = T("Export Selected"),
                    Filter = "Raw Accel Reimagined Profile (*.rawaccel-profile.json)|*.rawaccel-profile.json|JSON (*.json)|*.json",
                    DefaultExt = ".rawaccel-profile.json",
                    AddExtension = true,
                    OverwritePrompt = true,
                    FileName = MakeSafeFileName(profileName) + ".rawaccel-profile.json"
                };
                if (dialog.ShowDialog(this) != true) return;

                JObject exported = new JObject();
                exported["format"] = "RawAccelReimagined.Profile";
                exported["formatVersion"] = 1;
                exported["rawAccelVersion"] = settings["version"] == null ? "unknown" : settings["version"].ToString();
                exported["exportedAtUtc"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                exported["profile"] = selectedProfile.DeepClone();
                File.WriteAllText(dialog.FileName, exported.ToString(Formatting.Indented));
                SetAdvancedDriverStatus("Profile exported", true);
                string message = currentLanguage == "pt-BR"
                    ? "Perfil \"" + profileName + "\" exportado para:\n" + dialog.FileName
                    : "Profile \"" + profileName + "\" exported to:\n" + dialog.FileName;
                MessageBox.Show(this, message, T("Profile Management"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                SetAdvancedDriverStatus("Profile export failed", false);
                MessageBox.Show(this, ex.Message, T("Profile Management"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void ImportProfile_Click(object sender, RoutedEventArgs e)
        {
            string backupPath = null;
            string previousProfile = ProfileBox.SelectedItem == null ? null : ProfileBox.SelectedItem.ToString();
            try
            {
                EnsureNoDriverOperationInProgress();
                OpenFileDialog dialog = new OpenFileDialog
                {
                    Title = T("Import Profile"),
                    Filter = "Raw Accel Reimagined Profile (*.rawaccel-profile.json)|*.rawaccel-profile.json|JSON (*.json)|*.json",
                    DefaultExt = ".rawaccel-profile.json",
                    CheckFileExists = true,
                    Multiselect = false
                };
                if (dialog.ShowDialog(this) != true) return;
                FileInfo importedInfo = new FileInfo(dialog.FileName);
                if (!importedInfo.Exists || importedInfo.Length <= 0 || importedInfo.Length > 2 * 1024 * 1024)
                    throw new InvalidDataException(T("Unsupported profile file."));

                JObject importedFile = JObject.Parse(File.ReadAllText(dialog.FileName));
                int formatVersion;
                if (importedFile["format"] == null || importedFile["format"].ToString() != "RawAccelReimagined.Profile" ||
                    importedFile["formatVersion"] == null || !Int32.TryParse(importedFile["formatVersion"].ToString(), out formatVersion) || formatVersion != 1)
                    throw new InvalidDataException(T("Unsupported profile file."));
                JObject importedProfile = importedFile["profile"] as JObject;
                if (importedProfile == null || importedProfile["name"] == null)
                    throw new InvalidDataException(T("The imported profile is missing or invalid."));

                JObject edited = JObject.Parse(File.ReadAllText(settingsPath));
                JArray profiles = edited["profiles"] as JArray;
                if (profiles == null || profiles.Count == 0)
                    throw new InvalidDataException(T("No profiles were found in settings.json."));
                string originalName = ValidateNewProfileName(importedProfile["name"].ToString());
                bool duplicateName = profiles.OfType<JObject>().Any(profile => profile["name"] != null &&
                    String.Equals(profile["name"].ToString(), originalName, StringComparison.OrdinalIgnoreCase));
                string targetName = originalName;
                if (duplicateName)
                {
                    if (String.IsNullOrWhiteSpace(NewProfileNameBox.Text))
                        throw new InvalidDataException(T("This profile name already exists. Enter a different name in New profile name and import again."));
                    targetName = ValidateNewProfileName(NewProfileNameBox.Text);
                    if (profiles.OfType<JObject>().Any(profile => profile["name"] != null &&
                        String.Equals(profile["name"].ToString(), targetName, StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidDataException(T("A profile with this name already exists."));
                }

                JObject profileToAdd = (JObject)importedProfile.DeepClone();
                profileToAdd["name"] = targetName;
                profiles.Add(profileToAdd);

                Tuple<DriverConfig, string> validation = DriverConfig.Convert(edited.ToString(Formatting.None));
                if (validation == null || validation.Item1 == null)
                    throw new InvalidDataException(T("The original engine rejected the configuration.") + " " + (validation == null ? String.Empty : validation.Item2));

                string sourceVersion = importedFile["rawAccelVersion"] == null ? "unknown" : importedFile["rawAccelVersion"].ToString();
                string renameNote = String.Equals(originalName, targetName, StringComparison.Ordinal)
                    ? String.Empty
                    : (currentLanguage == "pt-BR" ? "\nNome no arquivo: \"" + originalName + "\"." : "\nName in file: \"" + originalName + "\".");
                string confirmation = currentLanguage == "pt-BR"
                    ? "Importar o perfil \"" + targetName + "\"?\nVersão Raw Accel do arquivo: " + sourceVersion + "." + renameNote + "\n\nNenhum dispositivo será importado."
                    : "Import profile \"" + targetName + "\"?\nRaw Accel version in file: " + sourceVersion + "." + renameNote + "\n\nNo devices will be imported.";
                if (MessageBox.Show(this, confirmation, T("Profile Management"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;

                string backupDirectory = IOPath.Combine(rootDirectory, "backups", "modern-ui");
                Directory.CreateDirectory(backupDirectory);
                backupPath = IOPath.Combine(backupDirectory, "profile-import-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".json");
                File.Copy(settingsPath, backupPath, false);
                SettingsStore.PruneOldBackups(backupDirectory, SettingsStore.DefaultMaximumBackups);
                SettingsStore.WriteTextAtomically(settingsPath, edited.ToString(Formatting.Indented));
                int exitCode = await RunSettingsWriter();
                if (exitCode != 0) throw new InvalidOperationException("writer.exe returned code " + exitCode + ".");

                NewProfileNameBox.Clear();
                LoadSettings(targetName);
                LoadAdvancedSettings();
                RefreshConnectedDevices();
                SetAdvancedDriverStatus("Profile imported", true);
                DriverStatus.Text = T("Active");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107));
            }
            catch (Exception ex)
            {
                if (backupPath != null && File.Exists(backupPath))
                {
                    File.Copy(backupPath, settingsPath, true);
                    try { RunSettingsWriterCore(); } catch { }
                }
                if (File.Exists(settingsPath)) LoadSettings(previousProfile);
                LoadAdvancedSettings();
                RefreshConnectedDevices();
                SetAdvancedDriverStatus("Profile import failed", false);
                MessageBox.Show(this, ex.Message, T("Profile Management"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private static string MakeSafeFileName(string value)
        {
            string safe = String.IsNullOrWhiteSpace(value) ? "profile" : value.Trim();
            foreach (char invalid in IOPath.GetInvalidFileNameChars()) safe = safe.Replace(invalid, '-');
            safe = safe.Trim(' ', '.');
            return safe.Length == 0 ? "profile" : safe;
        }

        private async void CreateOrDuplicateProfile(bool duplicateSelected)
        {
            string backupPath = null;
            string previousProfile = ProfileBox.SelectedItem == null ? null : ProfileBox.SelectedItem.ToString();
            try
            {
                EnsureNoDriverOperationInProgress();
                string newName = ValidateNewProfileName(NewProfileNameBox.Text);
                JObject edited = JObject.Parse(File.ReadAllText(settingsPath));
                JArray profiles = edited["profiles"] as JArray;
                if (profiles == null || profiles.Count == 0) throw new InvalidDataException(T("No profiles were found in settings.json."));
                if (profiles.OfType<JObject>().Any(profile => profile["name"] != null && String.Equals(profile["name"].ToString(), newName, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException(T("A profile with this name already exists."));

                JObject newProfile;
                if (duplicateSelected)
                {
                    int index = ProfileBox.SelectedIndex < 0 ? 0 : ProfileBox.SelectedIndex;
                    if (index < 0 || index >= profiles.Count) throw new InvalidDataException(T("The selected profile was not found."));
                    newProfile = (JObject)profiles[index].DeepClone();
                }
                else
                {
                    DriverConfig cleanConfig = DriverConfig.GetDefault();
                    JObject cleanJson = cleanConfig == null ? null : cleanConfig.ToJObject();
                    JArray cleanProfiles = cleanJson == null ? null : cleanJson["profiles"] as JArray;
                    if (cleanProfiles == null || cleanProfiles.Count == 0)
                        throw new InvalidDataException(T("The original engine rejected the configuration."));
                    newProfile = (JObject)cleanProfiles[0].DeepClone();
                }
                newProfile["name"] = newName;
                profiles.Add(newProfile);

                Tuple<DriverConfig, string> validation = DriverConfig.Convert(edited.ToString(Formatting.None));
                if (validation == null || validation.Item1 == null)
                    throw new InvalidDataException(T("The original engine rejected the configuration.") + " " + (validation == null ? String.Empty : validation.Item2));

                string backupDirectory = IOPath.Combine(rootDirectory, "backups", "modern-ui");
                Directory.CreateDirectory(backupDirectory);
                backupPath = IOPath.Combine(backupDirectory, "profile-management-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".json");
                File.Copy(settingsPath, backupPath, false);
                SettingsStore.PruneOldBackups(backupDirectory, SettingsStore.DefaultMaximumBackups);
                SettingsStore.WriteTextAtomically(settingsPath, edited.ToString(Formatting.Indented));
                int exitCode = await RunSettingsWriter();
                if (exitCode != 0) throw new InvalidOperationException("writer.exe retornou o código " + exitCode + ".");

                NewProfileNameBox.Clear();
                LoadSettings(newName);
                LoadAdvancedSettings();
                RefreshConnectedDevices();
                SetAdvancedDriverStatus(duplicateSelected ? "Profile duplicated" : "Profile created", true);
                DriverStatus.Text = T("Active");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107));
            }
            catch (Exception ex)
            {
                if (backupPath != null && File.Exists(backupPath)) File.Copy(backupPath, settingsPath, true);
                if (File.Exists(settingsPath)) LoadSettings(previousProfile);
                SetAdvancedDriverStatus("Profile operation failed", false);
                MessageBox.Show(this, ex.Message, T("Profile Management"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private string ValidateNewProfileName(string value)
        {
            string name = (value ?? String.Empty).Trim();
            if (name.Length == 0) throw new InvalidDataException(T("Profile name is required."));
            if (name.Length > 48 || name.Any(character => Char.IsControl(character)) || name.IndexOfAny(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }) >= 0)
                throw new InvalidDataException(T("Profile name contains invalid characters."));
            return name;
        }

        private async void ApplyDeviceSettings_Click(object sender, RoutedEventArgs e)
        {
            string backupPath = null;
            try
            {
                EnsureNoDriverOperationInProgress();
                int dpi = ReadWholeNumber(DeviceDpiBox, "Mouse DPI");
                int pollingRate = ReadWholeNumber(DevicePollRateBox, "Polling Rate");
                if (dpi < 0 || (dpi > 0 && dpi < 50) || dpi > 100000)
                    throw new InvalidDataException(T("Mouse DPI must be 0 or between 50 and 100000."));
                if (pollingRate != 0 && (pollingRate < 125 || pollingRate > 8000))
                    throw new InvalidDataException(T("Polling Rate must be 0 or between 125 and 8000 Hz."));
                if (ConstantIntervalCheck.IsChecked == true && pollingRate == 0)
                    throw new InvalidDataException(T("Enter a Polling Rate to use a constant interval."));

                JObject edited = JObject.Parse(File.ReadAllText(settingsPath));
                JObject device = edited["defaultDeviceConfig"] as JObject;
                if (device == null) throw new InvalidDataException(T("defaultDeviceConfig was not found."));
                device["disable"] = DisableDefaultDeviceCheck.IsChecked == true;
                device["Use constant time interval based on polling rate"] = ConstantIntervalCheck.IsChecked == true;
                device["DPI (normalizes input speed unit: counts/ms -> in/s)"] = dpi;
                device["Polling rate Hz (keep at 0 for automatic adjustment)"] = pollingRate;

                Tuple<DriverConfig, string> validation = DriverConfig.Convert(edited.ToString(Formatting.None));
                if (validation == null || validation.Item1 == null)
                    throw new InvalidDataException(T("The original engine rejected the configuration.") + " " + (validation == null ? String.Empty : validation.Item2));

                string backupDirectory = IOPath.Combine(rootDirectory, "backups", "modern-ui");
                Directory.CreateDirectory(backupDirectory);
                backupPath = IOPath.Combine(backupDirectory, "device-settings-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json");
                File.Copy(settingsPath, backupPath, false);
                SettingsStore.PruneOldBackups(backupDirectory, SettingsStore.DefaultMaximumBackups);
                SettingsStore.WriteTextAtomically(settingsPath, edited.ToString(Formatting.Indented));
                int exitCode = await RunSettingsWriter();
                if (exitCode != 0) throw new InvalidOperationException("writer.exe retornou o código " + exitCode + ".");

                settings = JObject.Parse(File.ReadAllText(settingsPath));
                LoadAdvancedSettings();
                SetAdvancedDriverStatus("Device settings applied", true);
                DriverStatus.Text = T("Active");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107));
            }
            catch (Exception ex)
            {
                if (backupPath != null && File.Exists(backupPath)) File.Copy(backupPath, settingsPath, true);
                SetAdvancedDriverStatus("Device settings were not applied", false);
                MessageBox.Show(ex.Message, T("Device & Input"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ResetDeviceSettings_Click(object sender, RoutedEventArgs e)
        {
            settings = JObject.Parse(File.ReadAllText(settingsPath));
            LoadAdvancedSettings();
            SetAdvancedDriverStatus("Values reloaded from settings.json", true);
        }

        private async void ApplySmoothingSettings_Click(object sender, RoutedEventArgs e)
        {
            string backupPath = null;
            try
            {
                EnsureNoDriverOperationInProgress();
                double inputSmoothing = ReadNumber(InputSmoothingBox, "Input Smoothing (ms)");
                double sensitivitySmoothing = ReadNumber(SensitivitySmoothingBox, "Sensitivity Smoothing (ms)");
                double outputSmoothing = ReadNumber(OutputSmoothingBox, "Output Smoothing (ms)");
                double inputSpeedCap = ReadNumber(InputSpeedCapBox, "Input Speed Cap");

                if (inputSmoothing < 0 || inputSmoothing > 100 || sensitivitySmoothing < 0 || sensitivitySmoothing > 100 || outputSmoothing < 0 || outputSmoothing > 100)
                    throw new InvalidDataException(T("Smoothing values must be between 0 and 100 ms."));
                if (inputSpeedCap < 0 || (inputSpeedCap > 0 && inputSpeedCap < 0.10) || inputSpeedCap > 1000)
                    throw new InvalidDataException(T("Input Speed Cap must be 0 or between 0.10 and 1000.00 counts/ms."));

                JObject edited = JObject.Parse(File.ReadAllText(settingsPath));
                JArray profiles = edited["profiles"] as JArray;
                int index = ProfileBox.SelectedIndex < 0 ? 0 : ProfileBox.SelectedIndex;
                if (profiles == null || index < 0 || index >= profiles.Count)
                    throw new InvalidDataException(T("The selected profile was not found."));
                JObject profile = profiles[index] as JObject;
                if (profile == null) throw new InvalidDataException(T("The selected profile was not found."));
                JObject speedCalculation = profile["Input speed calculation parameters"] as JObject;
                if (speedCalculation == null)
                    throw new InvalidDataException(T("Input speed calculation parameters were not found."));

                speedCalculation["Time in ms after which an input is weighted at half its original value."] = inputSmoothing;
                speedCalculation["Time in ms after which scale is weighted at half its original value."] = sensitivitySmoothing;
                speedCalculation["Time in ms after which an output is weighted at half its original value."] = outputSmoothing;
                profile["Input Speed Cap"] = inputSpeedCap;

                Tuple<DriverConfig, string> validation = DriverConfig.Convert(edited.ToString(Formatting.None));
                if (validation == null || validation.Item1 == null)
                    throw new InvalidDataException(T("The original engine rejected the configuration.") + " " + (validation == null ? String.Empty : validation.Item2));

                string backupDirectory = IOPath.Combine(rootDirectory, "backups", "modern-ui");
                Directory.CreateDirectory(backupDirectory);
                backupPath = IOPath.Combine(backupDirectory, "smoothing-settings-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json");
                File.Copy(settingsPath, backupPath, false);
                SettingsStore.PruneOldBackups(backupDirectory, SettingsStore.DefaultMaximumBackups);
                SettingsStore.WriteTextAtomically(settingsPath, edited.ToString(Formatting.Indented));
                int exitCode = await RunSettingsWriter();
                if (exitCode != 0) throw new InvalidOperationException("writer.exe retornou o código " + exitCode + ".");

                settings = JObject.Parse(File.ReadAllText(settingsPath));
                LoadAdvancedSettings();
                SetAdvancedDriverStatus("Smoothing settings applied", true);
                DriverStatus.Text = T("Active");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107));
            }
            catch (Exception ex)
            {
                if (backupPath != null && File.Exists(backupPath)) File.Copy(backupPath, settingsPath, true);
                SetAdvancedDriverStatus("Smoothing settings were not applied", false);
                MessageBox.Show(ex.Message, T("Smoothing & Stability"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ResetSmoothingSettings_Click(object sender, RoutedEventArgs e)
        {
            settings = JObject.Parse(File.ReadAllText(settingsPath));
            LoadAdvancedSettings();
            SetAdvancedDriverStatus("Values reloaded from settings.json", true);
        }

        private async void ApplyAxisSettings_Click(object sender, RoutedEventArgs e)
        {
            string backupPath = null;
            try
            {
                EnsureNoDriverOperationInProgress();
                double leftRightRatio = ReadNumber(AxisLeftRightBox, "Left / Right Ratio");
                double upDownRatio = ReadNumber(AxisUpDownBox, "Up / Down Ratio");
                double angleSnapping = ReadNumber(AxisSnapBox, "Angle Snapping (degrees)");

                if (leftRightRatio < 0.10 || leftRightRatio > 10.00 || upDownRatio < 0.10 || upDownRatio > 10.00)
                    throw new InvalidDataException(T("Directional ratios must be between 0.10 and 10.00."));
                if (angleSnapping < 0.00 || angleSnapping > 45.00)
                    throw new InvalidDataException(T("Angle Snapping must be between 0 and 45 degrees."));

                JObject edited = JObject.Parse(File.ReadAllText(settingsPath));
                JArray profiles = edited["profiles"] as JArray;
                int index = ProfileBox.SelectedIndex < 0 ? 0 : ProfileBox.SelectedIndex;
                if (profiles == null || index < 0 || index >= profiles.Count)
                    throw new InvalidDataException(T("The selected profile was not found."));
                JObject profile = profiles[index] as JObject;
                if (profile == null) throw new InvalidDataException(T("The selected profile was not found."));

                profile["L/R output DPI ratio (left sens multiplier)"] = leftRightRatio;
                profile["U/D output DPI ratio (up sens multiplier)"] = upDownRatio;
                profile["Degrees of angle snapping"] = angleSnapping;

                Tuple<DriverConfig, string> validation = DriverConfig.Convert(edited.ToString(Formatting.None));
                if (validation == null || validation.Item1 == null)
                    throw new InvalidDataException(T("The original engine rejected the configuration.") + " " + (validation == null ? String.Empty : validation.Item2));

                string backupDirectory = IOPath.Combine(rootDirectory, "backups", "modern-ui");
                Directory.CreateDirectory(backupDirectory);
                backupPath = IOPath.Combine(backupDirectory, "axis-settings-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json");
                File.Copy(settingsPath, backupPath, false);
                SettingsStore.PruneOldBackups(backupDirectory, SettingsStore.DefaultMaximumBackups);
                SettingsStore.WriteTextAtomically(settingsPath, edited.ToString(Formatting.Indented));
                int exitCode = await RunSettingsWriter();
                if (exitCode != 0) throw new InvalidOperationException("writer.exe retornou o código " + exitCode + ".");

                settings = JObject.Parse(File.ReadAllText(settingsPath));
                LoadProfile(index);
                LoadAdvancedSettings();
                SetAdvancedDriverStatus("Axis settings applied", true);
                DriverStatus.Text = T("Active");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107));
            }
            catch (Exception ex)
            {
                if (backupPath != null && File.Exists(backupPath)) File.Copy(backupPath, settingsPath, true);
                SetAdvancedDriverStatus("Axis settings were not applied", false);
                MessageBox.Show(ex.Message, T("Directional Adjustments (Advanced)"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ResetAxisSettings_Click(object sender, RoutedEventArgs e)
        {
            settings = JObject.Parse(File.ReadAllText(settingsPath));
            int index = ProfileBox.SelectedIndex < 0 ? 0 : ProfileBox.SelectedIndex;
            LoadProfile(index);
            LoadAdvancedSettings();
            SetAdvancedDriverStatus("Values reloaded from settings.json", true);
        }

        private void TestDriver_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                DriverConfig active = DriverConfig.GetActive();
                int profiles = active == null || active.profiles == null ? 0 : active.profiles.Count;
                SetAdvancedDriverStatus(profiles > 0 ? "Connected — acceleration active" : "Connected — acceleration disabled", true);
            }
            catch (Exception ex)
            {
                SetAdvancedDriverStatus("Driver communication failed", false);
                MessageBox.Show(ex.Message, T("Driver Control"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void ApplyCurrentProfile_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                EnsureNoDriverOperationInProgress();
                int exitCode = await RunSettingsWriter();
                if (exitCode != 0) throw new InvalidOperationException("writer.exe retornou o código " + exitCode + ".");
                SetAdvancedDriverStatus("Connected — saved configuration reapplied", true);
                DriverStatus.Text = T("Active");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107));
            }
            catch (Exception ex)
            {
                SetAdvancedDriverStatus("Profile apply failed", false);
                MessageBox.Show(ex.Message, T("Driver Control"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void DisableAcceleration_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                DriverConfig.Deactivate();
                SetAdvancedDriverStatus("Connected — acceleration disabled", true);
                DriverStatus.Text = T("Disabled");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(255, 188, 82));
            }
            catch (Exception ex)
            {
                SetAdvancedDriverStatus("Could not disable acceleration", false);
                MessageBox.Show(ex.Message, T("Driver Control"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private JObject CreateEditedSettings()
        {
            JObject edited = (JObject)settings.DeepClone();
            JArray profiles = (JArray)edited["profiles"];
            int index = ProfileBox.SelectedIndex < 0 ? 0 : ProfileBox.SelectedIndex;
            JObject profile = (JObject)profiles[index];
            JObject accel = (JObject)profile["Whole or horizontal accel parameters"];
            JObject domain = (JObject)profile["Stretches domain for horizontal vs vertical inputs"];
            JObject range = (JObject)profile["Stretches accel range for horizontal vs vertical inputs"];

            profile["Output DPI"] = ReadNumber(SensBox, "Sens Multiplier") * 1000.0;
            profile["Y/X output DPI ratio (vertical sens multiplier)"] = ReadNumber(RatioBox, "Y / X Ratio");
            profile["Degrees of rotation"] = ReadNumber(RotationBox, "Rotation");
            string selectedMode = SelectedMode();
            accel["mode"] = selectedMode;
            if (String.Equals(selectedMode, "natural", StringComparison.OrdinalIgnoreCase))
            {
                accel["Gain / Velocity"] = GainToggle.IsChecked == true;
                accel["decayRate"] = ReadNumber(DecayBox, "Decay Rate");
                accel["inputOffset"] = ReadNumber(OffsetBox, "Input Offset");
                accel["limit"] = ReadNumber(LimitBox, "Limit");
            }
            else if (String.Equals(selectedMode, "classic", StringComparison.OrdinalIgnoreCase))
            {
                double acceleration = ReadNumber(ClassicAccelerationBox, "Acceleration Rate");
                double exponent = ReadNumber(ClassicExponentBox, "Classic Exponent");
                double offset = ReadNumber(ClassicOffsetBox, "Input Offset");
                double capInput = ReadNumber(ClassicCapInputBox, "Input Cap");
                double capOutput = ReadNumber(ClassicCapOutputBox, "Output Cap");
                if (acceleration < 0 || exponent <= 0 || offset < 0 || capInput < 0 || capOutput < 0)
                    throw new InvalidDataException(T("Classic parameters cannot be negative, and the exponent must be greater than zero."));
                accel["Gain / Velocity"] = ClassicGainToggle.IsChecked == true;
                accel["acceleration"] = acceleration;
                accel["exponentClassic"] = exponent;
                accel["inputOffset"] = offset;
                JObject cap = accel["Cap / Jump"] as JObject;
                if (cap == null)
                {
                    cap = new JObject();
                    accel["Cap / Jump"] = cap;
                }
                cap["x"] = capInput;
                cap["y"] = capOutput;
                accel["Cap mode"] = SelectedClassicCapMode();
            }
            else if (String.Equals(selectedMode, "lut", StringComparison.OrdinalIgnoreCase))
            {
                if (lutWorkingPoints.Count < 2)
                    throw new InvalidDataException(T("The configuration was rejected by the original Raw Accel engine."));
                JArray data = new JArray();
                foreach (Point point in lutWorkingPoints)
                {
                    data.Add(point.X);
                    data.Add(point.Y);
                }
                accel["data"] = data;
            }
            if (domain != null) domain["y"] = ReadNumber(AnisotropyBox, "Anisotropy");
            if (range != null) range["y"] = ReadNumber(VerticalRangeBox, "Vertical Accel Strength");
            return edited;
        }

        private async void Apply_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                EnsureNoDriverOperationInProgress();
                bool applyingLut = String.Equals(SelectedMode(), "lut", StringComparison.OrdinalIgnoreCase);
                if (applyingLut && !TryUseTypedLutPoints(false))
                    throw new InvalidDataException(T("Invalid LUT points. Use x,y;x,y with at least two points in ascending input-speed order."));
                List<Point> appliedLutPoints = applyingLut
                    ? lutWorkingPoints.Select(point => new Point(point.X, point.Y)).ToList()
                    : null;
                int appliedLutSelection = selectedLutPointIndex;
                int appliedProfileIndex = ProfileBox.SelectedIndex < 0 ? 0 : ProfileBox.SelectedIndex;
                JObject edited = CreateEditedSettings();
                Tuple<DriverConfig, string> validation = DriverConfig.Convert(edited.ToString(Formatting.None));
                if (validation == null || validation.Item1 == null)
                    throw new InvalidDataException(T("The configuration was rejected by the original Raw Accel engine.") + " " +
                        (validation == null ? String.Empty : validation.Item2));
                string backupDirectory = IOPath.Combine(rootDirectory, "backups", "modern-ui");
                Directory.CreateDirectory(backupDirectory);
                string backupPath = IOPath.Combine(backupDirectory, "settings-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json");
                File.Copy(settingsPath, backupPath, false);
                SettingsStore.PruneOldBackups(backupDirectory, SettingsStore.DefaultMaximumBackups);
                SettingsStore.WriteTextAtomically(settingsPath, edited.ToString(Formatting.Indented));
                if (applyingLut)
                    VerifySavedLutPoints(settingsPath, appliedProfileIndex, appliedLutPoints);

                int exitCode = await RunSettingsWriter();
                if (exitCode != 0)
                    throw new InvalidOperationException(currentLanguage == "pt-BR"
                        ? "writer.exe retornou o código " + exitCode + "."
                        : "writer.exe returned code " + exitCode + ".");

                string selectedName = ProfileBox.SelectedItem == null ? null : ProfileBox.SelectedItem.ToString();
                LoadSettings(selectedName);
                if (applyingLut && String.Equals(SelectedMode(), "lut", StringComparison.OrdinalIgnoreCase))
                {
                    lutWorkingPoints.Clear();
                    lutWorkingPoints.AddRange(appliedLutPoints);
                    selectedLutPointIndex = appliedLutSelection >= 0 && appliedLutSelection < lutWorkingPoints.Count
                        ? appliedLutSelection
                        : -1;
                    activeLutPointIndex = -1;
                    UpdateLutPointsDisplay();
                    DrawChart();
                }
                DriverStatus.Text = T("Active");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(32, 197, 107));
            }
            catch (Exception ex)
            {
                DriverStatus.Text = T("Apply failed");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(255, 59, 78));
                MessageBox.Show(T("No configuration was applied.") + "\n\n" + ex.Message,
                    "Raw Accel Reimagined", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void VerifySavedLutPoints(string path, int profileIndex, IList<Point> expectedPoints)
        {
            JObject saved = JObject.Parse(File.ReadAllText(path));
            JArray profiles = saved["profiles"] as JArray;
            JObject profile = profiles != null && profileIndex >= 0 && profileIndex < profiles.Count
                ? profiles[profileIndex] as JObject
                : null;
            JObject accel = profile == null ? null : profile["Whole or horizontal accel parameters"] as JObject;
            JArray data = accel == null ? null : accel["data"] as JArray;
            if (data == null || data.Count != expectedPoints.Count * 2)
                throw new InvalidDataException(T("The LUT points could not be persisted correctly."));

            for (int i = 0; i < expectedPoints.Count; i++)
            {
                double savedX;
                double savedY;
                if (!TryReadJsonDouble(data[i * 2], out savedX) ||
                    !TryReadJsonDouble(data[i * 2 + 1], out savedY) ||
                    Math.Abs(savedX - expectedPoints[i].X) > 0.000001 ||
                    Math.Abs(savedY - expectedPoints[i].Y) > 0.000001)
                    throw new InvalidDataException(T("The LUT points could not be persisted correctly."));
            }
        }

        private void Reset_Click(object sender, RoutedEventArgs e)
        {
            string selectedName = ProfileBox.SelectedItem == null ? null : ProfileBox.SelectedItem.ToString();
            string confirmation = currentLanguage == "pt-BR"
                ? "Restaurar os valores padrão do perfil \"" + selectedName + "\"?\n\nEsta ação altera somente a prévia. O arquivo e o driver só serão modificados se você clicar em Salvar e aplicar."
                : "Restore the default values for profile \"" + selectedName + "\"?\n\nThis changes only the preview. The file and driver will be modified only if you click Save & Apply.";
            if (MessageBox.Show(this, confirmation, T("Restore Defaults"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            try
            {
                int index = ProfileBox.SelectedIndex < 0 ? 0 : ProfileBox.SelectedIndex;
                DriverConfig defaultConfig = DriverConfig.GetDefault();
                JObject defaultJson = defaultConfig == null ? null : defaultConfig.ToJObject();
                JArray defaultProfiles = defaultJson == null ? null : defaultJson["profiles"] as JArray;
                JArray currentProfiles = settings == null ? null : settings["profiles"] as JArray;
                if (defaultProfiles == null || defaultProfiles.Count == 0 || currentProfiles == null || index >= currentProfiles.Count)
                    throw new InvalidDataException(T("The original engine rejected the configuration."));

                JObject previewSettings = (JObject)settings.DeepClone();
                JArray previewProfiles = (JArray)previewSettings["profiles"];
                JObject defaultProfile = (JObject)defaultProfiles[0].DeepClone();
                defaultProfile["name"] = selectedName;
                previewProfiles[index] = defaultProfile;

                JObject savedSettingsReference = settings;
                try
                {
                    settings = previewSettings;
                    LoadProfile(index);
                }
                finally
                {
                    settings = savedSettingsReference;
                }
                UpdateProfileAssignmentNotice();
                DriverStatus.Text = T("Pending — press Save & Apply");
                DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(255, 188, 82));
                DrawChart();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, T("Restore Defaults"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ProfileBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!loading && settings != null && ProfileBox.SelectedIndex >= 0)
            {
                LoadProfile(ProfileBox.SelectedIndex);
                LoadAdvancedSettings();
            }
        }

        private void ChartCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            DrawChart();
        }

        private void AdvancedPreview_ValueChanged(object sender, TextChangedEventArgs e)
        {
            if (!IsLoaded || loading) return;
            DrawSmoothingPreview();
            DrawAxisPreview();
        }

        private void SmoothingPreviewCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            DrawSmoothingPreview();
        }

        private void AxisPreviewCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            DrawAxisPreview();
        }

        private static double PreviewNumber(string text, double defaultValue)
        {
            return CurveMath.ParseNumber(text, defaultValue);
        }

        private static double PreviewClamp(double value, double minimum, double maximum)
        {
            return CurveMath.Clamp(value, minimum, maximum);
        }

        private static List<double> SmoothPreviewValues(IList<double> source, double halfLife, double cap)
        {
            return CurveMath.SmoothValues(source, halfLife, cap);
        }

        private void DrawSmoothingPreview()
        {
            if (SmoothingPreviewCanvas == null || SmoothingPreviewCanvas.ActualWidth < 160 || SmoothingPreviewCanvas.ActualHeight < 80) return;
            SmoothingPreviewCanvas.Children.Clear();

            double inputHalfLife = PreviewClamp(PreviewNumber(InputSmoothingBox == null ? null : InputSmoothingBox.Text, 0), 0, 100);
            double scaleHalfLife = PreviewClamp(PreviewNumber(SensitivitySmoothingBox == null ? null : SensitivitySmoothingBox.Text, 0), 0, 100);
            double outputHalfLife = PreviewClamp(PreviewNumber(OutputSmoothingBox == null ? null : OutputSmoothingBox.Text, 0), 0, 100);
            double cap = PreviewClamp(PreviewNumber(InputSpeedCapBox == null ? null : InputSpeedCapBox.Text, 0), 0, 1000);
            List<double> raw = new List<double> { 3, 5, 10, 34, 46, 13, 7, 39, 19, 28, 44, 12 };
            List<double> stabilized = SmoothPreviewValues(raw, inputHalfLife, cap);
            stabilized = SmoothPreviewValues(stabilized, scaleHalfLife, 0);
            stabilized = SmoothPreviewValues(stabilized, outputHalfLife, 0);

            double width = SmoothingPreviewCanvas.ActualWidth;
            double height = SmoothingPreviewCanvas.ActualHeight;
            double left = 8, top = 18, right = 8, bottom = 16;
            double plotWidth = Math.Max(1, width - left - right);
            double plotHeight = Math.Max(1, height - top - bottom);
            double maximum = Math.Max(50, raw.Max() * 1.12);
            if (cap > 0 && cap < 80) maximum = Math.Max(maximum, cap * 1.14);

            for (int i = 0; i <= 4; i++)
            {
                double y = top + plotHeight * i / 4.0;
                AddPreviewLine(SmoothingPreviewCanvas, left, y, left + plotWidth, y, Color.FromRgb(38, 56, 82), 1, true);
            }
            if (cap > 0 && cap < maximum)
            {
                double capY = top + plotHeight - cap / maximum * plotHeight;
                AddPreviewLine(SmoothingPreviewCanvas, left, capY, left + plotWidth, capY, Color.FromRgb(255, 188, 82), 1.2, true);
                AddPreviewText(SmoothingPreviewCanvas, T("Input cap") + " " + FormatNumber(cap), left + 5, Math.Max(1, capY - 16), Color.FromRgb(255, 188, 82), 10);
            }
            AddPreviewSeries(SmoothingPreviewCanvas, raw, left, top, plotWidth, plotHeight, maximum, Color.FromRgb(133, 155, 187), 1.6);
            AddPreviewSeries(SmoothingPreviewCanvas, stabilized, left, top, plotWidth, plotHeight, maximum, Color.FromRgb(33, 185, 255), 2.5);
            AddPreviewText(SmoothingPreviewCanvas, "━ " + T("Raw input"), left, 0, Color.FromRgb(133, 155, 187), 10);
            AddPreviewText(SmoothingPreviewCanvas, "━ " + T("Stabilized response"), left + 108, 0, Color.FromRgb(33, 185, 255), 10);
        }

        private void DrawAxisPreview()
        {
            if (AxisPreviewCanvas == null || AxisPreviewCanvas.ActualWidth < 180 || AxisPreviewCanvas.ActualHeight < 80) return;
            AxisPreviewCanvas.Children.Clear();

            double leftRatio = PreviewClamp(PreviewNumber(AxisLeftRightBox == null ? null : AxisLeftRightBox.Text, 1), 0.1, 10);
            double upRatio = PreviewClamp(PreviewNumber(AxisUpDownBox == null ? null : AxisUpDownBox.Text, 1), 0.1, 10);
            double snapping = PreviewClamp(PreviewNumber(AxisSnapBox == null ? null : AxisSnapBox.Text, 0), 0, 45);
            double width = AxisPreviewCanvas.ActualWidth;
            double height = AxisPreviewCanvas.ActualHeight;
            Point center = new Point(width * 0.27, height * 0.59);
            double baseLength = Math.Min(48, Math.Max(28, height * 0.27));
            double rightLength = AxisArrowLength(1, baseLength);
            double leftLength = AxisArrowLength(leftRatio, baseLength);
            double upLength = AxisArrowLength(upRatio, baseLength);
            double downLength = AxisArrowLength(1, baseLength);
            Color axisColor = Color.FromRgb(33, 185, 255);
            AddPreviewLine(AxisPreviewCanvas, center.X - leftLength, center.Y, center.X + rightLength, center.Y, Color.FromRgb(58, 83, 117), 1, false);
            AddPreviewLine(AxisPreviewCanvas, center.X, center.Y - upLength, center.X, center.Y + downLength, Color.FromRgb(58, 83, 117), 1, false);
            AddPreviewArrow(AxisPreviewCanvas, center, new Point(center.X - leftLength, center.Y), axisColor);
            AddPreviewArrow(AxisPreviewCanvas, center, new Point(center.X + rightLength, center.Y), axisColor);
            AddPreviewArrow(AxisPreviewCanvas, center, new Point(center.X, center.Y - upLength), axisColor);
            AddPreviewArrow(AxisPreviewCanvas, center, new Point(center.X, center.Y + downLength), axisColor);
            AddPreviewText(AxisPreviewCanvas, "← " + FormatNumber(leftRatio) + "×", center.X - leftLength - 47, center.Y - 8, axisColor, 11);
            AddPreviewText(AxisPreviewCanvas, "1.00× →", center.X + rightLength + 6, center.Y - 8, axisColor, 11);
            AddPreviewText(AxisPreviewCanvas, "↑ " + FormatNumber(upRatio) + "×", center.X - 18, center.Y - upLength - 19, axisColor, 11);
            AddPreviewText(AxisPreviewCanvas, "1.00× ↓", center.X - 18, center.Y + downLength + 4, axisColor, 11);

            Point exampleCenter = new Point(width * 0.74, height * 0.59);
            double exampleLength = Math.Min(58, Math.Max(38, height * 0.34));
            double angleRadians = 8 * Math.PI / 180.0;
            Point rawEnd = new Point(exampleCenter.X + exampleLength * Math.Cos(angleRadians), exampleCenter.Y - exampleLength * Math.Sin(angleRadians));
            AddPreviewText(AxisPreviewCanvas, T("Example: movement 8° above horizontal"), exampleCenter.X - 72, 0, Color.FromRgb(143, 160, 184), 10);
            AddPreviewLine(AxisPreviewCanvas, exampleCenter.X - 8, exampleCenter.Y, exampleCenter.X + exampleLength + 10, exampleCenter.Y, Color.FromRgb(58, 83, 117), 1, true);
            AddPreviewArrow(AxisPreviewCanvas, exampleCenter, rawEnd, Color.FromRgb(255, 188, 82));
            bool corrected = snapping >= 8;
            if (corrected)
            {
                AddPreviewArrow(AxisPreviewCanvas, exampleCenter, new Point(exampleCenter.X + exampleLength, exampleCenter.Y), Color.FromRgb(33, 185, 255));
                AddPreviewText(AxisPreviewCanvas, T("Corrected to horizontal"), exampleCenter.X - 42, exampleCenter.Y + 25, Color.FromRgb(33, 185, 255), 10);
            }
            else
            {
                AddPreviewText(AxisPreviewCanvas, T("No correction at this angle"), exampleCenter.X - 46, exampleCenter.Y + 25, Color.FromRgb(255, 188, 82), 10);
            }
        }

        private static double AxisArrowLength(double ratio, double baseLength)
        {
            return CurveMath.AxisArrowLength(ratio, baseLength);
        }

        private static void AddPreviewLine(Canvas canvas, double x1, double y1, double x2, double y2, Color color, double thickness, bool dashed)
        {
            Line line = new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = new SolidColorBrush(color), StrokeThickness = thickness, IsHitTestVisible = false };
            if (dashed) line.StrokeDashArray = new DoubleCollection(new double[] { 2, 4 });
            canvas.Children.Add(line);
        }

        private static void AddPreviewSeries(Canvas canvas, IList<double> values, double left, double top, double width, double height, double maximum, Color color, double thickness)
        {
            if (values == null || values.Count < 2) return;
            Polyline line = new Polyline { Stroke = new SolidColorBrush(color), StrokeThickness = thickness, IsHitTestVisible = false };
            for (int i = 0; i < values.Count; i++)
            {
                double x = left + width * i / (values.Count - 1.0);
                double y = top + height - PreviewClamp(values[i] / maximum, 0, 1) * height;
                line.Points.Add(new Point(x, y));
            }
            canvas.Children.Add(line);
        }

        private static void AddPreviewArrow(Canvas canvas, Point start, Point end, Color color)
        {
            AddPreviewLine(canvas, start.X, start.Y, end.X, end.Y, color, 2, false);
            Vector direction = start - end;
            if (direction.LengthSquared < 0.1) return;
            direction.Normalize();
            Vector side = new Vector(-direction.Y, direction.X);
            Point wingOne = end + direction * 8 + side * 4;
            Point wingTwo = end + direction * 8 - side * 4;
            AddPreviewLine(canvas, end.X, end.Y, wingOne.X, wingOne.Y, color, 2, false);
            AddPreviewLine(canvas, end.X, end.Y, wingTwo.X, wingTwo.Y, color, 2, false);
        }

        private static void AddPreviewText(Canvas canvas, string text, double left, double top, Color color, double fontSize)
        {
            TextBlock label = new TextBlock { Text = text, Foreground = new SolidColorBrush(color), FontSize = fontSize, IsHitTestVisible = false };
            Canvas.SetLeft(label, left);
            Canvas.SetTop(label, top);
            canvas.Children.Add(label);
        }

        private void ConvertToFreeEdit_Click(object sender, RoutedEventArgs e)
        {
            if (settings == null) return;
            if (MessageBox.Show(this, T("The current curve will be converted to LUT points. Its shape will be preserved approximately, but the original mathematical mode will be replaced. Continue?"),
                T("Free Edit Conversion"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            List<double> sampled = CalculateCurve(DefaultChartInputMaximum);
            if (sampled == null || sampled.Count < 2) return;
            double sensitivity = Math.Max(0.0001, ParseOrDefault(SensBox.Text, 1));
            PushLutUndoState();
            lutWorkingPoints.Clear();
            for (int i = 0; i <= 8; i++)
            {
                double input = i * 5.0;
                int sampleIndex = Math.Min(sampled.Count - 1, (int)Math.Round((sampled.Count - 1) * input / 40.0));
                double output = input == 0 ? 0 : input * sampled[sampleIndex] / sensitivity;
                lutWorkingPoints.Add(new Point(input, Math.Max(0, output)));
            }
            selectedLutPointIndex = -1;
            SelectMode("lut");
            UpdateLutPointsDisplay();
            MarkCurvePendingAndRedraw();
        }

        private void AddLutPoint_Click(object sender, RoutedEventArgs e)
        {
            if (lutWorkingPoints.Count < 2) InitializeIdentityLutPoints();
            if (lutWorkingPoints.Count >= MaximumLutPoints) return;
            int gapIndex = 0;
            double largestGap = Double.MinValue;
            for (int i = 0; i < lutWorkingPoints.Count - 1; i++)
            {
                double gap = lutWorkingPoints[i + 1].X - lutWorkingPoints[i].X;
                if (gap > largestGap)
                {
                    largestGap = gap;
                    gapIndex = i;
                }
            }
            if (largestGap < 0.5) return;
            Point first = lutWorkingPoints[gapIndex];
            Point second = lutWorkingPoints[gapIndex + 1];
            PushLutUndoState();
            lutWorkingPoints.Insert(gapIndex + 1, new Point((first.X + second.X) / 2.0, (first.Y + second.Y) / 2.0));
            selectedLutPointIndex = gapIndex + 1;
            UpdateLutPointsDisplay();
            MarkCurvePendingAndRedraw();
        }

        private void RemoveLutPoint_Click(object sender, RoutedEventArgs e)
        {
            if (selectedLutPointIndex <= 0 || selectedLutPointIndex >= lutWorkingPoints.Count - 1 || lutWorkingPoints.Count <= 2) return;
            PushLutUndoState();
            lutWorkingPoints.RemoveAt(selectedLutPointIndex);
            selectedLutPointIndex = -1;
            UpdateLutPointsDisplay();
            MarkCurvePendingAndRedraw();
        }

        private void MarkCurvePendingAndRedraw()
        {
            UpdateLutHistoryButtons();
            DriverStatus.Text = T("Pending — press Save & Apply");
            DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(255, 188, 82));
            DrawChart();
        }

        private void CurveDragHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            Ellipse handle = sender as Ellipse;
            string handleName = handle == null ? null : Convert.ToString(handle.Tag);
            if (String.IsNullOrEmpty(handleName)) return;
            if (handleName.StartsWith("lut:", StringComparison.Ordinal))
            {
                int pointIndex;
                if (!String.Equals(SelectedMode(), "lut", StringComparison.OrdinalIgnoreCase) ||
                    !Int32.TryParse(handleName.Substring(4), out pointIndex) || pointIndex <= 0 || pointIndex >= lutWorkingPoints.Count) return;
                PushLutUndoState();
                activeCurveHandle = "lut";
                activeLutPointIndex = pointIndex;
                selectedLutPointIndex = pointIndex;
                lutDragStartValue = lutWorkingPoints[pointIndex];
                UpdateLutPointsDisplay();
            }
            else
            {
                activeCurveHandle = handleName;
                if (String.Equals(SelectedMode(), "natural", StringComparison.OrdinalIgnoreCase))
                {
                    curveDragStartValue = handleName == "offset" ? ParseOrDefault(OffsetBox.Text, 0) :
                        handleName == "decay" ? ParseOrDefault(DecayBox.Text, 1) : ParseOrDefault(LimitBox.Text, 1);
                }
                else if (String.Equals(SelectedMode(), "classic", StringComparison.OrdinalIgnoreCase) && handleName.StartsWith("classic-", StringComparison.Ordinal))
                {
                    curveDragStartValue = handleName == "classic-offset" ? ParseOrDefault(ClassicOffsetBox.Text, 0) :
                        handleName == "classic-rate" ? ParseOrDefault(ClassicAccelerationBox.Text, 0.005) :
                        handleName == "classic-exponent" ? ParseOrDefault(ClassicExponentBox.Text, 2) :
                        ParseOrDefault(ClassicCapInputBox.Text, 15);
                    curveDragStartSecondaryValue = ParseOrDefault(ClassicCapOutputBox.Text, 1.5);
                }
                else
                {
                    activeCurveHandle = null;
                    return;
                }
            }
            curveDragStart = e.GetPosition(ChartCanvas);
            lastCurveDragRenderTick = Environment.TickCount;
            ChartCanvas.CaptureMouse();
            e.Handled = true;
        }

        private void ChartCanvas_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!String.Equals(SelectedMode(), "lut", StringComparison.OrdinalIgnoreCase) || lutWorkingPoints.Count < 2) return;
            Point position = e.GetPosition(ChartCanvas);
            double sensitivity = Math.Max(0.0001, ParseOrDefault(SensBox.Text, 1));
            int nearest = -1;
            double nearestDistance = 22 * 22;
            for (int i = 1; i < lutWorkingPoints.Count; i++)
            {
                Point point = lutWorkingPoints[i];
                if (point.X <= 0 || point.X > chartXMax) continue;
                double ratio = point.Y / point.X * sensitivity;
                double x = chartPlotLeft + point.X / chartXMax * chartPlotWidth;
                double y = chartPlotTop + chartPlotHeight - (ratio - chartYMin) / (chartYMax - chartYMin) * chartPlotHeight;
                double distance = (position.X - x) * (position.X - x) + (position.Y - y) * (position.Y - y);
                if (distance <= nearestDistance)
                {
                    nearest = i;
                    nearestDistance = distance;
                }
            }
            if (nearest < 0) return;
            PushLutUndoState();
            activeCurveHandle = "lut";
            activeLutPointIndex = nearest;
            selectedLutPointIndex = nearest;
            lutDragStartValue = lutWorkingPoints[nearest];
            curveDragStart = position;
            lastCurveDragRenderTick = Environment.TickCount;
            UpdateLutPointsDisplay();
            ChartCanvas.CaptureMouse();
            e.Handled = true;
        }

        private void ChartCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            if (String.IsNullOrEmpty(activeCurveHandle) || e.LeftButton != MouseButtonState.Pressed || chartPlotWidth <= 0 || chartPlotHeight <= 0) return;
            Point position = e.GetPosition(ChartCanvas);
            if (activeCurveHandle == "lut" && activeLutPointIndex > 0 && activeLutPointIndex < lutWorkingPoints.Count)
            {
                double minimumX = lutWorkingPoints[activeLutPointIndex - 1].X + MinimumLutPointGap;
                double maximumX = activeLutPointIndex + 1 < lutWorkingPoints.Count
                    ? lutWorkingPoints[activeLutPointIndex + 1].X - MinimumLutPointGap : chartXMax;
                double input = Math.Max(minimumX, Math.Min(maximumX, (position.X - chartPlotLeft) / chartPlotWidth * chartXMax));
                double sensitivity = Math.Max(0.0001, ParseOrDefault(SensBox.Text, 1));
                double startingRatio = lutDragStartValue.X <= 0 ? sensitivity : lutDragStartValue.Y / lutDragStartValue.X * sensitivity;
                double verticalTravel = position.Y - curveDragStart.Y;
                double responseRange = Math.Max(2, startingRatio * 2.0);
                double ratio = Math.Max(0.01, startingRatio - verticalTravel / chartPlotHeight * responseRange);
                lutWorkingPoints[activeLutPointIndex] = new Point(input, input * ratio / sensitivity);
                UpdateLutPointsDisplay();
            }
            else if (activeCurveHandle == "offset")
            {
                double offset = (position.X - chartPlotLeft) / chartPlotWidth * 40.0;
                OffsetBox.Text = FormatNumber(Math.Max(0, Math.Min(40, offset)));
            }
            else if (activeCurveHandle == "decay")
            {
                double horizontalTravel = position.X - curveDragStart.X;
                double responseWidth = Math.Max(80, chartPlotWidth / 4.0);
                double decay = curveDragStartValue * Math.Exp(-horizontalTravel / responseWidth);
                DecayBox.Text = FormatNumber(Math.Max(0.01, Math.Min(20, decay)));
            }
            else if (activeCurveHandle == "limit")
            {
                double verticalTravel = position.Y - curveDragStart.Y;
                double responseRange = Math.Max(5, curveDragStartValue * 2.0);
                double limit = curveDragStartValue - verticalTravel / chartPlotHeight * responseRange;
                LimitBox.Text = FormatNumber(Math.Max(0, Math.Min(100, limit)));
            }
            else if (activeCurveHandle == "classic-offset")
            {
                double offset = (position.X - chartPlotLeft) / chartPlotWidth * 40.0;
                ClassicOffsetBox.Text = FormatNumber(Math.Max(0, Math.Min(40, offset)));
            }
            else if (activeCurveHandle == "classic-rate")
            {
                double verticalTravel = position.Y - curveDragStart.Y;
                double responseHeight = Math.Max(80, chartPlotHeight / 3.0);
                double rate = Math.Max(0.000001, curveDragStartValue) * Math.Exp(-verticalTravel / responseHeight);
                ClassicAccelerationBox.Text = FormatFlexibleNumber(Math.Max(0.000001, Math.Min(10, rate)));
            }
            else if (activeCurveHandle == "classic-exponent")
            {
                double verticalTravel = position.Y - curveDragStart.Y;
                double exponent = curveDragStartValue + verticalTravel / chartPlotHeight * 6.0;
                ClassicExponentBox.Text = FormatNumber(Math.Max(0.05, Math.Min(10, exponent)));
            }
            else if (activeCurveHandle == "classic-cap")
            {
                string capMode = SelectedClassicCapMode();
                double horizontalTravel = position.X - curveDragStart.X;
                double verticalTravel = position.Y - curveDragStart.Y;
                double capInput = Math.Max(0.01, Math.Min(40, curveDragStartValue + horizontalTravel / chartPlotWidth * 40.0));
                double responseHeight = Math.Max(80, chartPlotHeight / 2.0);
                double capOutput = Math.Max(0.01, curveDragStartSecondaryValue) * Math.Exp(-verticalTravel / responseHeight);
                capOutput = Math.Max(0.01, Math.Min(100, capOutput));
                if (!String.Equals(capMode, "output", StringComparison.OrdinalIgnoreCase)) ClassicCapInputBox.Text = FormatNumber(capInput);
                if (!String.Equals(capMode, "input", StringComparison.OrdinalIgnoreCase)) ClassicCapOutputBox.Text = FormatNumber(capOutput);
            }

            DriverStatus.Text = T("Pending — press Save & Apply");
            DriverStatus.Foreground = new SolidColorBrush(Color.FromRgb(255, 188, 82));
            int now = Environment.TickCount;
            if (unchecked((uint)(now - lastCurveDragRenderTick)) >= 24)
            {
                lastCurveDragRenderTick = now;
                DrawChart();
            }
        }

        private void ChartCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (String.IsNullOrEmpty(activeCurveHandle)) return;
            activeCurveHandle = null;
            activeLutPointIndex = -1;
            ChartCanvas.ReleaseMouseCapture();
            DrawChart();
            e.Handled = true;
        }

        private void ChartCanvas_LostMouseCapture(object sender, MouseEventArgs e)
        {
            activeCurveHandle = null;
            activeLutPointIndex = -1;
        }

        private void DrawChart()
        {
            if (!IsLoaded || ChartCanvas.ActualWidth < 200 || ChartCanvas.ActualHeight < 150 || settings == null) return;
            ChartCanvas.Children.Clear();
            chartXMax = GetChartInputMaximum();
            List<double> values = CalculateCurve(chartXMax);
            if (values.Count == 0) return;
            displayedCurve = values;
            mouseMarker = null;
            mouseGuide = null;
            mouseMarkerLabel = null;

            double width = ChartCanvas.ActualWidth;
            double height = ChartCanvas.ActualHeight;
            double left = 72, right = 24, top = 30, bottom = 58;
            double plotWidth = Math.Max(1, width - left - right);
            double plotHeight = Math.Max(1, height - top - bottom);
            double minValue = values.Min();
            double maxValue = values.Max();
            double yMin = Math.Max(0, Math.Floor(minValue * 100.0) / 100.0);
            double yMax = Math.Max(yMin + 1, Math.Ceiling(maxValue * 1.08 * 100.0) / 100.0);
            chartPlotLeft = left;
            chartPlotTop = top;
            chartPlotWidth = plotWidth;
            chartPlotHeight = plotHeight;
            chartYMin = yMin;
            chartYMax = yMax;

            for (int i = 0; i <= 8; i++)
            {
                double x = left + plotWidth * i / 8.0;
                AddLine(x, top, x, top + plotHeight, i % 2 == 0 ? "#253752" : "#1B2B42", i % 2 == 0 ? 1 : 0.7, i % 2 == 0 ? null : new DoubleCollection(new double[] { 2, 4 }));
                if (i % 2 == 0) AddLabel((chartXMax * i / 8.0).ToString("0.##", CultureInfo.InvariantCulture), x - 20, top + plotHeight + 9, 42, TextAlignment.Center, "#A8B4C7");
            }
            for (int i = 0; i <= 5; i++)
            {
                double y = top + plotHeight * i / 5.0;
                AddLine(left, y, left + plotWidth, y, "#263852", 1, new DoubleCollection(new double[] { 2, 4 }));
                double labelValue = yMax - (yMax - yMin) * i / 5.0;
                AddLabel(labelValue.ToString("0.##", CultureInfo.InvariantCulture), 4, y - 10, 58, TextAlignment.Right, "#A8B4C7");
            }

            PointCollection curve = new PointCollection();
            PointCollection area = new PointCollection();
            area.Add(new Point(left, top + plotHeight));
            for (int i = 0; i < values.Count; i++)
            {
                double x = left + plotWidth * i / (values.Count - 1.0);
                double y = top + plotHeight - (values[i] - yMin) / (yMax - yMin) * plotHeight;
                Point point = new Point(x, y);
                curve.Add(point);
                area.Add(point);
            }
            area.Add(new Point(left + plotWidth, top + plotHeight));
            Polygon fill = new Polygon();
            fill.Points = area;
            fill.Fill = new LinearGradientBrush(Color.FromArgb(90, 21, 148, 251), Color.FromArgb(5, 21, 148, 251), new Point(0, 0), new Point(0, 1));
            ChartCanvas.Children.Add(fill);
            Polyline line = new Polyline();
            line.Points = curve;
            line.Stroke = new SolidColorBrush(Color.FromRgb(21, 148, 251));
            line.StrokeThickness = 3;
            ChartCanvas.Children.Add(line);
            if (String.Equals(SelectedMode(), "natural", StringComparison.OrdinalIgnoreCase)) AddNaturalCurveHandles(values);
            else if (String.Equals(SelectedMode(), "classic", StringComparison.OrdinalIgnoreCase)) AddClassicCurveHandles(values);
            else if (String.Equals(SelectedMode(), "lut", StringComparison.OrdinalIgnoreCase)) AddLutCurveHandles();
            PositionMouseMarker();

            AddLabel(T("Input Speed (counts/ms)"), left + plotWidth / 2 - 100, height - 32, 200, TextAlignment.Center, "#DCE6F4");
            TextBlock vertical = new TextBlock();
            vertical.Text = T("Ratio of Output to Input");
            vertical.Foreground = new SolidColorBrush(Color.FromRgb(220, 230, 244));
            vertical.RenderTransform = new RotateTransform(-90);
            Canvas.SetLeft(vertical, 14);
            Canvas.SetTop(vertical, top + plotHeight / 2 + 80);
            ChartCanvas.Children.Add(vertical);

            int atTen = Math.Min(values.Count - 1, (int)Math.Round((values.Count - 1) * Math.Min(10.0, chartXMax) / chartXMax));
            StatOutput.Text = values[atTen].ToString("0.00", CultureInfo.InvariantCulture);
            StatX.Text = (10 * values[atTen]).ToString("0.0", CultureInfo.InvariantCulture);
            StatY.Text = (10 * values[atTen] * ParseOrDefault(RatioBox.Text, 1)).ToString("0.0", CultureInfo.InvariantCulture);
            ApplyThemeToVisualTree(ChartCanvas);
        }

        private void AddNaturalCurveHandles(List<double> values)
        {
            if (values == null || values.Count < 2 || chartPlotWidth <= 0 || chartPlotHeight <= 0) return;
            double offset = Math.Max(0, Math.Min(40, ParseOrDefault(OffsetBox.Text, 0)));
            double decay = Math.Max(0.01, Math.Min(20, ParseOrDefault(DecayBox.Text, 1)));
            double riseInput = Math.Max(offset + 1, Math.Min(39, offset + 10.0 / decay));
            AddNaturalCurveHandle("offset", "Curve Start", offset, CurveValueAtInput(values, offset), "#FFBC52");
            AddNaturalCurveHandle("decay", "Curve Rise", riseInput, CurveValueAtInput(values, riseInput), "#42D6FF");
            AddNaturalCurveHandle("limit", "Curve Limit", 40, CurveValueAtInput(values, 40), "#D87CFF");
        }

        private void AddClassicCurveHandles(List<double> values)
        {
            if (values == null || values.Count < 2 || chartPlotWidth <= 0 || chartPlotHeight <= 0) return;
            double offset = Math.Max(0, Math.Min(40, ParseOrDefault(ClassicOffsetBox.Text, 0)));
            double remaining = Math.Max(1, 40 - offset);
            double rateInput = Math.Min(39, offset + Math.Max(2, remaining * 0.28));
            double exponentInput = Math.Min(39.5, offset + Math.Max(5, remaining * 0.62));
            double capInput = Math.Max(0.01, Math.Min(40, ParseOrDefault(ClassicCapInputBox.Text, 15)));
            string capMode = SelectedClassicCapMode();
            if (String.Equals(capMode, "output", StringComparison.OrdinalIgnoreCase))
            {
                double sensitivity = Math.Max(0.0001, ParseOrDefault(SensBox.Text, 1));
                double target = Math.Max(0.01, ParseOrDefault(ClassicCapOutputBox.Text, 1.5)) * sensitivity;
                capInput = 40;
                for (int index = 0; index < values.Count; index++)
                {
                    if (values[index] >= target)
                    {
                        capInput = 40.0 * index / (values.Count - 1.0);
                        break;
                    }
                }
            }

            AddClassicCurveHandle("classic-offset", "Classic Start", offset, CurveValueAtInput(values, offset), ClassicOffsetBox.Text, "#FFBC52", Cursors.SizeWE);
            AddClassicCurveHandle("classic-rate", "Classic Rate", rateInput, CurveValueAtInput(values, rateInput), ClassicAccelerationBox.Text, "#42D6FF", Cursors.SizeNS);
            AddClassicCurveHandle("classic-exponent", "Classic Shape", exponentInput, CurveValueAtInput(values, exponentInput), ClassicExponentBox.Text, "#A98BFF", Cursors.SizeNS);
            AddClassicCurveHandle("classic-cap", "Classic Cap", capInput, CurveValueAtInput(values, capInput), ClassicCapInputBox.Text + " / " + ClassicCapOutputBox.Text, "#FF62C0", Cursors.SizeAll);
        }

        private void AddClassicCurveHandle(string name, string title, double input, double ratio, string value, string color, Cursor cursor)
        {
            double x = chartPlotLeft + Math.Max(0, Math.Min(40, input)) / 40.0 * chartPlotWidth;
            double y = chartPlotTop + chartPlotHeight - (ratio - chartYMin) / (chartYMax - chartYMin) * chartPlotHeight;
            y = Math.Max(chartPlotTop, Math.Min(chartPlotTop + chartPlotHeight, y));
            Ellipse handle = new Ellipse
            {
                Width = 17,
                Height = 17,
                Fill = (SolidColorBrush)new BrushConverter().ConvertFrom(color),
                Stroke = Brushes.White,
                StrokeThickness = 2,
                Cursor = cursor,
                Tag = name,
                ToolTip = T(title) + ": " + value
            };
            handle.MouseLeftButtonDown += CurveDragHandle_MouseLeftButtonDown;
            Panel.SetZIndex(handle, 40);
            Canvas.SetLeft(handle, x - handle.Width / 2);
            Canvas.SetTop(handle, y - handle.Height / 2);
            ChartCanvas.Children.Add(handle);

            TextBlock label = new TextBlock
            {
                Text = T(title),
                Foreground = (SolidColorBrush)new BrushConverter().ConvertFrom(color),
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                IsHitTestVisible = false
            };
            label.Measure(new Size(Double.PositiveInfinity, Double.PositiveInfinity));
            double labelLeft = name == "classic-cap" ? x - label.DesiredSize.Width - 12 : x + 11;
            Canvas.SetLeft(label, Math.Max(chartPlotLeft, Math.Min(chartPlotLeft + chartPlotWidth - label.DesiredSize.Width, labelLeft)));
            Canvas.SetTop(label, Math.Max(chartPlotTop, y - 24));
            Panel.SetZIndex(label, 39);
            ChartCanvas.Children.Add(label);
        }

        private void AddLutCurveHandles()
        {
            if (lutWorkingPoints.Count < 2 || chartPlotWidth <= 0 || chartPlotHeight <= 0) return;
            double sensitivity = Math.Max(0.0001, ParseOrDefault(SensBox.Text, 1));
            for (int i = 1; i < lutWorkingPoints.Count; i++)
            {
                Point point = lutWorkingPoints[i];
                if (point.X <= 0 || point.X > chartXMax) continue;
                double ratio = point.Y / point.X * sensitivity;
                double x = chartPlotLeft + point.X / chartXMax * chartPlotWidth;
                double y = chartPlotTop + chartPlotHeight - (ratio - chartYMin) / (chartYMax - chartYMin) * chartPlotHeight;
                y = Math.Max(chartPlotTop, Math.Min(chartPlotTop + chartPlotHeight, y));
                bool selected = i == selectedLutPointIndex;
                bool finalPoint = i == lutWorkingPoints.Count - 1;
                Ellipse handle = new Ellipse
                {
                    Width = selected ? 19 : finalPoint ? 17 : 15,
                    Height = selected ? 19 : finalPoint ? 17 : 15,
                    Fill = new SolidColorBrush(selected || finalPoint ? Color.FromRgb(216, 124, 255) : Color.FromRgb(66, 214, 255)),
                    Stroke = Brushes.White,
                    StrokeThickness = 2,
                    Cursor = Cursors.SizeAll,
                    Tag = "lut:" + i.ToString(CultureInfo.InvariantCulture),
                    ToolTip = point.X.ToString("0.##", CultureInfo.InvariantCulture) + " → " + point.Y.ToString("0.##", CultureInfo.InvariantCulture)
                };
                handle.MouseLeftButtonDown += CurveDragHandle_MouseLeftButtonDown;
                Panel.SetZIndex(handle, 42);
                Canvas.SetLeft(handle, x - handle.Width / 2);
                Canvas.SetTop(handle, y - handle.Height / 2);
                ChartCanvas.Children.Add(handle);
                if (selected || finalPoint)
                {
                    TextBlock label = new TextBlock
                    {
                        Text = selected
                            ? point.X.ToString("0.##", CultureInfo.InvariantCulture) + ", " + point.Y.ToString("0.##", CultureInfo.InvariantCulture)
                            : T("Final Level"),
                        Foreground = new SolidColorBrush(Color.FromRgb(216, 124, 255)),
                        FontSize = 10,
                        FontWeight = FontWeights.SemiBold,
                        IsHitTestVisible = false
                    };
                    label.Measure(new Size(Double.PositiveInfinity, Double.PositiveInfinity));
                    Canvas.SetLeft(label, Math.Max(chartPlotLeft, Math.Min(chartPlotLeft + chartPlotWidth - label.DesiredSize.Width, x + 12)));
                    Canvas.SetTop(label, Math.Max(chartPlotTop, y - 25));
                    Panel.SetZIndex(label, 41);
                    ChartCanvas.Children.Add(label);
                }
            }
        }

        private double CurveValueAtInput(List<double> values, double input)
        {
            return CurveMath.CurveRatioAt(values, chartXMax, input);
        }

        private void AddNaturalCurveHandle(string name, string title, double input, double ratio, string color)
        {
            double x = chartPlotLeft + input / 40.0 * chartPlotWidth;
            double y = chartPlotTop + chartPlotHeight - (ratio - chartYMin) / (chartYMax - chartYMin) * chartPlotHeight;
            y = Math.Max(chartPlotTop, Math.Min(chartPlotTop + chartPlotHeight, y));
            Ellipse handle = new Ellipse
            {
                Width = 17,
                Height = 17,
                Fill = (SolidColorBrush)new BrushConverter().ConvertFrom(color),
                Stroke = Brushes.White,
                StrokeThickness = 2,
                Cursor = Cursors.Hand,
                Tag = name,
                ToolTip = T(title) + ": " + (name == "offset" ? OffsetBox.Text : name == "decay" ? DecayBox.Text : LimitBox.Text)
            };
            handle.MouseLeftButtonDown += CurveDragHandle_MouseLeftButtonDown;
            Panel.SetZIndex(handle, 40);
            Canvas.SetLeft(handle, x - handle.Width / 2);
            Canvas.SetTop(handle, y - handle.Height / 2);
            ChartCanvas.Children.Add(handle);

            TextBlock label = new TextBlock
            {
                Text = T(title),
                Foreground = (SolidColorBrush)new BrushConverter().ConvertFrom(color),
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                IsHitTestVisible = false
            };
            label.Measure(new Size(Double.PositiveInfinity, Double.PositiveInfinity));
            double labelLeft = name == "limit" ? x - label.DesiredSize.Width - 12 : x + 11;
            Canvas.SetLeft(label, Math.Max(chartPlotLeft, Math.Min(chartPlotLeft + chartPlotWidth - label.DesiredSize.Width, labelLeft)));
            Canvas.SetTop(label, Math.Max(chartPlotTop, y - 24));
            Panel.SetZIndex(label, 39);
            ChartCanvas.Children.Add(label);
        }

        private void PositionMouseMarker()
        {
            if (!hasMouseMarker || displayedCurve.Count < 2 || chartPlotWidth <= 0 || chartYMax <= chartYMin) return;
            double shownInput = Math.Max(0, Math.Min(chartXMax, lastMarkerInputSpeed));
            double shownRatio = CurveRatioAt(shownInput);
            double x = chartPlotLeft + shownInput / chartXMax * chartPlotWidth;
            double y = chartPlotTop + chartPlotHeight - (shownRatio - chartYMin) / (chartYMax - chartYMin) * chartPlotHeight;
            y = Math.Max(chartPlotTop, Math.Min(chartPlotTop + chartPlotHeight, y));

            if (mouseGuide == null)
            {
                mouseGuide = new Line();
                mouseGuide.Stroke = new SolidColorBrush(Color.FromArgb(150, 255, 59, 78));
                mouseGuide.StrokeThickness = 1;
                mouseGuide.StrokeDashArray = new DoubleCollection(new double[] { 3, 4 });
                Panel.SetZIndex(mouseGuide, 20);
                ChartCanvas.Children.Add(mouseGuide);
            }
            mouseGuide.X1 = x;
            mouseGuide.X2 = x;
            mouseGuide.Y1 = y;
            mouseGuide.Y2 = chartPlotTop + chartPlotHeight;

            if (mouseMarker == null)
            {
                mouseMarker = new Ellipse();
                mouseMarker.Width = 13;
                mouseMarker.Height = 13;
                mouseMarker.Fill = new SolidColorBrush(Color.FromRgb(255, 59, 78));
                mouseMarker.Stroke = new SolidColorBrush(Color.FromRgb(255, 190, 198));
                mouseMarker.StrokeThickness = 2;
                Panel.SetZIndex(mouseMarker, 22);
                ChartCanvas.Children.Add(mouseMarker);
            }
            Canvas.SetLeft(mouseMarker, x - mouseMarker.Width / 2);
            Canvas.SetTop(mouseMarker, y - mouseMarker.Height / 2);

            if (mouseMarkerLabel == null)
            {
                TextBlock labelText = new TextBlock();
                labelText.Foreground = Brushes.White;
                labelText.FontSize = 12;
                labelText.Padding = new Thickness(7, 3, 7, 3);
                mouseMarkerLabel = new Border();
                mouseMarkerLabel.Background = new SolidColorBrush(Color.FromArgb(235, 33, 17, 29));
                mouseMarkerLabel.BorderBrush = new SolidColorBrush(Color.FromRgb(255, 59, 78));
                mouseMarkerLabel.BorderThickness = new Thickness(1);
                mouseMarkerLabel.CornerRadius = new CornerRadius(5);
                mouseMarkerLabel.Child = labelText;
                Panel.SetZIndex(mouseMarkerLabel, 23);
                ChartCanvas.Children.Add(mouseMarkerLabel);
            }
            TextBlock markerText = (TextBlock)mouseMarkerLabel.Child;
            markerText.Text = shownInput.ToString("0.0", CultureInfo.InvariantCulture) + " counts/ms  •  " + shownRatio.ToString("0.00", CultureInfo.InvariantCulture) + "×";
            mouseMarkerLabel.Measure(new Size(Double.PositiveInfinity, Double.PositiveInfinity));
            double labelWidth = mouseMarkerLabel.DesiredSize.Width;
            double labelLeft = x + 11;
            if (labelLeft + labelWidth > chartPlotLeft + chartPlotWidth) labelLeft = x - labelWidth - 11;
            Canvas.SetLeft(mouseMarkerLabel, Math.Max(chartPlotLeft, labelLeft));
            Canvas.SetTop(mouseMarkerLabel, Math.Max(chartPlotTop, y - 38));
        }

        private List<double> CalculateCurve(double maximumInputSpeed)
        {
            List<double> values = new List<double>();
            try
            {
                JObject edited = CreateEditedSettings();
                Tuple<DriverConfig, string> conversion = DriverConfig.Convert(edited.ToString(Formatting.None));
                if (conversion == null || conversion.Item1 == null) throw new InvalidDataException(conversion == null ? "Driver conversion failed" : conversion.Item2);
                int index = ProfileBox.SelectedIndex < 0 ? 0 : ProfileBox.SelectedIndex;
                Profile profile = conversion.Item1.profiles[index];
                using (ManagedAccel baseAccel = new ManagedAccel(profile))
                {
                    for (int i = 0; i <= 100; i++)
                    {
                        double speed = Math.Max(0.01, maximumInputSpeed * i / 100.0);
                        using (ManagedAccel sample = baseAccel.CreateStatelessCopy())
                        {
                            Tuple<double, double> output = sample.Accelerate(1000, 0, 1.0, 1000.0 / speed);
                            values.Add(Math.Max(0, output.Item1 / 1000.0));
                        }
                    }
                }
            }
            catch
            {
                double sens = ParseOrDefault(SensBox.Text, 1);
                double offset = ParseOrDefault(OffsetBox.Text, 0);
                double decay = Math.Max(0.01, ParseOrDefault(DecayBox.Text, 1));
                double limit = Math.Max(0, ParseOrDefault(LimitBox.Text, 1));
                for (int i = 0; i <= 100; i++)
                {
                    double speed = maximumInputSpeed * i / 100.0;
                    double rise = speed <= offset ? 0 : (1.0 - Math.Exp(-(speed - offset) * decay / 22.0));
                    values.Add(sens * (1.0 + rise * limit / 2.0));
                }
            }
            return values;
        }

        private static double ParseOrDefault(string text, double fallback)
        {
            return CurveMath.ParseNumber(text, fallback);
        }

        private void AddLine(double x1, double y1, double x2, double y2, string color, double thickness, DoubleCollection dash)
        {
            Line line = new Line();
            line.X1 = x1; line.Y1 = y1; line.X2 = x2; line.Y2 = y2;
            line.Stroke = (SolidColorBrush)new BrushConverter().ConvertFrom(color);
            line.StrokeThickness = thickness;
            line.StrokeDashArray = dash;
            ChartCanvas.Children.Add(line);
        }

        private void AddLabel(string text, double left, double top, double width, TextAlignment alignment, string color)
        {
            TextBlock label = new TextBlock();
            label.Text = text;
            label.Width = width;
            label.TextAlignment = alignment;
            label.Foreground = (SolidColorBrush)new BrushConverter().ConvertFrom(color);
            Canvas.SetLeft(label, left);
            Canvas.SetTop(label, top);
            ChartCanvas.Children.Add(label);
        }

        private void Themes_Click(object sender, RoutedEventArgs e)
        {
            ChartsPage.Visibility = Visibility.Collapsed;
            AdvancedPage.Visibility = Visibility.Collapsed;
            ThemesPage.Visibility = Visibility.Visible;
            HelpPage.Visibility = Visibility.Collapsed;
            UpdateNavigationAppearance();
            UpdateThemeSelection();
        }

        private void Help_Click(object sender, RoutedEventArgs e)
        {
            ChartsPage.Visibility = Visibility.Collapsed;
            AdvancedPage.Visibility = Visibility.Collapsed;
            ThemesPage.Visibility = Visibility.Collapsed;
            HelpPage.Visibility = Visibility.Visible;
            UpdateHelpStatus();
            UpdateNavigationAppearance();
        }

        private void HelpGoCharts_Click(object sender, RoutedEventArgs e)
        {
            Charts_Click(sender, e);
        }

        private void HelpGoAdvanced_Click(object sender, RoutedEventArgs e)
        {
            Advanced_Click(sender, e);
        }

        private void OpenGuide_Click(object sender, RoutedEventArgs e)
        {
            ShowHelpDocument(T("Complete Guide"), BuildGuideContent());
        }

        private void OpenFaq_Click(object sender, RoutedEventArgs e)
        {
            ShowHelpDocument(T("Frequently Asked Questions"), BuildFaqContent());
        }

        private void ShowHelpDocument(string title, string content)
        {
            HelpDocumentTitle.Text = title;
            HelpDocumentSubtitle.Text = T("Built-in documentation") + " • Raw Accel Reimagined " + UpdateService.CurrentVersionText;
            HelpDocumentLanguage.Text = currentLanguage == "pt-BR" ? "Português" : "English";
            HelpDocumentContent.Text = content;
            HelpDocumentOverlay.Visibility = Visibility.Visible;
            HelpDocumentScroll.ScrollToTop();
            CloseHelpDocumentButton.Focus();
        }

        private void CloseHelpDocument_Click(object sender, RoutedEventArgs e)
        {
            HelpDocumentOverlay.Visibility = Visibility.Collapsed;
        }

        private string BuildGuideContent()
        {
            if (currentLanguage == "pt-BR")
            {
                return String.Join(Environment.NewLine, new[]
                {
                    "GUIA COMPLETO",
                    "",
                    "1. ANTES DE COMEÇAR",
                    "O Raw Accel Reimagined controla a interface, os perfis e a comunicação com o driver Raw Accel. Faça alterações graduais e mantenha uma cópia dos perfis importantes.",
                    "",
                    "2. PERFIS E DISPOSITIVOS",
                    "• Escolha o perfil ativo no seletor superior.",
                    "• Em Avançado, você pode criar, duplicar, renomear, importar ou exportar perfis.",
                    "• Um mouse associado utiliza somente o perfil atribuído a ele. Alterar outro perfil não modificará esse mouse.",
                    "• Teclados que expõem uma interface compatível com mouse podem aparecer na detecção. Marque-os como Não é um mouse para ocultá-los.",
                    "",
                    "3. CONTROLES PRINCIPAIS",
                    "Multiplicador de sensibilidade: altera a sensibilidade base em todas as velocidades. 1,00 mantém o valor original.",
                    "Proporção Y / X: altera a sensibilidade vertical em relação à horizontal. 1,05 deixa o eixo vertical aproximadamente 5% mais rápido.",
                    "Rotação: gira os eixos usados nos cálculos direcionais. Normalmente deve permanecer em 0.",
                    "Resposta vertical: Ativação vertical muda quando o eixo vertical entra na curva; Intensidade vertical aumenta somente a parte acelerada do movimento vertical.",
                    "",
                    "4. ESCOLHENDO UMA CURVA",
                    "Natural: crescimento suave e progressivo. É a opção mais simples para começar.",
                    "Clássica: oferece controle matemático de taxa, expoente, deslocamento e limite.",
                    "Salto: cria uma mudança mais direta entre duas regiões de sensibilidade.",
                    "Síncrona: organiza a mudança de sensibilidade ao redor de uma velocidade central.",
                    "Potência: aumenta a aceleração seguindo uma curva exponencial.",
                    "LUT: permite edição livre ponto a ponto, sem ficar presa a uma fórmula específica.",
                    "Sem aceleração: mantém apenas a sensibilidade base e os ajustes direcionais.",
                    "",
                    "5. GRÁFICO E EDITOR LUT",
                    "O eixo horizontal representa a velocidade física de entrada em counts/ms. O eixo vertical representa a proporção entre saída e entrada. Um valor 2,00 significa aproximadamente o dobro da saída naquela velocidade.",
                    "O marcador ao vivo mostra a região da curva alcançada pelo movimento atual. Valores muito altos fora da velocidade que você realmente atinge não serão percebidos.",
                    "No modo LUT, arraste os pontos, adicione novos pontos ou remova o ponto selecionado. O último ponto determina onde a curva termina.",
                    "A escala horizontal do editor se expande automaticamente para mostrar todos os pontos LUT, inclusive acima de 40 counts/ms. Para copiar uma curva exata, cole os pontos no campo no formato x,y;x,y e clique em Usar pontos digitados. Exemplo: 10.0,0.5;26.0,0.5;26.01,0.75;60.0,1.0;72.0,1.01.",
                    "",
                    "6. AJUSTES AVANÇADOS",
                    "Dispositivo e entrada: configure DPI e polling rate somente quando necessário. O valor 0 mantém a detecção automática onde ela estiver disponível.",
                    "Suavização e estabilidade: valores maiores podem estabilizar leituras, mas a suavização de saída adiciona latência. Para jogos competitivos, comece em 0.",
                    "Ajustes de eixos: permitem diferenças entre esquerda/direita e cima/baixo. Angle Snapping corrige movimentos próximos dos eixos e deve ser usado com cuidado.",
                    "Driver e recuperação: teste a conexão, reaplique a configuração já salva ou desative a aceleração.",
                    "",
                    "7. SALVAR, APLICAR E RESTAURAR",
                    "As alterações da página Gráficos só chegam ao driver depois de Salvar e aplicar. Restaurar padrões mostra uma prévia segura; o driver não é alterado até você confirmar com Salvar e aplicar.",
                    "",
                    "8. BANDEJA E ENCERRAMENTO",
                    "O botão X oculta o aplicativo na área de notificação e mantém a aceleração ativa. Para encerrar e desativar a aceleração, clique com o botão direito no ícone da bandeja e escolha Fechar (desativar aceleração).",
                    "",
                    "9. ATUALIZAÇÕES",
                    "A verificação automática pode ser controlada em Temas. Depois de uma atualização concluída, o aplicativo mostra as novidades e preserva perfis, configurações, idioma, tema e associações de dispositivos.",
                    "",
                    "10. MÉTODO RECOMENDADO DE TESTE",
                    "1) Exporte o perfil atual.  2) Altere um parâmetro.  3) Salve e aplique.  4) Teste movimentos lentos e rápidos.  5) Observe o marcador do gráfico antes de continuar."
                });
            }

            return String.Join(Environment.NewLine, new[]
            {
                "COMPLETE GUIDE",
                "",
                "1. BEFORE YOU START",
                "Raw Accel Reimagined manages the interface, profiles and communication with the Raw Accel driver. Make gradual changes and keep a copy of important profiles.",
                "",
                "2. PROFILES AND DEVICES",
                "• Choose the active profile from the selector at the top.",
                "• In Advanced, you can create, duplicate, rename, import or export profiles.",
                "• An associated mouse only uses its assigned profile. Editing another profile will not change that mouse.",
                "• Keyboards that expose a mouse-capable interface may appear during detection. Mark them as Not a Mouse to hide them.",
                "",
                "3. MAIN CONTROLS",
                "Sens Multiplier: changes base sensitivity at every speed. 1.00 preserves the original value.",
                "Y / X Ratio: changes vertical sensitivity relative to horizontal sensitivity. 1.05 makes vertical output approximately 5% faster.",
                "Rotation: rotates the axes used by directional calculations. It should normally remain at 0.",
                "Vertical Response: Vertical Activation changes when vertical movement enters the curve; Vertical Accel Strength increases only the accelerated part of vertical movement.",
                "",
                "4. CHOOSING A CURVE",
                "Natural: smooth and progressive growth. It is the simplest starting point.",
                "Classic: mathematical control over rate, exponent, offset and cap.",
                "Jump: creates a more direct transition between two sensitivity regions.",
                "Synchronous: arranges sensitivity changes around a central speed.",
                "Power: increases acceleration using an exponential curve.",
                "LUT: free point-by-point editing without being restricted to one formula.",
                "No Accel: keeps only base sensitivity and directional adjustments.",
                "",
                "5. GRAPH AND LUT EDITOR",
                "The horizontal axis represents physical input speed in counts/ms. The vertical axis is the output-to-input ratio. A value of 2.00 means approximately twice the output at that speed.",
                "The live marker shows the part of the curve reached by current movement. Very high values outside the speed you actually reach will not be felt.",
                "In LUT mode, drag points, add points or remove the selected point. The final point controls where the curve ends.",
                "The editor's horizontal scale expands automatically to show every LUT point, including points above 40 counts/ms. To copy an exact curve, paste points in the x,y;x,y field and select Use Typed Points. Example: 10.0,0.5;26.0,0.5;26.01,0.75;60.0,1.0;72.0,1.01.",
                "",
                "6. ADVANCED SETTINGS",
                "Device & Input: configure DPI and polling rate only when needed. A value of 0 keeps automatic detection where available.",
                "Smoothing & Stability: higher values may stabilize readings, but output smoothing adds latency. For competitive games, start at 0.",
                "Axis Tuning: allows differences between left/right and up/down. Angle Snapping corrects movement near the axes and should be used carefully.",
                "Driver & Recovery: test the connection, reapply the saved configuration or disable acceleration.",
                "",
                "7. SAVE, APPLY AND RESTORE",
                "Changes on Charts only reach the driver after Save & Apply. Restore Defaults provides a safe preview; the driver is not changed until you confirm with Save & Apply.",
                "",
                "8. TRAY AND EXIT",
                "The X button hides the application in the notification area and keeps acceleration active. To exit and disable acceleration, right-click the tray icon and choose Close (disable acceleration).",
                "",
                "9. UPDATES",
                "Automatic update checks can be controlled under Themes. After a successful update, the application shows what changed and preserves profiles, settings, language, theme and device associations.",
                "",
                "10. RECOMMENDED TEST METHOD",
                "1) Export the current profile.  2) Change one parameter.  3) Save & Apply.  4) Test slow and fast movements.  5) Watch the graph marker before continuing."
            });
        }

        private string BuildFaqContent()
        {
            if (currentLanguage == "pt-BR")
            {
                return String.Join(Environment.NewLine, new[]
                {
                    "PERGUNTAS FREQUENTES",
                    "",
                    "Minha alteração não afetou o mouse.",
                    "Confirme se clicou em Salvar e aplicar e se o mouse está associado ao perfil selecionado.",
                    "",
                    "Por que um valor LUT alto não deixa o mouse rápido?",
                    "O ponto pode estar fora da velocidade que você realmente alcança, ou outro perfil pode controlar o mouse. Observe o marcador ao vivo.",
                    "",
                    "Posso usar valores decimais?",
                    "Sim. Os campos aceitam ponto ou vírgula, por exemplo 1.05 ou 1,05.",
                    "",
                    "Fechar a janela desativa a aceleração?",
                    "Não. O X envia o aplicativo para a bandeja. Use Fechar (desativar aceleração) no menu do ícone da bandeja.",
                    "",
                    "Por que um teclado aparece nos dispositivos?",
                    "Alguns teclados expõem uma interface HID compatível com mouse. Use Não é um mouse para ocultá-lo localmente.",
                    "",
                    "Restaurar padrões altera o driver imediatamente?",
                    "Não. Ele cria uma prévia. A alteração só chega ao driver depois de Salvar e aplicar.",
                    "",
                    "A atualização apaga meus perfis?",
                    "Não. O atualizador preserva perfis, configurações, tema, idioma e associações de dispositivos.",
                    "",
                    "Onde devo ajustar diferenças entre cima e baixo?",
                    "Use Proporção cima/baixo em Ajustes de eixos. Resposta vertical altera a entrada na curva e a força acelerada do eixo vertical como um todo."
                });
            }

            return String.Join(Environment.NewLine, new[]
            {
                "FREQUENTLY ASKED QUESTIONS",
                "",
                "My change did not affect the mouse.",
                "Confirm that you pressed Save & Apply and that the mouse is associated with the selected profile.",
                "",
                "Why does a high LUT value not make the mouse fast?",
                "The point may be outside the speed you actually reach, or another profile may control the mouse. Watch the live marker.",
                "",
                "Can I use decimal values?",
                "Yes. Fields accept a period or comma, for example 1.05 or 1,05.",
                "",
                "Does closing the window disable acceleration?",
                "No. The X button sends the application to the tray. Use Close (disable acceleration) from the tray icon menu.",
                "",
                "Why does a keyboard appear under devices?",
                "Some keyboards expose a mouse-capable HID interface. Use Not a Mouse to hide it locally.",
                "",
                "Does Restore Defaults change the driver immediately?",
                "No. It creates a preview. The change only reaches the driver after Save & Apply.",
                "",
                "Does an update delete my profiles?",
                "No. The updater preserves profiles, settings, theme, language and device associations.",
                "",
                "Where should I adjust differences between up and down?",
                "Use Up / Down Ratio under Axis Tuning. Vertical Response changes curve entry and accelerated strength for the vertical axis as a whole."
            });
        }

        private void OpenProject_Click(object sender, RoutedEventArgs e)
        {
            OpenHelpResource("https://github.com/diskcell/Raw-Accel-Reimagined");
        }

        private void OpenReleases_Click(object sender, RoutedEventArgs e)
        {
            OpenHelpResource("https://github.com/diskcell/Raw-Accel-Reimagined/releases");
        }

        private void OpenHelpResource(string target)
        {
            try
            {
                bool webTarget = Uri.IsWellFormedUriString(target, UriKind.Absolute);
                if (!webTarget && !File.Exists(target))
                    throw new FileNotFoundException(T("The requested help resource could not be found."), target);
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                string message = ex is FileNotFoundException
                    ? T("The requested help resource could not be found.")
                    : ex.Message;
                MessageBox.Show(this, message, T("Unable to open help"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2) Maximize_Click(sender, e);
            else if (e.LeftButton == MouseButtonState.Pressed) DragMove();
        }

        private void Minimize_Click(object sender, RoutedEventArgs e) { HideToTray(); }
        private void Maximize_Click(object sender, RoutedEventArgs e) { WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; }
        private void Close_Click(object sender, RoutedEventArgs e) { HideToTray(); }
    }
}
