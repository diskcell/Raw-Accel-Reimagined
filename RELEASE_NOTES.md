# Raw Accel Reimagined 1.9.0

## English

- Profile Import/Export (Single & Batch): Added support for exporting the selected profile or all profiles to JSON and importing both formats while remaining compatible with previously exported files. Validates configs with `DriverConfig.Convert`, rejects invalid or oversized files (over 2 MB), resolves name conflicts safely, and preserves existing device assignments.
- Quick System & Driver Diagnostics: Added a "Generate diagnostic report" button in Driver & Recovery with view, copy, and save-to-`.txt` actions in EN/PT-BR. Reports app version, Windows build/architecture, `rawaccel.sys` presence, read-only driver/service status, Raw Input polling estimate, and a capped `crash.log` snippet (30 lines / 16 KiB) with user path masking.
- System Tray Quick Switch & Global Hotkey: Added a "Quick profile switch" submenu in the system tray to change the default active profile asynchronously with concurrency locking and rollback on `writer.exe` failure. Added an optional global hotkey (`Ctrl+Shift+1` through `Ctrl+Shift+9`, disabled by default) to cycle profiles without opening the main window.
- New Curve Editors (Jump, Synchronous & Power): Replaced the remaining pending editors with interactive fields, EN/PT-BR help, and real-time previews powered by `DriverConfig.Convert` for Jump, Synchronous (including Motivity), and Power modes.
- Release Notes Workflow: Updated `.github/workflows/release.yml` so GitHub Releases display only the notes for the published version while preserving the full history in `RELEASE_NOTES.md`.
- Automated Tests: Expanded the unit test suite from 68 to 85 passing tests.

## Português

- Exportar e Importar Perfis (Individual e em Lote): Adicionado suporte para exportar o perfil selecionado ou todos os perfis em JSON e importar ambos os formatos mantendo compatibilidade com arquivos antigos. Valida as configurações com `DriverConfig.Convert`, rejeita arquivos inválidos ou maiores que 2 MB, resolve conflitos de nome com segurança e preserva associações por dispositivo.
- Diagnóstico Rápido do Sistema e Driver: Adicionado o botão "Gerar relatório de diagnóstico" em Driver e Recuperação com opções de visualizar, copiar e salvar como `.txt` em EN/PT-BR. Inclui versão do app, build/arquitetura do Windows, presença do `rawaccel.sys`, estado do driver/serviço em modo somente leitura, estimativa de polling via Raw Input e trecho limitado do `crash.log` (30 linhas / 16 KiB) com mascaramento de caminhos do usuário.
- Troca Rápida na Bandeja e Atalho Global: Adicionado o submenu "Troca rápida de perfil" na bandeja do sistema para alterar o perfil padrão de forma assíncrona, com bloqueio concorrente e restauração em caso de falha do `writer.exe`. Adicionado atalho global opcional (`Ctrl+Shift+1` a `Ctrl+Shift+9`, desativado por padrão) para alternar perfis sem abrir a janela principal.
- Novos Editores de Curva (Jump, Synchronous e Power): Substituídos os últimos editores pendentes por campos interativos, ajuda EN/PT-BR e prévia em tempo real via `DriverConfig.Convert` para os modos Jump, Synchronous (incluindo Motivity) e Power.
- Workflow de Release Notes: Atualizado `.github/workflows/release.yml` para que cada Release no GitHub exiba apenas as notas da versão publicada, preservando o histórico completo no `RELEASE_NOTES.md`.
- Testes Automatizados: Suíte de testes unitários expandida de 68 para 85 testes passando.

---

# Raw Accel Reimagined 1.8.8

## English

- Code Modularization (Block 1): Extracted `ThemeManager`, `Localization`, `DriverClient`, and `ProfileService` out of `MainWindow.xaml.cs`, reducing the main window code-behind by 769 lines (from 4,588 to 3,819) with zero behavior regressions across themes, EN/PT-BR translations, driver calls, and profile rules.
- Updater Polish & Security: Replaced the updater's native Windows Forms message boxes with a themed dark WPF dialog showing the error message and log path (keeping the native dialog as a fallback). Added strict `--target` validation before waiting for the app and before installing, rejecting relative/UNC paths, drive roots, junctions/symlinks, protected system directories, and folders missing `RawAccelReimagined.exe`.
- Automated Tests: Expanded the unit test suite from 47 to 68 passing tests covering theme palettes/fallbacks, localization, profile rules, and updater `--target` validation.

## Português

- Modularização do código (Bloco 1): Extraídos `ThemeManager`, `Localization`, `DriverClient` e `ProfileService` de dentro do `MainWindow.xaml.cs`, reduzindo o code-behind da janela principal em 769 linhas (de 4.588 para 3.819) sem alterar o comportamento dos temas, traduções EN/PT-BR, chamadas ao driver e regras de perfis.
- Polimento e segurança do atualizador: Substituídos os avisos nativos do Windows Forms no atualizador por um diálogo escuro tematizado em WPF exibindo a mensagem de erro e o caminho do log (mantendo o diálogo nativo como fallback). Adicionada validação rigorosa do parâmetro `--target` antes de aguardar o app e antes da instalação, rejeitando caminhos relativos/UNC, raízes de unidade, junções/links simbólicos, pastas protegidas e diretórios sem `RawAccelReimagined.exe`.
- Testes automatizados: Suíte de testes unitários expandida de 47 para 68 testes passando, cobrindo paletas/fallback de temas, localização, regras de perfis e validação de `--target` no atualizador.

---

# Raw Accel Reimagined 1.8.7

## English

- **Updater Resilience (Anti-Rate-Limit Fallback):** Added an automatic fallback to `release-notes.json` via `raw.githubusercontent.com` when the GitHub API returns HTTP `403` or `429` (rate limit exceeded), preventing update failures on shared IPs (CGNAT) or frequent checks. All generated download URLs remain strictly validated against the HTTPS allowlist.
- **ETag Caching:** Added in-memory `ETag` / `If-None-Match` caching for GitHub API release checks so `304 Not Modified` responses reuse the cached metadata without consuming API rate-limit quota.
- **Automated Tests:** Expanded the unit test suite from 42 to 47 tests covering the fallback `release-notes.json` parser, URL normalization/allowlist validation, and rate-limit status detection.

## Português

- **Resiliência do atualizador (fallback contra limite da API):** Adicionado fallback automático para o `release-notes.json` via `raw.githubusercontent.com` quando a API do GitHub retorna HTTP `403` ou `429` (limite de requisições excedido), evitando falhas de atualização em IPs compartilhados (CGNAT) ou checagens frequentes. Todas as URLs de download geradas continuam estritamente validadas pela allowlist HTTPS.
- **Cache de ETag:** Adicionado cache em memória com `ETag` / `If-None-Match` nas checagens da API do GitHub para que respostas `304 Not Modified` reutilizem os metadados em cache sem consumir a cota de requisições.
- **Testes automatizados:** Suíte de testes unitários expandida de 42 para 47 testes cobrindo o parser de fallback do `release-notes.json`, normalização/validação das URLs pela allowlist e detecção de status de rate limit.

---

# Raw Accel Reimagined 1.8.6

## English

- **Reliability & Crash Protection:** Applying settings now strictly checks the `writer.exe` exit code and terminates hung processes on timeout instead of showing a false active status. Added single-instance protection, global exception handlers, and automatic crash logging under `%LOCALAPPDATA%\RawAccelReimagined\Logs\crash.log` (with 1 MB rotation).
- **Safe Persistence & Backup Recovery:** `settings.json` and `.reimagined.config` now use atomic writes (`.tmp` + replace) to prevent file corruption. If `settings.json` becomes unreadable, the app automatically restores the newest valid backup from `backups/modern-ui/`. Backups are now rotated automatically to keep the 20 most recent files.
- **Performance & Responsiveness:** Reused a pre-allocated buffer for high-polling-rate Raw Input packets (up to 8 kHz) to reduce GC pressure. Driver writes via `writer.exe` now run asynchronously so the UI never freezes during apply operations, with re-entrancy guards.
- **Updater Security:** Added a strict HTTPS allowlist for GitHub release download URLs and redirects, enforced download and archive extraction limits against oversized/malicious ZIP packages, and retained the latest pre-update backup under `%LOCALAPPDATA%\RawAccelReimagined\Backup` for manual rollback.
- **Internal Cleanup & Quality:** Removed unused legacy XML themes and redundant root duplicates, normalized line endings with `.gitattributes`, extracted `SettingsStore` and `CurveMath` modules, and added 42 automated unit tests with a GitHub Actions CI workflow (`build.yml`). Driver binaries remain on Raw Accel 1.7.0 for stability.

## Português

- **Confiabilidade e proteção contra falhas:** A aplicação de configurações agora verifica corretamente o código de saída do `writer.exe` e encerra processos travados em caso de timeout, evitando falso status ativo. Adicionada proteção de instância única, tratamento global de exceções e log automático de falhas em `%LOCALAPPDATA%\RawAccelReimagined\Logs\crash.log` (com rotação em 1 MB).
- **Persistência segura e recuperação de backup:** `settings.json` e `.reimagined.config` agora usam escrita atômica (`.tmp` + substituição) para evitar corrupção. Se o `settings.json` ficar ilegível, o app restaura automaticamente o backup válido mais recente de `backups/modern-ui/`. Os backups agora têm rotação automática mantendo os 20 arquivos mais recentes.
- **Desempenho e responsividade:** Reutilização de buffer pré-alocado para pacotes de Raw Input em taxas altas (até 8 kHz), reduzindo a pressão no GC. A comunicação com o `writer.exe` agora roda de forma assíncrona para não congelar a interface durante a aplicação, com proteção contra operações concorrentes.
- **Segurança do atualizador:** Adicionada allowlist HTTPS estrita para URLs e redirecionamentos de releases do GitHub, limites de tamanho no download e na extração de ZIPs contra pacotes maliciosos/corrompidos, e retenção do último backup pré-atualização em `%LOCALAPPDATA%\RawAccelReimagined\Backup` para rollback manual.
- **Limpeza interna e qualidade:** Removidos temas XML legados sem uso e duplicatas redundantes na raiz, fins de linha normalizados via `.gitattributes`, módulos `SettingsStore` e `CurveMath` extraídos e 42 testes unitários automatizados adicionados com workflow de CI (`build.yml`). Os binários do driver permanecem na versão Raw Accel 1.7.0 por estabilidade.

---

# Raw Accel Reimagined 1.8.5

## English

- Added clear LUT zoom controls, a manual chart-view range and undo/redo for free-edit points. These controls change only the editor view, never the driver or curve data.
- Added an interactive **Smoothing & Stability** preview comparing raw input with the stabilized response and showing the configured input-speed cap.
- Renamed **Axis Tuning** to **Directional Adjustments (Advanced)** and added a visual preview for left/right, up/down and angle-snapping behavior.
- New controls and previews are available in English and Brazilian Portuguese.

## Português

- Adicionados controles claros de zoom para LUT, faixa manual de visualização do gráfico e desfazer/refazer para pontos de edição livre. Esses controles alteram somente a visualização, nunca o driver ou os dados da curva.
- Adicionada uma prévia interativa de **Suavização e estabilidade**, comparando a entrada bruta com a resposta estabilizada e mostrando o limite de velocidade de entrada configurado.
- **Ajuste de eixos** foi renomeado para **Ajustes direcionais (avançado)** e recebeu uma prévia visual para esquerda/direita, cima/baixo e ajuste angular.
- Os novos controles e prévias estão disponíveis em inglês e português brasileiro.

---

# Raw Accel Reimagined 1.8.4

## English

### LUT Editor Improvements

- Removed the 40 counts/ms limitation for input and display of LUT points.
- Added automatic horizontal graph scaling for better visualization of complex curves.
- Enabled precise point pasting in `x,y;x,y` format, preserving high-precision values.

## Português

### Melhorias no Editor LUT

- Removida a limitação de 40 counts/ms para entrada e exibição de pontos na LUT.
- Adicionado ajuste automático da escala horizontal do gráfico para melhor visualização de curvas complexas.
- Habilitada colagem precisa de pontos no formato `x,y;x,y`, preservando valores de alta precisão.

---

# Raw Accel Reimagined 1.8.3

## English

This release delivers a major memory-efficiency improvement and a complete bilingual Help Center inside the application.

### Major memory improvements

- Switched the mostly static WPF interface to a lighter software-rendering path, avoiding expensive graphics allocations without changing mouse calculations.
- In local isolated measurements, private memory dropped from approximately **182 MB to 99 MB** — a reduction of about **46%**.
- Visible resident memory dropped from approximately **123 MB to 113 MB** in the same environment.
- When hidden in the system tray, resident memory is now actively released and measured approximately **2–18 MB** locally instead of about **111 MB**.
- Repeated navigation and guide use remained stable, with no application memory leak detected.
- Idle CPU impact from the lighter renderer was negligible in testing.

Memory values vary by Windows version, GPU driver, theme, display resolution and active pages. The acceleration formulas, Raw Accel driver communication and saved-profile behavior were not changed.

### New built-in Help Center

- Added a complete Help page in English and Brazilian Portuguese.
- Added a four-step Getting Started guide, explanations for Natural, Classic and LUT curves, common questions, safety tips and live application status.
- Added quick navigation to Charts and Driver & Recovery.
- The **Complete Guide** and **FAQ** now open in a themed, scrollable in-app viewer.
- Documentation no longer launches VS Code or another external Markdown editor.
- Added full built-in Guide and FAQ content in both supported languages.

User profiles, settings, themes, language preferences and mouse associations remain preserved during automatic updates.

## Português

Esta versão traz uma grande melhoria no uso de memória e uma Central de Ajuda completa e bilíngue dentro do aplicativo.

### Grandes melhorias de memória

- A interface WPF, que é majoritariamente estática, passou a usar uma renderização por software mais leve, evitando alocações gráficas caras sem alterar os cálculos do mouse.
- Nas medições locais isoladas, a memória privada caiu de aproximadamente **182 MB para 99 MB** — uma redução de cerca de **46%**.
- A memória residente com a janela visível caiu de aproximadamente **123 MB para 113 MB** no mesmo ambiente.
- Quando escondido na bandeja, o aplicativo agora libera a memória residente, que mediu aproximadamente **2–18 MB** localmente em vez de cerca de **111 MB**.
- A memória permaneceu estável durante navegação e uso repetido do guia, sem vazamento de memória detectado no aplicativo.
- O impacto da renderização mais leve sobre a CPU ociosa foi insignificante nos testes.

Os valores de memória variam conforme a versão do Windows, driver da GPU, tema, resolução da tela e páginas utilizadas. As fórmulas de aceleração, a comunicação com o driver Raw Accel e o comportamento dos perfis salvos não foram alterados.

### Nova Central de Ajuda integrada

- Adicionada uma página de Ajuda completa em inglês e português brasileiro.
- Adicionados primeiros passos em quatro etapas, explicações das curvas Natural, Clássica e LUT, dúvidas comuns, dicas de segurança e status do aplicativo.
- Adicionada navegação rápida para Gráficos e Driver e recuperação.
- O **Guia completo** e o **FAQ** agora abrem em um visualizador interno tematizado e com rolagem.
- A documentação não abre mais o VS Code ou outro editor Markdown externo.
- Adicionado conteúdo completo do Guia e FAQ nos dois idiomas disponíveis.

Perfis, configurações, temas, idioma e associações de mouse continuam preservados durante atualizações automáticas.
