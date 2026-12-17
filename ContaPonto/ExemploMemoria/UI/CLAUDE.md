# UI – janelas WPF

- Code-behind, sem MVVM. `MainWindow` guarda o `EspelhoPonto` atual e chama
  `Recalcular()` sempre que algo muda (opções, edição de célula, importação).
- Trabalho pesado (parser, banco) roda em `Task.Run`; a atualização de controles
  volta na thread da UI.
- Edição de batidas: `GridDias_CellEditEnding` adia via `Dispatcher.BeginInvoke`
  porque o binding só grava o valor depois do evento.
- Cores de saldo vêm dos recursos `Positivo`/`Negativo` definidos em `MainWindow.xaml`.
- Tolerância digitada é limitada a 0–60 min; texto inválido vira 10.
- `App.xaml` aponta `StartupUri="UI/MainWindow.xaml"`; mover a janela exige atualizar.
