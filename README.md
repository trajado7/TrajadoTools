# Trajado Tools

Área de transferência, prints, clipes, gravação de tela, desenho na tela, otimização do PC e player de música para Windows, para quem usa uma instalação sem o `Win + V`, sem ferramenta de captura e sem a sobreposição da NVIDIA. Leve, em um único arquivo C#, sem nada para instalar além do que já vem no Windows (e do ffmpeg, para os vídeos).

Até a versão 1.6 se chamava **ClipHistorico**. Ao abrir a versão nova, as pastas antigas são renomeadas sozinhas e nada se perde.

## O que faz

- **Histórico:** guarda até 50 textos e 10 imagens copiados, com busca e prévia. Apaga sozinho depois do prazo que você escolher (1 hora a 30 dias, ou nunca; padrão de 1 dia).
- **Salvos:** textos e imagens fixos. Um salvo pode ter imagem e texto juntos: o duplo clique cola a imagem e, com a prévia do WhatsApp aberta, cola o texto na legenda. Nunca aperta Enter, e salvos não têm prazo.
- **Emotes coloridos:** 1.715 emojis com busca em português.
- **Prints:** janela ativa ou tela inteira, inclusive em jogos. Vão para `Imagens\PRINTS` e para a área de transferência.
- **Recorte de tela:** `Win + Shift + S` congela a tela (todos os monitores), você arrasta a área e ela vai para a área de transferência e para o histórico. Funciona em cima de jogos e programas em tela cheia.
- **Salvar imagem como arquivo:** PNG, JPG ou BMP.
- **Editor de imagem:** tela cheia, com lápis, marca-texto, borracha, borrar, setas, retângulos, círculos, texto, recorte e outra imagem por cima. Abra com o botão **Editar**, `Ctrl + E` ou dois cliques na prévia. O que for borrado é substituído na própria imagem, sem como recuperar no arquivo final. `Ctrl + scroll` aproxima e afasta, `Shift + scroll` anda para os lados e o scroll sozinho anda para cima e para baixo.
  - **Tudo continua solto até copiar ou salvar (v2.9)**, como no Canva: com **Selecionar** (`V`) dá para pegar de novo qualquer texto, imagem, rabisco, seta, forma ou borrão, arrastar, mudar o tamanho pelos cantos e apagar com `Delete`. Uma barra em cima mostra as opções do que está selecionado; o botão direito tem duplicar, trazer para a frente e mandar para trás.
  - **Imagem por cima:** os cantos mudam o tamanho sem entortar (`Shift` estica), as laterais recortam. Também tem opacidade, girar, espelhar, tamanho real e tirar o recorte.
  - **Texto:** fonte (as do Windows), tamanho, negrito, itálico, sublinhado, alinhamento, cor da letra, fundo ou sem fundo e contorno. Dois cliques ou `Enter` editam o texto de novo; puxar o canto aumenta a letra.
  - **Borrar área** borra tudo o que estiver embaixo, inclusive textos e imagens por cima, e também pode ser arrastado depois. A **borracha** só apaga a imagem de fundo.
- **Clipes (replay instantâneo):** como o da NVIDIA. Grava a tela o tempo todo e `Alt + F10` salva os últimos segundos (15 s a 10 min) em `Vídeos\CLIPES`, com o som do PC e, se quiser, o microfone. A tela é capturada e codificada na placa de vídeo (NVENC, AMD ou Intel, com o processador como último recurso). Numa RTX 3060, gravando 1080p a 60 FPS, usa cerca de 2% de um núcleo do processador, e salvar leva menos de 1 segundo.
- **Gravação:** `Alt + F9` começa e para. Grava até você parar, com as mesmas configurações dos clipes, e salva em `Vídeos\CLIPES` como `gravacao-....mp4`. Um "● REC" com o tempo aparece no canto, mas não sai no vídeo. Se o programa fechar no meio, o que foi gravado vira vídeo na pasta na próxima vez que ele abrir.
- **Jogos em tela cheia (BlueStacks e outros):** quando um jogo em tela cheia ganha ou perde o foco (`Alt + Tab`, tecla Windows, um aviso), o Windows tira a tela da captura por um instante (erro `887a0026`). O programa percebe na hora e volta a gravar em menos de 0,1 segundo, **sem perder o que já estava no replay**: o clipe passa pelo ponto da queda com um salto de menos de 1 segundo, e o segundo logo antes da queda também entra. A gravação (`Alt + F9`) continua no mesmo vídeo.
- **Vigia da captura:** se a captura travar sem nenhum erro, o replay reinicia sozinho em cerca de 2 segundos, também sem perder o que já tinha. Um clipe nunca sai com imagem de minutos atrás.
- **Editor de clipes:** um clique num clipe ou gravação da galeria abre o editor. Toca o vídeo (Espaço ou clique nele) e repete só o trecho escolhido. Arraste as alças da linha do tempo ou use `I` e `O` para marcar início e fim; `←` e `→` andam um quadro e, com `Shift`, 1 segundo. Dá para mudar o volume (0 a 200%) ou tirar o som. **Salvar como novo** (`Ctrl + S`) põe o corte ao lado do original; **Substituir original** troca o arquivo e manda o original para a Lixeira. O corte é instantâneo e sem perder qualidade, porque o vídeo é copiado sem recodificar: o início encaixa no quadro-chave mais perto (os clipes têm um por segundo). O vídeo toca pelo Windows Media Player que já vem no Windows; sem ele, o clipe abre no player.
- **Remover trechos do meio (v2.1):** no editor, **Remover trecho** (`R`) tira um pedaço do meio sem mexer no resto: o primeiro aperto marca o começo, o segundo marca o fim, e o pedaço fica vermelho na linha do tempo. Dá para remover vários; o botão direito num trecho vermelho devolve ele, **Desfazer** (`Ctrl + Z`) devolve o último e `Esc` cancela uma marcação pela metade. Tocando, o editor pula os trechos removidos, para mostrar como vai ficar. Ao salvar, os pedaços que sobraram são emendados no quadro exato; nesse caso o vídeo é recodificado (pela placa de vídeo, quando ela aceita), porque sem recodificar a emenda só poderia cair num quadro-chave. Salvando, o editor mostra a porcentagem (uma gravação de 5 min leva ~30 s na placa NVIDIA); fechar no meio não fecha — fechar de novo em até 4 s cancela, e as marcações ficam no editor se der erro (v2.2).
- **Desenhar na tela (v2.3):** `Ctrl + Alt + D` abre uma camada transparente por cima do monitor onde está o mouse, para riscar enquanto grava um tutorial. Caneta (`P`, `Shift` faz linha reta), marca-texto translúcido (`M`), seta (`A`), retângulo (`R`) e círculo (`C`), 6 cores (`1` a `6`) e espessura pela rodinha do mouse. `Ctrl + Z` ou o botão direito desfazem, `Delete` limpa e `Esc` fecha e apaga tudo. Apertar `Ctrl + Alt + D` de novo deixa o desenho na tela e o clique passa para os programas (para continuar usando o PC); mais uma vez volta a desenhar. O desenho sai nas gravações e nos clipes; a barra de ferramentas não.
- **Otimização (v2.4):** janela própria no `Win + X` (substitui o menu do Win + X do Windows; ele continua no botão direito do Iniciar) e submenu **Trajado Tools** no botão direito da área de trabalho.
  - **Modo jogo** (`Ctrl + Alt + G`): pensado para emulador (BlueStacks) e jogos que dependem do processador. Põe o plano de energia em desempenho (se o ativo já for de desempenho, como SnyX OS, Bitsum ou Alto desempenho, mantém), o jogo em prioridade alta, o relógio do Windows em 0,5 ms, libera a RAM dos outros programas (o jogo não é tocado) e fecha os programas marcados com ★. Desligar desfaz tudo. Pode ligar sozinho quando o BlueStacks abrir. Ao ligar e ao desligar, aparece um aviso na tela (por cima do jogo, sem sair nos clipes), sem som.
  - **Memória RAM:** uso ao vivo, **Liberar RAM** (esvazia a memória em uso dos outros programas, sem administrador), **Limpar cache da RAM** (memória em espera; pede administrador) e limpeza automática acima de 75 a 90%.
  - **Discord:** memória em uso ao vivo e **Enxugar o Discord agora** (devolve ao Windows a memória que ele segura parada). No modo jogo, o Discord fica em prioridade baixa e é enxugado a cada minuto; voz e mensagens continuam funcionando. Dicas das configurações do próprio Discord que mais pesam.
  - **Limpeza com tamanho:** temporários, miniaturas, relatórios de erro, logs do BlueStacks, cache de shaders, temporários do Windows (administrador) e Lixeira, cada um com o espaço que ocupa. Só apaga dentro dessas pastas, pula o que estiver em uso e nunca segue atalho de pasta. Lixeira e shaders vêm desmarcados.
  - **Programas que mais pesam:** CPU e memória em uso (como o Gerenciador de Tarefas) somando as janelas de cada programa, com **Fechar** (confirma no próprio botão) e ★ para fechar no modo jogo. Programas do Windows ficam de fora, inclusive os que o Windows reabre sozinho (pesquisa do Iniciar, serviços do driver da NVIDIA).
  - **Abrem com o Windows:** liga e desliga como o Gerenciador de Tarefas (nada é apagado).
  - **Ferramentas:** limpar cache de DNS, reiniciar o Explorer, esvaziar Lixeira, desligar a gravação em segundo plano do Xbox Game Bar e dicas de configuração do BlueStacks.
- **Player de música (v2.5):** `Ctrl + Alt + M` abre um player leve, **sem navegador** (nada de Edge, WebView ou Chrome por baixo). A chave **Músicas | YouTube** ao lado da busca escolhe onde procurar: o catálogo do YouTube Music (só músicas, com artista, álbum, duração e capa) ou o YouTube normal (versões ao vivo, covers, remixes, mixes; transmissões ao vivo ficam de fora). A escolha fica guardada. A busca também aceita link do YouTube ou de playlist colado. O áudio é baixado pelo [yt-dlp](https://github.com/yt-dlp/yt-dlp) para um cache, decodificado pelo ffmpeg e tocado direto pela placa de som: sem vídeo, sem anúncio, alguns MB de memória.
  - **Fila tipo rádio:** dois cliques numa música tocam ela, e as parecidas (o mix do YouTube Music) entram na fila. Quando a fila acaba, segue com mais parecidas (botão de repetir aceso; clique para desligar). A próxima música fica baixada antes da hora, então a troca é instantânea.
  - **Favoritas**, **Tocar em seguida**, **Adicionar à fila** e **Copiar link** no botão direito. A fila, o volume e o ponto onde parou ficam guardados para a próxima vez.
  - **Playlists (v2.7):** aba **Playlists** com quantas você quiser. **+ Nova playlist** cria; o botão direito em qualquer música (busca, fila, favoritas) tem **Adicionar à playlist ▸** (marcada = já está nela; clicar tira), e o **+** ao lado do coração faz o mesmo com a música que está tocando. Na fila, **Salvar a fila como playlist…** guarda a fila inteira. Dois cliques abrem a playlist; lá dentro, dois cliques tocam a partir daquela música (a playlist vira a fila), e os botões no topo tocam do começo ou em ordem aleatória. Botão direito: subir, descer, tirar (`Delete`); na lista de playlists: renomear, apagar, adicionar tudo à fila. `Backspace` volta. Ficam em `musica-playlists.txt`.
  - **Música +18 (v2.7.1):** vídeo do YouTube com trava de idade só toca com login. Nesse caso o player procura a faixa oficial da mesma música no YouTube Music (que normalmente não tem a trava, com título e duração parecidos) e toca essa no lugar. Se não achar, avisa para procurar na aba **Músicas**.
  - **Teclas de mídia** do teclado (tocar/pausar, próxima, anterior) controlam o player enquanto ele toca e até 15 minutos depois de pausar; fora disso, continuam indo para os outros programas. Com a janela fechada, um aviso mostra o nome da música (sem sair nos clipes).
  - **Botão de volume que gira (v2.8)**, como o do teclado MECHLANDS M75: com música tocando, girar muda **só o volume da música** (2% por clique, com aviso no canto da tela). Apertar o botão: **um clique** pausa ou continua, **dois cliques** pulam para a próxima, **segurar** deixa a música muda (segurar de novo volta o som). Com a música pausada ou sem música, girar muda o volume do Windows; `Ctrl` + girar ou apertar sempre mexe no Windows. Precisa do serviço do Windows **Dispositivos de Interface Humana** (hidserv) ligado: Windows enxuto às vezes o desativa, e aí o botão não faz nada.
  - Na janela: `Enter` busca, `Espaço` pausa, `Ctrl + ←/→` anterior e próxima, `Ctrl + ↑/↓` volume, `Delete` tira da fila. Fechar a janela não para a música; o ícone perto do relógio também pausa e pula.
  - **Atividade no Discord (v2.6):** com o Discord aberto, o perfil mostra "Ouvindo Trajado Tools" com a música, o artista, a capa, a barra de tempo e um botão "Ouvir no YouTube"; clicar no nome da música ou na capa abre o Instagram [@trajadovendas](https://www.instagram.com/trajadovendas) (troca em `DiscordLink=` no `config.ini`; vazio tira o link); na lista de membros aparece "Ouvindo *nome da música*". Some ao pausar. Liga e desliga em **Mostrar a música no Discord**, no menu do ícone perto do relógio (o Discord precisa estar com "Compartilhar sua atividade" ligado). Conversa só com o Discord do próprio PC, pelo canal local dele; não manda nada para a internet.
  - O cache guarda no máximo 400 MB de músicas já ouvidas (as mais antigas saem primeiro) e pode ser apagado na limpeza da Otimização.
- **Galeria (`Alt + Z`):** prints, clipes e gravações numa tela só, separados por dia, com o replay, a gravação e as configurações no topo. Um clique abre (vídeo no editor de clipes, print no editor de imagem); o botão direito também tem **Assistir no player**.
  - **Selecionar vários:** arraste um retângulo com o mouse (a tela rola sozinha perto da borda), clique no círculo do canto, use `Ctrl + clique`, `Shift + clique` ou `Ctrl + A`.
  - **Com a seleção:** copiar (cola como arquivos no WhatsApp, Discord ou numa pasta), mostrar na pasta, mandar para a Lixeira (`Delete`) ou **excluir permanentemente** (`Shift + Delete`, pede confirmação).
  - **Configurações:** duração, qualidade, resolução, FPS, taxa de bits, formato (H.264, HEVC ou AV1, conforme a placa), monitor, som, cursor, pasta e os **atalhos** dos vídeos.
- A galeria e os avisos não aparecem nos clipes nem nas gravações.
- **Atalhos configuráveis**, início junto com o Windows e opção de colar sozinho.

| Ação | Atalho padrão |
|---|---|
| Abrir o histórico | `Win + V` |
| Abrir os emotes | `Win + .` |
| Print da janela ativa | `Ctrl + Alt + J` |
| Print da tela inteira | `Ctrl + Alt + K` |
| Recortar parte da tela | `Win + Shift + S` |
| Galeria de prints e clipes | `Alt + Z` |
| Salvar clipe (replay) | `Alt + F10` |
| Iniciar ou parar a gravação | `Alt + F9` |
| Ligar ou desligar o replay | `Alt + Shift + F10` |
| Desenhar na tela | `Ctrl + Alt + D` |
| Ligar ou desligar o modo jogo | `Ctrl + Alt + G` |
| Abrir a otimização | `Win + X` |
| Abrir o player de música | `Ctrl + Alt + M` |

No Histórico e nos Salvos, um clique mostra o item e o duplo clique (ou Enter) copia, cola e fecha.

## Instalar

Baixe o zip da versão mais recente em [Releases](../../releases), extraia em uma pasta e abra o `TrajadoTools.exe`. Requer Windows 10 ou mais novo com .NET Framework 4.5.

Os clipes e as gravações precisam do [ffmpeg](https://ffmpeg.org) (versão 7 ou mais nova). Se ele não estiver no computador, use **Baixar o ffmpeg** nas configurações da galeria (`Alt + Z`). O programa baixa o pacote oficial do [gyan.dev](https://www.gyan.dev/ffmpeg/builds/), com cerca de 115 MB, e guarda só o `ffmpeg.exe` em `%LOCALAPPDATA%\TrajadoTools\ffmpeg`. Ele também é encontrado se estiver ao lado do `.exe` ou no `PATH`.

O player de música precisa do ffmpeg e do [yt-dlp](https://github.com/yt-dlp/yt-dlp). Sem o yt-dlp, a janela do player mostra um aviso: um clique baixa a versão oficial do GitHub (cerca de 24 MB), confere o hash SHA-256 publicado pelo projeto e guarda em `%LOCALAPPDATA%\TrajadoTools\yt-dlp`. A cada 2 dias, ao abrir o player, o programa vê se saiu versão nova e atualiza sozinho, porque o YouTube muda com frequência.

## Compilar

Rode o `compilar.bat`. Ele usa o compilador que já vem no Windows, fecha o programa se estiver aberto, compila e abre a versão nova.

## Onde ficam os dados

| O quê | Pasta |
|---|---|
| Histórico | `%USERPROFILE%\TrajadoTools` |
| Prints | `Imagens\PRINTS` |
| Clipes e gravações | `Vídeos\CLIPES` (dá para mudar) |
| Replay, gravação em andamento e miniaturas | `%LOCALAPPDATA%\TrajadoTools` |
| Salvos e configurações | `%APPDATA%\TrajadoTools` |
| Fila, favoritas e volume do player | `%APPDATA%\TrajadoTools\musica*` |
| Cache de músicas e o yt-dlp | `%LOCALAPPDATA%\TrajadoTools\musica` e `\yt-dlp` |

O histórico fica em arquivos comuns, sem criptografia. Tudo o que você copiar, inclusive senhas, é gravado nessa pasta até vencer o prazo, sair da lista ou ser apagado. Use **Pausar captura** no ícone perto do relógio para evitar isso.

## Testes

`testes/Teste.cs` testa o programa sem tocar no seu histórico. Só entra na compilação com `/define:TESTE`:

```
set WPF=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\WPF
csc /target:exe /platform:x86 /define:TESTE /resource:emojis.gz,emojis.gz /out:teste.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:Microsoft.VisualBasic.dll /lib:"%WPF%" /r:PresentationCore.dll /r:PresentationFramework.dll /r:WindowsBase.dll /r:WindowsFormsIntegration.dll /r:System.Xaml.dll TrajadoTools.cs testes\Teste.cs
teste.exe <pasta para os arquivos de teste>
```

`teste.exe <pasta> editor` testa o editor de clipes: monta um clipe como o replay faz, confere os quadros-chave lidos do .mp4 contra os do ffmpeg, corta, muda o volume, remove trechos do meio (e confere que som e vídeo saem com a mesma duração), abre a janela fora da tela (sem tirar o foco de ninguém) e salva fotos dela. `teste.exe <pasta> otimizacao` testa a limpeza numa pasta de teste (com arquivo em uso e um atalho de pasta apontando para fora, que não pode ser seguido), memória, lista de programas, planos de energia (só lendo), o menu do botão direito e a aba. `teste.exe <pasta> desenho` testa o desenho na tela (ferramentas, cores, desfazer, o modo que deixa o clique passar) numa janela fora da tela. `teste.exe <pasta> musica` testa o player (precisa de internet): leitor de JSON, busca e mix do YouTube Music, download pelo yt-dlp (cache e cancelamento), a reprodução em volume 0 (posição, pausa, pular, fim da música, arquivo estragado), a fila, as favoritas e a janela, com fotos dela. `teste.exe <pasta> icone` gera o `icone.ico`.

Deixe o mouse no monitor principal: o editor e a galeria abrem na tela do mouse, e os testes do editor contam com uma tela larga.

Os testes de vídeo gravam a tela de verdade por alguns segundos (com o ffmpeg) e congelam o ffmpeg de propósito para testar o vigia. `teste.exe <pasta> clipes` roda só eles. `teste.exe <pasta> sincronia` pisca um quadrado branco no canto da tela e toca um bipe ao mesmo tempo, para medir se o som está no compasso do vídeo.
