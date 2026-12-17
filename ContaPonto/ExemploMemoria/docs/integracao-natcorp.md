# Integração com o NatCorp RH

Portal Oracle APEX. Roteiro em `UI/MainWindow.xaml.cs` (`AbrirNatCorp_Click`,
`NavegarAteOPdfAsync`); infraestrutura em `Integracao/Navegadorplaywright.cs`.

## Login (página 900)
| Campo | Seletor |
|---|---|
| Empresa (dropdown, por value) | `#P900_COD_EMPRESA` |
| Matrícula | `#P900_MATRICULA` |
| Senha | `#P900_SENHA` |
| Botão entrar | `#B142365385170429793868` |

- A URL tem `:LOGOUT:` e redireciona antes de mostrar o login: **esperar** o
  dropdown (15 s) antes de preencher.
- Se o dropdown não aparecer, assume sessão já ativa e segue.
- Campos vazios na configuração são pulados (o usuário loga à mão; timeout de 5 min).

## Do menu até o PDF (página 45)
1. Clicar no texto "Frequência".
2. Clicar em "Espelho de Ponto" – costuma abrir **nova aba** e às vezes fecha a
   atual (por isso o clique fica em try/catch).
3. Procurar em **todas as abas** a que tem `#P45_LIST_ESPELHO` (`EsperarPaginaComAsync`).
4. Esperar `apex.da.gEventList` existir (Dynamic Actions do APEX ligadas) e a rede
   ficar ociosa. Sem isso o "Listar" é clicado cedo demais e não faz nada.
5. Clicar `#P45_LIST_ESPELHO` (Listar) e esperar a rede.
6. Esperar `#P45_REL_ESPELHO:not([disabled])` (Gerar) e clicar.
7. O PDF abre como **blob** numa nova aba (não é download). Os bytes são lidos com
   `fetch(blobUrl)` executado na **aba do espelho** (mesma origem), em base64.
8. Salva em `Documents\ContaPonto\espelho-ponto-yyyyMMdd-HHmmss.pdf`.

## Armadilhas conhecidas
- O ID do botão de login é gerado pelo APEX; pode mudar se o portal for republicado.
- A mensagem de erro do Chromium cita `net8.0-windows`, mas o projeto é net10.0.
- `BaixarAsync`/`BaixarDeNovaAbaAsync` do navegador **não** servem para este PDF
  (blob); o fluxo usa o fetch descrito acima.

## Leitura do PDF (`Integracao/Espelhopontoparser.cs`, PdfPig)
- Agrupa palavras em linhas pelo centro Y (tolerância 3 pt). No PdfPig o Y cresce
  para cima.
- Colunas localizadas pelos títulos "Jornada", "Batidas" e "H.Trab."; sem eles,
  usa proporções da largura (17%, 37%, 67%).
- Uma linha de dia precisa ter data na coluna da esquerda e sigla de dia da semana.
- Cabeçalho (página 1): emissão = data posicionada mais acima na página; Nome, Período (o rótulo
  mais à direita) e Admissão = linha logo abaixo do rótulo.
- Rodapé: "Saldo de BH Anterior" → valor à direita na mesma linha.
- Dias duplicados entre páginas: fica o primeiro.
- PDF escaneado (sem texto) → erro "Nenhum dia de ponto foi encontrado".
