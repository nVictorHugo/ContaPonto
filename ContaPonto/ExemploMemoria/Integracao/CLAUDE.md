# Integração – NatCorp, PDF e configuração

- `NavegadorPlaywright` é genérico (abrir, clicar, baixar, sessão). O roteiro
  específico do NatCorp está em `UI/MainWindow.xaml.cs` (`AbrirNatCorp_Click` e
  `NavegarAteOPdfAsync`), não aqui.
- Usa o **Edge instalado** (`Canal = "msedge"`), não o Chromium do Playwright.
- Sessão (cookies) salva criptografada com DPAPI em `sessao.bin`; só abre no mesmo
  usuário do Windows.
- Credenciais vêm de `Configuracao` (appsettings.json). Nunca escrever senha em log:
  usar `PreencherAsync(..., ocultarNoLog: true)`.
- `EspelhoPontoParser` remonta linhas pela coordenada Y das palavras (PdfPig);
  extração de texto corrido não funciona nesse PDF.

Seletores, passo a passo e armadilhas do portal: `../docs/integracao-natcorp.md`.
