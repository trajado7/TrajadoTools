// =====================================================================
//  TrajadoTools.cs  (Trajado Tools; ate a versao 1.6 se chamava ClipHistorico)
//  Area de transferencia, prints, clipes e gravacao de tela para Windows
//
//  Abas: Historico (textos e imagens copiados), Salvos (seus textos fixos)
//  e Emotes coloridos (com busca em portugues, como o Win + . do Windows).
//
//  Atalhos padrao (mude na engrenagem da janela):
//    Win + V ............ historico
//    Win + . ............ emotes
//    Ctrl + Alt + J ..... print da janela ativa (funciona dentro de jogos)
//    Ctrl + Alt + K ..... print da tela inteira
//    Win + Shift + S .... recortar parte da tela (funciona em tela cheia)
//    Alt + Z ............ galeria de prints e clipes (como a da NVIDIA)
//    Alt + F10 .......... salvar os ultimos segundos da tela (replay)
//    Alt + Shift + F10 .. ligar ou desligar o replay
//    Alt + F9 ........... iniciar ou parar a gravacao da tela
//    Ctrl + Alt + D ..... desenhar na tela (para tutoriais gravados)
//    Ctrl + Alt + G ..... ligar ou desligar o modo jogo
//    Win + X ............ otimizacao (modo jogo, RAM, limpeza, programas)
//    Ctrl + Alt + M ..... player de musica (sem navegador; teclas de midia)
//
//  Compilar: rode o compilar.bat (usa o compilador do proprio Windows).
//  Escrito em C# 5 para funcionar com o csc.exe do .NET Framework 4.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;
using SaveFileDialog = System.Windows.Forms.SaveFileDialog;   // o WPF (editor de clipe) tem outro com o mesmo nome
using OpenFileDialog = System.Windows.Forms.OpenFileDialog;


// ---------------------------------------------------------------------
// 1. CONFIGURACOES
// ---------------------------------------------------------------------

// Uma combinacao de teclas. Os valores dos modificadores sao os mesmos do Windows.
struct Atalho
{
    public const int Alt = 1, Ctrl = 2, Shift = 4, Win = 8;

    public readonly int Mods;
    public readonly int Vk;

    public Atalho(int mods, int vk) { Mods = mods; Vk = vk; }

    public bool Vazio { get { return Vk == 0; } }
    public bool Igual(Atalho o) { return Mods == o.Mods && Vk == o.Vk; }

    public override string ToString()
    {
        if (Vazio) return "Nenhum";
        StringBuilder sb = new StringBuilder();
        if ((Mods & Win) != 0)   sb.Append("Win + ");
        if ((Mods & Ctrl) != 0)  sb.Append("Ctrl + ");
        if ((Mods & Alt) != 0)   sb.Append("Alt + ");
        if ((Mods & Shift) != 0) sb.Append("Shift + ");
        sb.Append(NomeTecla(Vk));
        return sb.ToString();
    }

    public static string NomeTecla(int vk)
    {
        if ((vk >= 0x30 && vk <= 0x39) || (vk >= 0x41 && vk <= 0x5A)) return ((char)vk).ToString();
        if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
        if (vk >= 0x60 && vk <= 0x69) return "Num " + (vk - 0x60);
        switch (vk)
        {
            case 0xBE: return ".";
            case 0xBC: return ",";
            case 0xBD: return "-";
            case 0xBB: return "=";
            case 0xBF: return ";";
            case 0xC1: return "/";
            case 0x20: return "Espa\u00e7o";
            case 0x0D: return "Enter";
            case 0x09: return "Tab";
            case 0x2C: return "PrintScreen";
            case 0x13: return "Pause";
            case 0x91: return "ScrollLock";
            case 0x2D: return "Insert";
            case 0x2E: return "Delete";
            case 0x24: return "Home";
            case 0x23: return "End";
            case 0x21: return "PageUp";
            case 0x22: return "PageDown";
            case 0x25: return "Esquerda";
            case 0x26: return "Cima";
            case 0x27: return "Direita";
            case 0x28: return "Baixo";
        }
        return ((Keys)vk).ToString();
    }

    // Teclas que podem ser usadas sozinhas, sem Ctrl/Alt/Shift/Win
    public static bool PodeSozinha(int vk)
    {
        return (vk >= 0x70 && vk <= 0x87) || vk == 0x2C || vk == 0x13 || vk == 0x91;
    }
}

static class Config
{
    // Limites do historico
    public const int MaxTextos      = 50;
    public const int MaxImagens     = 10;
    public const int TextoEmMemoria = 4096;   // textos maiores ficam so no disco
    public const int MaxRecentes    = 32;     // emotes recentes

    public const string Nome = "Trajado Tools";

    // Pastas
    public static readonly string Pasta = PastaDoApp(Environment.SpecialFolder.UserProfile);        // historico
    public static readonly string PastaPrints = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "PRINTS");            // prints
    public static readonly string PastaDados = PastaDoApp(Environment.SpecialFolder.ApplicationData); // config, salvos, recentes
                                                                                                    // (o "Limpar tudo" nao mexe aqui)

    // O app se chamava ClipHistorico: na primeira abertura a pasta antiga vira
    // TrajadoTools (renomear na mesma unidade e instantaneo e nao copia nada).
    // Se nao der (arquivo aberto), continua usando a antiga.
    public static string PastaDoApp(Environment.SpecialFolder raiz)
    {
        string b = Environment.GetFolderPath(raiz);
        string nova = Path.Combine(b, "TrajadoTools"), velha = Path.Combine(b, "ClipHistorico");
        if (Directory.Exists(nova) || !Directory.Exists(velha)) return nova;
#if TESTE
        return velha;   // os testes nunca mexem nas pastas de verdade
#else
        try { Directory.Move(velha, nova); return nova; }
        catch { return velha; }
#endif
    }

    // null = pode usar; senao, o motivo
    public static string ProblemaDoAtalho(int i, Atalho a)
    {
        if ((a.Mods & ~Atalho.Shift) == 0 && !Atalho.PodeSozinha(a.Vk))
            return "Use junto com Ctrl, Alt ou Win (ex.: Ctrl + Alt + " + Atalho.NomeTecla(a.Vk) + ").";
        for (int j = 0; j < Atalhos.Length; j++)
            if (j != i && Atalhos[j].Igual(a)) return a + " já está em: " + NomesAcoes[j];
        return null;
    }
    // Opcoes (mudam pela engrenagem)
    public static bool ColarAuto     = false;
    public static bool SomAoCapturar = true;

    // Prazo do historico em horas (0 = nunca apaga por tempo)
    public static int PrazoHoras = 24;
    // Otimizacao (v2.4)
    public static bool ModoJogoAuto = false;          // liga o modo jogo quando o BlueStacks abre
    public static bool MenuDireito  = true;           // submenu no botao direito da area de trabalho
    public static int  AutoRam      = 0;              // libera a RAM sozinho acima de X% (0 = nao)
    public static bool DiscordLeve  = true;           // no modo jogo: Discord em prioridade baixa e enxuto a cada minuto
    public static List<string> FecharNoJogo = new List<string>();   // fechados ao ligar o modo jogo
    // Discord (v2.6): mostrar a musica do player no perfil
    public static bool DiscordAtividade = true;
    public static string DiscordAppId = "";   // vazio = o aplicativo "Trajado Tools" do dono
    public static string DiscordLink = "https://www.instagram.com/trajadovendas";   // clique no nome da musica e na capa; vazio = sem link
    public static readonly int[] Prazos = { 1, 12, 24, 168, 720, 0 };
    public static readonly string[] NomesPrazos = { "1 hora", "12 horas", "1 dia", "7 dias", "30 dias", "Nunca" };

    // Acoes que tem atalho
    public const int AbrirHistorico = 0, AbrirEmotes = 1, PrintJanela = 2, PrintTela = 3, RecortarTela = 4,
                     AbrirGaleria = 5, SalvarClipe = 6, AlternarReplay = 7, Gravar = 8, DesenharNaTela = 9, ModoJogo = 10, AbrirOtimizacao = 11, AbrirMusica = 12;

    public static readonly string[] NomesAcoes =
    {
        "Abrir a \u00e1rea de transfer\u00eancia",
        "Abrir os emotes",
        "Print da janela ativa",
        "Print da tela inteira",
        "Recortar parte da tela",
        "Galeria de prints e clipes",
        "Salvar clipe (replay)",
        "Ligar ou desligar o replay",
        "Iniciar ou parar a gravação",
        "Desenhar na tela",
        "Ligar ou desligar o modo jogo",
        "Abrir a otimização",
        "Abrir o player de música"
    };

    public static readonly Atalho[] Padrao =
    {
        new Atalho(Atalho.Win, 0x56),                 // Win + V
        new Atalho(Atalho.Win, 0xBE),                 // Win + .
        new Atalho(Atalho.Ctrl | Atalho.Alt, 0x4A),   // Ctrl + Alt + J
        new Atalho(Atalho.Ctrl | Atalho.Alt, 0x4B),   // Ctrl + Alt + K
        new Atalho(Atalho.Win | Atalho.Shift, 0x53),  // Win + Shift + S
        new Atalho(Atalho.Alt, 0x5A),                 // Alt + Z
        new Atalho(Atalho.Alt, 0x79),                 // Alt + F10
        new Atalho(Atalho.Alt | Atalho.Shift, 0x79),  // Alt + Shift + F10
        new Atalho(Atalho.Alt, 0x78),                 // Alt + F9
        new Atalho(Atalho.Ctrl | Atalho.Alt, 0x44),   // Ctrl + Alt + D
        new Atalho(Atalho.Ctrl | Atalho.Alt, 0x47),   // Ctrl + Alt + G
        new Atalho(Atalho.Win, 0x58),                 // Win + X (substitui o menu do Win + X do Windows)
        new Atalho(Atalho.Ctrl | Atalho.Alt, 0x4D)    // Ctrl + Alt + M
    };

    public static Atalho[] Atalhos = (Atalho[])Padrao.Clone();

    static string Arquivo { get { return Path.Combine(PastaDados, "config.ini"); } }

    public static void Carregar()
    {
        try
        {
            if (!File.Exists(Arquivo)) return;
            foreach (string linha in File.ReadAllLines(Arquivo))
            {
                int igual = linha.IndexOf('=');
                if (igual <= 0) continue;
                string chave = linha.Substring(0, igual).Trim();
                string valor = linha.Substring(igual + 1).Trim();

                if (chave == "ColarAuto") ColarAuto = valor == "1";
                else if (chave == "Som") SomAoCapturar = valor == "1";
                else if (chave == "ModoJogoAuto") ModoJogoAuto = valor == "1";
                else if (chave == "MenuDireito") MenuDireito = valor == "1";
                else if (chave == "DiscordLeve") DiscordLeve = valor == "1";
                else if (chave == "DiscordAtividade") DiscordAtividade = valor == "1";
                else if (chave == "DiscordAppId") { ulong id; if (valor.Length == 0 || ulong.TryParse(valor, out id)) DiscordAppId = valor; }
                else if (chave == "DiscordLink") { if (valor.Length == 0 || (valor.StartsWith("https://") && valor.Length <= 256)) DiscordLink = valor; }
                else if (chave == "AutoRam") { int r; if (int.TryParse(valor, out r) && r >= 0 && r <= 99) AutoRam = r; }
                else if (chave == "FecharNoJogo")
                {
                    FecharNoJogo = new List<string>();
                    foreach (string n in valor.Split('|')) if (n.Trim().Length > 0) FecharNoJogo.Add(n.Trim());
                }
                else if (chave == "PrazoHoras")
                {
                    int h;
                    if (int.TryParse(valor, out h) && h >= 0) PrazoHoras = h;
                }
                else if (chave.StartsWith("Atalho"))
                {
                    int i, mods, vk;
                    string[] p = valor.Split(',');
                    if (int.TryParse(chave.Substring(6), out i) && i >= 0 && i < Atalhos.Length &&
                        p.Length == 2 && int.TryParse(p[0], out mods) && int.TryParse(p[1], out vk))
                        Atalhos[i] = new Atalho(mods, vk);
                }
            }
        }
        catch (Exception ex) { App.Log("Erro ao ler config: " + ex.Message); }
    }

    public static void Salvar()
    {
        try
        {
            Directory.CreateDirectory(PastaDados);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("ColarAuto=" + (ColarAuto ? "1" : "0"));
            sb.AppendLine("Som=" + (SomAoCapturar ? "1" : "0"));
            sb.AppendLine("PrazoHoras=" + PrazoHoras);
            sb.AppendLine("ModoJogoAuto=" + (ModoJogoAuto ? "1" : "0"));
            sb.AppendLine("MenuDireito=" + (MenuDireito ? "1" : "0"));
            sb.AppendLine("AutoRam=" + AutoRam);
            sb.AppendLine("DiscordLeve=" + (DiscordLeve ? "1" : "0"));
            sb.AppendLine("DiscordAtividade=" + (DiscordAtividade ? "1" : "0"));
            sb.AppendLine("DiscordAppId=" + DiscordAppId);
            sb.AppendLine("DiscordLink=" + DiscordLink);
            sb.AppendLine("FecharNoJogo=" + string.Join("|", FecharNoJogo.ToArray()));
            for (int i = 0; i < Atalhos.Length; i++)
                sb.AppendLine("Atalho" + i + "=" + Atalhos[i].Mods + "," + Atalhos[i].Vk);
            File.WriteAllText(Arquivo, sb.ToString());
        }
        catch (Exception ex) { App.Log("Erro ao salvar config: " + ex.Message); }
    }
}


// ---------------------------------------------------------------------
// 2. FUNCOES DO WINDOWS
// ---------------------------------------------------------------------
static class Nativo
{
    [DllImport("user32.dll")] public static extern bool AddClipboardFormatListener(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool RemoveClipboardFormatListener(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mod, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ReleaseCapture();
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")]
    public static extern IntPtr SendMessageTexto(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr hIcon);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    public static extern int SetWindowTheme(IntPtr hWnd, string app, string idList);

    public delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern IntPtr SetWindowsHookEx(int idHook, HookProc fn, IntPtr hMod, uint threadId);
    [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hHook);
    [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hHook, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
    [DllImport("winmm.dll")] public static extern bool PlaySound(IntPtr som, IntPtr modulo, uint opcoes);
    [DllImport("kernel32.dll")] public static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")] public static extern void CopiarMemoria(IntPtr destino, IntPtr origem, IntPtr bytes);

    // Laco de mensagens proprio do gancho de teclado
    [StructLayout(LayoutKind.Sequential)]
    public struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }
    [DllImport("user32.dll")] public static extern int GetMessage(out MSG msg, IntPtr hWnd, uint min, uint max);
    [DllImport("user32.dll")] public static extern bool PostThreadMessage(uint thread, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("psapi.dll")] public static extern bool EmptyWorkingSet(IntPtr hProcess);

    // Usados pelo print
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hWnd, int attr, out RECT r, int size);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
    [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);

    public static void TemaEscuro(IntPtr h)
    {
        try { SetWindowTheme(h, "DarkMode_Explorer", null); } catch { }
    }
}


// ---------------------------------------------------------------------
// 3. APARENCIA
// ---------------------------------------------------------------------
static class Tema
{
    public static readonly Color Borda    = Color.FromArgb(56, 56, 68);
    public static readonly Color Fundo    = Color.FromArgb(22, 22, 27);
    public static readonly Color Painel   = Color.FromArgb(30, 30, 37);
    public static readonly Color Campo    = Color.FromArgb(42, 42, 52);
    public static readonly Color CampoSob = Color.FromArgb(52, 52, 64);
    public static readonly Color Selecao  = Color.FromArgb(50, 44, 74);
    public static readonly Color Destaque = Color.FromArgb(139, 92, 246);
    public static readonly Color Texto    = Color.FromArgb(236, 236, 242);
    public static readonly Color Suave    = Color.FromArgb(146, 146, 162);
    public static readonly Color Fechar   = Color.FromArgb(196, 43, 28);
    public static readonly Color Perigo   = Color.FromArgb(240, 90, 80);
    public static readonly Color Sucesso  = Color.FromArgb(80, 200, 120);

    public static readonly Font Titulo   = new Font("Segoe UI Semibold", 12f);
    public static readonly Font Aba      = new Font("Segoe UI Semibold", 10.5f);
    public static readonly Font Normal   = new Font("Segoe UI", 10f);
    public static readonly Font Negrito  = new Font("Segoe UI Semibold", 10f);
    public static readonly Font Pequena  = new Font("Segoe UI", 8.5f);
    public static readonly Font Mono     = new Font("Consolas", 10.5f);
    public static readonly Font Icone    = new Font("Segoe UI Semibold", 11f);
    public static readonly Font Simbolo  = new Font("Marlett", 9f);
    public static readonly Font Engrenagem = new Font("Segoe UI Symbol", 13f);
    static Font emote;
    public static Font Emote { get { return emote ?? (emote = new Font("Segoe UI Emoji", 17f)); } }

    public const TextFormatFlags Linha = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
        TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
    public const TextFormatFlags Centro = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
        TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

    public const string Ponto = "  \u2022  ";

    // Pinceis reaproveitados
    static readonly Dictionary<int, SolidBrush> pinceis = new Dictionary<int, SolidBrush>();
    public static Brush Pincel(Color c)
    {
        SolidBrush b;
        if (!pinceis.TryGetValue(c.ToArgb(), out b)) { b = new SolidBrush(c); pinceis[c.ToArgb()] = b; }
        return b;
    }

    public static GraphicsPath Arredondado(Rectangle r, int raio)
    {
        int d = raio * 2;
        GraphicsPath p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static string Hora(DateTime h)
    {
        DateTime hoje = DateTime.Today;
        if (h.Date == hoje) return "Hoje, " + h.ToString("HH:mm");
        if (h.Date == hoje.AddDays(-1)) return "Ontem, " + h.ToString("HH:mm");
        return h.ToString("dd'/'MM', 'HH:mm");
    }

    // "Coracao" e "cora\u00e7\u00e3o" viram a mesma coisa na busca
    public static string Dobrar(string s)
    {
        string d = s.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        StringBuilder sb = new StringBuilder(d.Length);
        foreach (char c in d)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
    }

    // Titulo = primeira linha que nao esta vazia, com espacos juntados
    public static string TituloDe(string t)
    {
        string linha = "";
        using (StringReader r = new StringReader(t))
        {
            string l;
            while ((l = r.ReadLine()) != null)
                if (l.Trim().Length > 0) { linha = l; break; }
        }
        StringBuilder sb = new StringBuilder(Math.Min(linha.Length, 200));
        bool espaco = false;
        foreach (char c in linha.Trim())
        {
            if (char.IsWhiteSpace(c)) { espaco = true; continue; }
            if (espaco) { sb.Append(' '); espaco = false; }
            sb.Append(c);
            if (sb.Length >= 200) break;
        }
        return sb.ToString();
    }

    // Icone roxo de prancheta, desenhado na hora
    // Icone do programa: o 🥋 do Windows com a faixa preta (lá ela vem
    // laranja, 240,58,23). Cada pixel e uma mistura de laranja com o cinza do
    // quimono ou do contorno: so a parte laranja vira preto, e as bordas
    // continuam suaves.
    public static Bitmap Quimono(int lado)
    {
        Bitmap b = EmojiCor.Criar(char.ConvertFromUtf32(0x1F94B), lado, lado * 0.72f);
        if (b == null) return null;
        Bitmap r = new Bitmap(lado, lado, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(r)) g.DrawImage(b, 0, 0, lado, lado);
        b.Dispose();
        PintarFaixaDePreto(r);
        return r;
    }

    public static void PintarFaixaDePreto(Bitmap b)
    {
        const int oR = 240, oB = 23, faixa = 18;
        Rectangle area = new Rectangle(0, 0, b.Width, b.Height);
        BitmapData d = b.LockBits(area, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        int[] px = new int[b.Width * b.Height];
        Marshal.Copy(d.Scan0, px, 0, px.Length);
        for (int i = 0; i < px.Length; i++)
        {
            int a = (px[i] >> 24) & 255, r = (px[i] >> 16) & 255, bl = px[i] & 255;
            if (a == 0) continue;
            double t = (r - bl) / (double)(oR - oB);   // quanto do pixel e laranja
            if (t <= 0.03) continue;
            if (t > 1) t = 1;
            double cinza = t >= 0.999 ? 0 : (bl - t * oB) / (1 - t);
            cinza = Math.Max(0, Math.Min(255, cinza));
            int n = (int)Math.Round(t * faixa + (1 - t) * cinza);
            px[i] = (a << 24) | (n << 16) | (n << 8) | n;
        }
        Marshal.Copy(px, 0, d.Scan0, px.Length);
        b.UnlockBits(d);
    }

    // Arquivo .ico com varios tamanhos (256 em PNG, os outros em bitmap, que
    // todo Windows le). null = nao deu para desenhar o emoji.
    public static byte[] ArquivoIco(int[] lados)
    {
        List<byte[]> imagens = new List<byte[]>();
        foreach (int lado in lados)
        {
            using (Bitmap b = Quimono(lado))
            {
                if (b == null) return null;
                imagens.Add(lado >= 256 ? Png(b) : Dib(b));
            }
        }
        MemoryStream ms = new MemoryStream();
        BinaryWriter w = new BinaryWriter(ms);
        w.Write((short)0); w.Write((short)1); w.Write((short)lados.Length);
        int desloc = 6 + 16 * lados.Length;
        for (int i = 0; i < lados.Length; i++)
        {
            byte l = (byte)(lados[i] >= 256 ? 0 : lados[i]);
            w.Write(l); w.Write(l); w.Write((byte)0); w.Write((byte)0);
            w.Write((short)1); w.Write((short)32);
            w.Write(imagens[i].Length); w.Write(desloc);
            desloc += imagens[i].Length;
        }
        foreach (byte[] im in imagens) w.Write(im);
        return ms.ToArray();
    }

    static byte[] Png(Bitmap b)
    {
        using (MemoryStream ms = new MemoryStream()) { b.Save(ms, ImageFormat.Png); return ms.ToArray(); }
    }

    static byte[] Dib(Bitmap b)
    {
        int lw = b.Width, lh = b.Height;
        MemoryStream ms = new MemoryStream();
        BinaryWriter w = new BinaryWriter(ms);
        w.Write(40); w.Write(lw); w.Write(lh * 2); w.Write((short)1); w.Write((short)32);
        w.Write(0); w.Write(0); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
        for (int y = lh - 1; y >= 0; y--)
            for (int x = 0; x < lw; x++)
            {
                Color c = b.GetPixel(x, y);
                w.Write(c.B); w.Write(c.G); w.Write(c.R); w.Write(c.A);
            }
        int linhaMascara = (lw + 31) / 32 * 4;
        w.Write(new byte[linhaMascara * lh]);   // a transparencia vem do alfa
        return ms.ToArray();
    }

    public static Icon CriarIcone(int lado = 32)
    {
        try
        {
            byte[] ico = ArquivoIco(new[] { 16, 20, 24, 32, 40, 48, 64 });
            if (ico != null) return new Icon(new MemoryStream(ico), lado, lado);
        }
        catch (Exception ex) { App.Log("Erro ao desenhar o icone: " + ex.Message); }
        return IconeDesenhado();
    }

    // Sem Direct2D (Windows muito antigo): a prancheta de antes
    static Icon IconeDesenhado()
    {
        using (Bitmap b = new Bitmap(32, 32))
        {
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath corpo = Arredondado(new Rectangle(4, 5, 24, 26), 5)) g.FillPath(Pincel(Destaque), corpo);
                using (GraphicsPath clipe = Arredondado(new Rectangle(10, 2, 12, 7), 2)) g.FillPath(Brushes.White, clipe);
                using (Pen p = new Pen(Color.White, 2.5f))
                {
                    g.DrawLine(p, 10, 15, 22, 15);
                    g.DrawLine(p, 10, 20, 22, 20);
                    g.DrawLine(p, 10, 25, 17, 25);
                }
            }
            IntPtr h = b.GetHicon();
            Icon temp = Icon.FromHandle(h);
            Icon copia = (Icon)temp.Clone();
            temp.Dispose();
            Nativo.DestroyIcon(h);
            return copia;
        }
    }
}

// ---------------------------------------------------------------------
// 4. UM ITEM DO HISTORICO
// ---------------------------------------------------------------------
class Item
{
    public string   Caminho;
    public DateTime Hora;
    public bool     Imagem;
    public string   Titulo = "";
    public string   Info   = "";
    public int      Tamanho;
    public int      Hash;
    Bitmap          mini;      // miniatura (so imagens), feita na primeira vez que aparece
    bool            miniFalhou;
    string texto;              // null quando o texto e grande e fica so no disco

    public Bitmap Mini
    {
        get
        {
            if (mini != null || miniFalhou || !Imagem) return mini;
            try
            {
                using (MemoryStream ms = new MemoryStream(File.ReadAllBytes(Caminho)))
                using (Image img = Image.FromStream(ms, false, false))
                    mini = Miniatura(img);
            }
            catch { miniFalhou = true; }
            return mini;
        }
    }

    public void LiberarMini()
    {
        if (mini != null) { mini.Dispose(); mini = null; }
    }

    public string Texto
    {
        get
        {
            if (texto != null) return texto;
            try { return File.ReadAllText(Caminho, Encoding.UTF8); } catch { return ""; }
        }
    }

    public bool Contem(string filtro)
    {
        return Texto.IndexOf(filtro, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public static Item DeArquivo(string caminho)
    {
        if (caminho.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
        {
            // Na abertura so le o cabecalho do PNG: nenhuma imagem e decodificada
            Item it = new Item();
            it.Caminho = caminho;
            it.Hora    = HoraDoNome(caminho);
            it.Imagem  = true;
            it.Titulo  = "Imagem";
            int w, h;
            if (TamanhoDoPng(caminho, out w, out h)) it.Info = w + " x " + h;
            return it;
        }
        return DeTexto(caminho, File.ReadAllText(caminho, Encoding.UTF8));
    }

    public static Item DeImagem(string caminho, Image img)
    {
        Item it = new Item();
        it.Caminho = caminho;
        it.Hora    = HoraDoNome(caminho);
        it.Imagem  = true;
        it.Titulo  = "Imagem";
        it.Info    = img.Width + " x " + img.Height;
        it.mini    = Miniatura(img);
        return it;
    }

    // Largura e altura ficam nos bytes 16 a 23 de todo PNG
    public static bool TamanhoDoPng(string caminho, out int w, out int h)
    {
        w = h = 0;
        try
        {
            byte[] b = new byte[24];
            using (FileStream fs = File.OpenRead(caminho))
                if (fs.Read(b, 0, 24) < 24) return false;
            if (b[0] != 0x89 || b[1] != 0x50 || b[2] != 0x4E || b[3] != 0x47) return false;
            w = (b[16] << 24) | (b[17] << 16) | (b[18] << 8) | b[19];
            h = (b[20] << 24) | (b[21] << 16) | (b[22] << 8) | b[23];
            return w > 0 && h > 0;
        }
        catch { return false; }
    }

    public static Item DeTexto(string caminho, string t)
    {
        Item it = new Item();
        it.Caminho = caminho;
        it.Hora    = HoraDoNome(caminho);
        it.Tamanho = t.Length;
        it.Hash    = t.GetHashCode();
        it.texto   = t.Length <= Config.TextoEmMemoria ? t : null;
        it.Info    = t.Length == 1 ? "1 caractere" : t.Length + " caracteres";

        it.Titulo  = Tema.TituloDe(t);
        return it;
    }

    public static DateTime HoraDoNome(string caminho)
    {
        DateTime d;
        string nome = Path.GetFileNameWithoutExtension(caminho);
        if (DateTime.TryParseExact(nome, "yyyyMMdd_HHmmssfff", CultureInfo.InvariantCulture, DateTimeStyles.None, out d))
            return d;
        try { return File.GetLastWriteTime(caminho); } catch { return DateTime.Now; }
    }

    // Miniatura 56x44 recortada no centro
    static Bitmap Miniatura(Image img)
    {
        const int w = 56, h = 44;
        float esc = Math.Max((float)w / img.Width, (float)h / img.Height);
        int tw = (int)Math.Ceiling(img.Width * esc);
        int th = (int)Math.Ceiling(img.Height * esc);
        Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(b))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode   = PixelOffsetMode.HighQuality;
            g.DrawImage(img, (w - tw) / 2, (h - th) / 2, tw, th);
        }
        return b;
    }
}


// ---------------------------------------------------------------------
// 5. HISTORICO (lista em memoria + arquivos na pasta)
// ---------------------------------------------------------------------
static class Historico
{
    public static readonly List<Item> Itens = new List<Item>();   // mais novo primeiro

    public static void Carregar()
    {
        Directory.CreateDirectory(Config.Pasta);
        List<string> arquivos = new List<string>();
        foreach (string f in Directory.GetFiles(Config.Pasta))
            if (EhDoHistorico(f)) arquivos.Add(f);
        arquivos.Sort(delegate(string a, string b) { return string.CompareOrdinal(Path.GetFileName(b), Path.GetFileName(a)); });

        foreach (string f in arquivos)
        {
            try { Itens.Add(Item.DeArquivo(f)); }
            catch (Exception ex) { App.Log("Nao foi possivel ler " + f + ": " + ex.Message); }
        }
        Limitar();
        Expirar(DateTime.Now);
    }

    // Apaga o que passou do prazo escolhido e diz quantos itens saíram.
    // Vale para o historico; textos salvos e a pasta de prints nao entram.
    public static int Expirar(DateTime agora)
    {
        if (Config.PrazoHoras <= 0) return 0;
        DateTime limite = agora.AddHours(-Config.PrazoHoras);
        int apagados = 0;
        for (int i = Itens.Count - 1; i >= 0; i--)
        {
            if (Itens[i].Hora >= limite) continue;
            Remover(Itens[i]);
            apagados++;
        }
        return apagados;
    }

    // Quando o item mais antigo vence (null = nada para vencer)
    public static DateTime? ProximoVencimento()
    {
        if (Config.PrazoHoras <= 0 || Itens.Count == 0) return null;
        DateTime velho = DateTime.MaxValue;
        foreach (Item it in Itens) if (it.Hora < velho) velho = it.Hora;
        return velho.AddHours(Config.PrazoHoras);
    }

    // So e do historico o arquivo com o nome que o proprio programa da
    // (20261105_002426867.png). O "Limpar tudo" apagava a pasta inteira, e
    // foi assim que o codigo-fonte sumiu quando estava nesta pasta.
    public static bool EhDoHistorico(string caminho)
    {
        string ext = Path.GetExtension(caminho).ToLowerInvariant();
        if (ext != ".txt" && ext != ".png") return false;
        DateTime d;
        return DateTime.TryParseExact(Path.GetFileNameWithoutExtension(caminho), "yyyyMMdd_HHmmssfff",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out d);
    }

    public static string NovoCaminho(string extensao)
    {
        DateTime agora = DateTime.Now;
        string p;
        do
        {
            p = Path.Combine(Config.Pasta, agora.ToString("yyyyMMdd_HHmmssfff") + extensao);
            agora = agora.AddMilliseconds(1);
        } while (File.Exists(p));
        return p;
    }

    public static void AdicionarTexto(string t)
    {
        if (string.IsNullOrWhiteSpace(t)) return;

        // Texto repetido: so sobe para o topo
        int h = t.GetHashCode();
        Item igual = null;
        foreach (Item it in Itens)
            if (!it.Imagem && it.Hash == h && it.Tamanho == t.Length && it.Texto == t) { igual = it; break; }
        if (igual != null) { ParaOTopo(igual); return; }

        Directory.CreateDirectory(Config.Pasta);
        string p = NovoCaminho(".txt");
        File.WriteAllText(p, t, new UTF8Encoding(true));
        Itens.Insert(0, Item.DeTexto(p, t));
        Limitar();
    }

    // Entra na lista depois que o arquivo ja foi gravado (ver App.GuardarImagem)
    public static void Inserir(Item it)
    {
        Itens.Insert(0, it);
        Limitar();
    }

    // Mantem no maximo X textos e Y imagens (apaga os mais antigos)
    public static void Limitar()
    {
        int textos = 0, imagens = 0;
        for (int i = 0; i < Itens.Count; i++)
        {
            Item it = Itens[i];
            bool sobra = it.Imagem ? ++imagens > Config.MaxImagens : ++textos > Config.MaxTextos;
            if (sobra) { Remover(it); i--; }
        }
    }

    public static void ParaOTopo(Item it)
    {
        string novo = NovoCaminho(Path.GetExtension(it.Caminho));
        try { File.Move(it.Caminho, novo); it.Caminho = novo; it.Hora = DateTime.Now; }
        catch { }
        Itens.Remove(it);
        Itens.Insert(0, it);
    }

    public static void Remover(Item it)
    {
        try { File.Delete(it.Caminho); } catch { }
        it.LiberarMini();
        Itens.Remove(it);
    }

    // Apaga a lista e os arquivos do historico. So os do historico: qualquer
    // outro arquivo que esteja na pasta fica onde esta.
    public static void LimparTudo()
    {
        foreach (Item it in Itens) it.LiberarMini();
        Itens.Clear();
        if (!Directory.Exists(Config.Pasta)) return;
        foreach (string f in Directory.GetFiles(Config.Pasta))
        {
            if (!EhDoHistorico(f)) continue;
            try { File.Delete(f); } catch { }
        }
    }

    // Le uma imagem sem deixar o arquivo travado
    public static Bitmap LerImagem(string caminho)
    {
        using (MemoryStream ms = new MemoryStream(File.ReadAllBytes(caminho)))
        using (Image img = Image.FromStream(ms))
            return new Bitmap(img);
    }

    // Imagem so do tamanho da caixa de previa: um print 4K ocuparia 33 MB
    public static Bitmap LerPrevia(string caminho, int larguraMax, int alturaMax)
    {
        using (MemoryStream ms = new MemoryStream(File.ReadAllBytes(caminho)))
        using (Image img = Image.FromStream(ms, false, false))
        {
            float esc = Math.Min(1f, Math.Min((float)larguraMax / img.Width, (float)alturaMax / img.Height));
            int w = Math.Max(1, (int)(img.Width * esc)), h = Math.Max(1, (int)(img.Height * esc));
            Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode   = PixelOffsetMode.HighQuality;
                g.DrawImage(img, 0, 0, w, h);
            }
            return b;
        }
    }

    // Grava a imagem do historico onde a pessoa escolheu. PNG e copia do
    // arquivo (sem perda e na hora); JPG e BMP nao tem transparencia, entao
    // vao sobre fundo branco.
    public static void SalvarComo(Item it, string destino)
    {
        string ext = Path.GetExtension(destino).ToLowerInvariant();
        if (ext == ".png") { File.Copy(it.Caminho, destino, true); return; }
        using (Bitmap img = LerImagem(it.Caminho)) Gravar(img, destino);
    }

    // Copia da imagem sobre fundo branco, para quem nao entende transparencia
    public static Bitmap SemTransparencia(Image img)
    {
        Bitmap plano = new Bitmap(img.Width, img.Height, PixelFormat.Format24bppRgb);
        using (Graphics g = Graphics.FromImage(plano))
        {
            g.Clear(Color.White);
            g.DrawImage(img, 0, 0, img.Width, img.Height);
        }
        return plano;
    }

    public static void Gravar(Image img, string destino)
    {
        string ext = Path.GetExtension(destino).ToLowerInvariant();
        if (ext == ".png") { img.Save(destino, ImageFormat.Png); return; }

        using (Bitmap plano = SemTransparencia(img))
        {
            if (ext == ".bmp") { plano.Save(destino, ImageFormat.Bmp); return; }

            foreach (ImageCodecInfo c in ImageCodecInfo.GetImageEncoders())
            {
                if (c.FormatID != ImageFormat.Jpeg.Guid) continue;
                using (EncoderParameters p = new EncoderParameters(1))
                {
                    p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 92L);
                    plano.Save(destino, c, p);
                }
                return;
            }
            plano.Save(destino, ImageFormat.Jpeg);
        }
    }
}

// ---------------------------------------------------------------------
// 5b. TEXTOS SALVOS (ficam em %APPDATA%, o "Limpar tudo" nao apaga)
// ---------------------------------------------------------------------
class Salvo
{
    public string   Caminho;
    public string   Texto;
    public string   Titulo;
    public DateTime Hora;
    public Item     Foto;      // imagem do salvo, ou null

    public bool TemImagem { get { return Foto != null; } }
    public bool TemTexto  { get { return Texto.Trim().Length > 0; } }
}

// O que vai ser entregue de um salvo que tem imagem. Nao e um Item do historico
// de proposito: la dentro a imagem entraria no prazo e seria apagada.
class EnvioSalvo
{
    public readonly Salvo Salvo;
    public readonly bool  ComTexto;
    public EnvioSalvo(Salvo salvo, bool comTexto) { Salvo = salvo; ComTexto = comTexto; }
}

static class Salvos
{
    static List<Salvo> itens;   // carregado so quando a aba e aberta

#if TESTE
    public static string PastaTeste;
    public static void Esquecer() { itens = null; }
    static string Pasta { get { return PastaTeste ?? Path.Combine(Config.PastaDados, "salvos"); } }
#else
    static string Pasta { get { return Path.Combine(Config.PastaDados, "salvos"); } }
#endif

    public static List<Salvo> Itens
    {
        get { if (itens == null) Carregar(); return itens; }
    }

    static void Carregar()
    {
        itens = new List<Salvo>();
        if (!Directory.Exists(Pasta)) return;
        string[] arquivos = Directory.GetFiles(Pasta, "*.txt");
        Array.Sort(arquivos, StringComparer.Ordinal);
        Array.Reverse(arquivos);   // mais novo primeiro
        foreach (string f in arquivos)
        {
            try { itens.Add(Criar(f, File.ReadAllText(f, Encoding.UTF8))); }
            catch (Exception ex) { App.Log("Nao foi possivel ler " + f + ": " + ex.Message); }
        }
    }

    static Salvo Criar(string caminho, string texto)
    {
        Salvo s = new Salvo();
        s.Caminho = caminho;
        s.Texto   = texto;
        s.Hora    = Item.HoraDoNome(caminho);
        string png = CaminhoImagem(s);
        if (File.Exists(png)) s.Foto = Item.DeArquivo(png);
        s.Titulo  = TituloDe(s);
        return s;
    }

    static string CaminhoImagem(Salvo s) { return Path.ChangeExtension(s.Caminho, ".png"); }

    static string TituloDe(Salvo s) { return s.TemTexto ? Tema.TituloDe(s.Texto) : "Imagem salva"; }

    public static Salvo Adicionar(string texto) { return Adicionar(texto, null); }

    // A imagem fica ao lado do texto, com o mesmo nome. Sem texto, salva so a imagem.
    public static Salvo Adicionar(string texto, Image imagem)
    {
        Directory.CreateDirectory(Pasta);
        DateTime agora = DateTime.Now;
        string p;
        do
        {
            p = Path.Combine(Pasta, agora.ToString("yyyyMMdd_HHmmssfff") + ".txt");
            agora = agora.AddMilliseconds(1);
        } while (File.Exists(p));

        if (imagem != null) Historico.Gravar(imagem, Path.ChangeExtension(p, ".png"));
        File.WriteAllText(p, texto, new UTF8Encoding(true));
        Salvo s = Criar(p, texto);
        Itens.Insert(0, s);
        return s;
    }

    // imagem = null tira a imagem do salvo
    public static void DefinirImagem(Salvo s, Image imagem)
    {
        string png = CaminhoImagem(s);
        if (s.Foto != null) { s.Foto.LiberarMini(); s.Foto = null; }
        if (imagem == null) File.Delete(png);
        else
        {
            Historico.Gravar(imagem, png);
            s.Foto = Item.DeArquivo(png);
        }
        s.Titulo = TituloDe(s);
    }

    public static void Alterar(Salvo s, string texto)
    {
        File.WriteAllText(s.Caminho, texto, new UTF8Encoding(true));
        s.Texto  = texto;
        s.Titulo = TituloDe(s);
    }

    public static void Remover(Salvo s)
    {
        try { File.Delete(s.Caminho); } catch { }
        try { File.Delete(CaminhoImagem(s)); } catch { }
        if (s.Foto != null) s.Foto.LiberarMini();
        Itens.Remove(s);
    }
}


// ---------------------------------------------------------------------
// 5c. EMOTES (lista embutida no .exe, carregada so quando a aba abre)
// ---------------------------------------------------------------------
class Emote
{
    public int    Categoria;
    public string Simbolo;
    public string Nome;
    public string Busca;   // nome + palavras-chave, sem acento
}

static class Emotes
{
    public const int Recentes = -1;

    public static readonly string[] Categorias =
    {
        "Carinhas", "Pessoas", "Animais e natureza", "Comidas", "Viagens e lugares",
        "Atividades", "Objetos", "S\u00edmbolos", "Bandeiras"
    };

    public static readonly string[] IconesCategorias =
    {
        "\U0001F600", "\U0001F44B", "\U0001F436", "\U0001F354", "\u2708",
        "\u26bd", "\U0001F4A1", "\u2764", "\U0001F3C1"
    };

    static List<Emote> todos;
    static List<string> recentes;

    public static List<Emote> Todos
    {
        get { if (todos == null) Carregar(); return todos; }
    }

    static void Carregar()
    {
        todos = new List<Emote>(1800);
        try
        {
            Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("emojis.gz");
            if (s == null) return;
            using (s)
            using (GZipStream gz = new GZipStream(s, CompressionMode.Decompress))
            using (StreamReader r = new StreamReader(gz, Encoding.UTF8))
            {
                string l;
                while ((l = r.ReadLine()) != null)
                {
                    string[] p = l.Split('\t');
                    if (p.Length < 4 || p[0].Length == 0) continue;
                    Emote e = new Emote();
                    e.Categoria = p[0][0] - '0';
                    e.Simbolo   = p[1];
                    e.Nome      = p[2];
                    e.Busca     = p[3];
                    todos.Add(e);
                }
            }
        }
        catch (Exception ex) { App.Log("Erro ao carregar emotes: " + ex.Message); }
    }

    // Solta a lista da memoria quando a janela fecha
    public static void Liberar() { todos = null; }

    public static List<Emote> Filtrar(int categoria, string busca)
    {
        List<Emote> r = new List<Emote>();
        string q = Tema.Dobrar(busca.Trim());

        if (q.Length > 0)
        {
            string[] palavras = q.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (Emote e in Todos)
            {
                bool ok = true;
                foreach (string w in palavras)
                    if (e.Busca.IndexOf(w, StringComparison.Ordinal) < 0) { ok = false; break; }
                if (ok) r.Add(e);
            }
            return r;
        }

        if (categoria == Recentes)
        {
            foreach (string sim in ListaRecentes)
            {
                Emote e = Achar(sim);
                if (e != null) r.Add(e);
            }
            return r;
        }

        foreach (Emote e in Todos) if (e.Categoria == categoria) r.Add(e);
        return r;
    }

    static Emote Achar(string simbolo)
    {
        foreach (Emote e in Todos) if (e.Simbolo == simbolo) return e;
        return null;
    }

    // ---- Recentes ----
    static string ArquivoRecentes { get { return Path.Combine(Config.PastaDados, "recentes.txt"); } }

    public static List<string> ListaRecentes
    {
        get
        {
            if (recentes == null)
            {
                recentes = new List<string>();
                try
                {
                    if (File.Exists(ArquivoRecentes))
                        foreach (string l in File.ReadAllLines(ArquivoRecentes, Encoding.UTF8))
                            if (l.Length > 0) recentes.Add(l);
                }
                catch { }
            }
            return recentes;
        }
    }

    public static void MarcarUsado(string simbolo)
    {
        List<string> r = ListaRecentes;
        r.Remove(simbolo);
        r.Insert(0, simbolo);
        while (r.Count > Config.MaxRecentes) r.RemoveAt(r.Count - 1);
        try
        {
            Directory.CreateDirectory(Config.PastaDados);
            File.WriteAllLines(ArquivoRecentes, r.ToArray(), new UTF8Encoding(false));
        }
        catch { }
    }
}


// ---------------------------------------------------------------------
// 5d. EMOJI COLORIDO
//
// GDI e GDI+ (o desenho normal do Windows Forms) so sabem fazer emoji
// preto e branco. Quem desenha a cor e o Direct2D com o DirectWrite, que
// usam a fonte colorida que ja vem no Windows. O .NET nao traz essas
// interfaces, entao as funcoes sao chamadas direto pela posicao de cada
// uma na tabela do objeto (os numeros abaixo sao da documentacao do SDK).
//
// Cada emoji vira um Bitmap transparente guardado em cache enquanto a
// janela esta aberta. Ao fechar, tudo e solto. Sem Direct2D, Disponivel
// fica false e a grade volta ao emoji preto e branco.
// ---------------------------------------------------------------------
static class EmojiCor
{
    [DllImport("d2d1.dll")] static extern int D2D1CreateFactory(int tipo, ref Guid iid, IntPtr opcoes, out IntPtr fabrica);
    [DllImport("dwrite.dll")] static extern int DWriteCreateFactory(int tipo, ref Guid iid, out IntPtr fabrica);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr hdc, ref InfoBitmap bi, uint uso, out IntPtr bits, IntPtr secao, uint desloc);

    [StructLayout(LayoutKind.Sequential)]
    struct InfoBitmap
    {
        public int Tamanho, Largura, Altura;
        public short Planos, Bits;
        public int Compressao, TamanhoImagem, Xppm, Yppm, Usadas, Importantes;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PropsAlvo { public int Tipo, Formato, Alfa; public float DpiX, DpiY; public int Uso, Nivel; }
    [StructLayout(LayoutKind.Sequential)] struct CorF { public float R, G, B, A; }
    [StructLayout(LayoutKind.Sequential)] struct RetF { public float E, C, D, B; }

    delegate uint FnSoltar(IntPtr eu);
    delegate int  FnCriarAlvo(IntPtr eu, ref PropsAlvo p, out IntPtr alvo);
    delegate int  FnCriarFormato(IntPtr eu, [MarshalAs(UnmanagedType.LPWStr)] string familia, IntPtr colecao, int peso, int estilo,
                                 int largura, float tamanho, [MarshalAs(UnmanagedType.LPWStr)] string local, out IntPtr formato);
    delegate int  FnDefinir(IntPtr eu, int valor);
    delegate int  FnCriarPincel(IntPtr eu, ref CorF cor, IntPtr props, out IntPtr pincel);
    delegate void FnDesenhar(IntPtr eu, [MarshalAs(UnmanagedType.LPWStr)] string texto, int tamanho, IntPtr formato,
                             ref RetF ret, IntPtr pincel, int opcoes, int medida);
    delegate void FnLimpar(IntPtr eu, ref CorF cor);
    delegate void FnIniciar(IntPtr eu);
    delegate int  FnTerminar(IntPtr eu, IntPtr a, IntPtr b);
    delegate int  FnLigar(IntPtr eu, IntPtr hdc, ref Nativo.RECT r);
    delegate void FnModoTexto(IntPtr eu, int modo);

    const int MaxCache = 400;   // perto de 7 MB; passou disso, recomeca
    const int LadoGrade = 40;
    const float FonteGrade = 27f;

    static bool falhou;
    static IntPtr fabrica, escrita, alvo, pincel;
    static IntPtr dc, dib, bits;
    static int ladoDib;
    static FnDesenhar desenhar;
    static FnLimpar limpar;
    static FnIniciar iniciar;
    static FnTerminar terminar;
    static FnLigar ligar;
    static readonly Dictionary<int, IntPtr> formatos = new Dictionary<int, IntPtr>();
    static readonly Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>();

    static T Funcao<T>(IntPtr objeto, int posicao) where T : class
    {
        IntPtr tabela = Marshal.ReadIntPtr(objeto);
        IntPtr f = Marshal.ReadIntPtr(tabela, posicao * IntPtr.Size);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(f, typeof(T));
    }

    static void Soltar(ref IntPtr objeto)
    {
        if (objeto == IntPtr.Zero) return;
        Funcao<FnSoltar>(objeto, 2)(objeto);
        objeto = IntPtr.Zero;
    }

    static bool Preparar()
    {
        if (alvo != IntPtr.Zero) return true;
        if (falhou) return false;
        try
        {
            Guid idD2d = new Guid("06152247-6f50-465a-9245-118bfd3b6007");
            Guid idDw  = new Guid("b859ee5a-d838-4b5b-a2e8-1adc7d93db48");
            if (D2D1CreateFactory(0, ref idD2d, IntPtr.Zero, out fabrica) < 0) throw new Exception("D2D1CreateFactory");
            if (DWriteCreateFactory(0, ref idDw, out escrita) < 0) throw new Exception("DWriteCreateFactory");

            // Software: nao abre a placa de video so para desenhar emoji
            PropsAlvo p = new PropsAlvo();
            p.Tipo = 1;      // D2D1_RENDER_TARGET_TYPE_SOFTWARE
            p.Formato = 87;  // DXGI_FORMAT_B8G8R8A8_UNORM
            p.Alfa = 1;      // D2D1_ALPHA_MODE_PREMULTIPLIED
            p.DpiX = p.DpiY = 96f;
            if (Funcao<FnCriarAlvo>(fabrica, 16)(fabrica, ref p, out alvo) < 0) throw new Exception("CreateDCRenderTarget");

            CorF preto = new CorF();
            preto.A = 1f;
            if (Funcao<FnCriarPincel>(alvo, 8)(alvo, ref preto, IntPtr.Zero, out pincel) < 0) throw new Exception("CreateSolidColorBrush");

            Funcao<FnModoTexto>(alvo, 34)(alvo, 2);   // suavizacao em tons de cinza: combina com fundo transparente
            desenhar = Funcao<FnDesenhar>(alvo, 27);
            limpar   = Funcao<FnLimpar>(alvo, 47);
            iniciar  = Funcao<FnIniciar>(alvo, 48);
            terminar = Funcao<FnTerminar>(alvo, 49);
            ligar    = Funcao<FnLigar>(alvo, 57);
            return true;
        }
        catch (Exception ex)
        {
            App.Log("Emoji colorido indisponivel: " + ex.Message);
            falhou = true;
            Liberar();
            return false;
        }
    }

    static IntPtr Formato(float tamanho)
    {
        int chave = (int)(tamanho * 10);
        IntPtr f;
        if (formatos.TryGetValue(chave, out f)) return f;
        if (Funcao<FnCriarFormato>(escrita, 15)(escrita, "Segoe UI Emoji", IntPtr.Zero, 400, 0, 5, tamanho, "pt-br", out f) < 0)
            return IntPtr.Zero;
        Funcao<FnDefinir>(f, 3)(f, 2);   // centro na horizontal
        Funcao<FnDefinir>(f, 4)(f, 2);   // centro na vertical
        Funcao<FnDefinir>(f, 5)(f, 1);   // sem quebra de linha
        formatos[chave] = f;
        return f;
    }

    static bool PrepararDib(int lado)
    {
        if (dib != IntPtr.Zero && ladoDib == lado) return true;
        if (dib != IntPtr.Zero) { DeleteObject(dib); dib = IntPtr.Zero; }
        if (dc == IntPtr.Zero) dc = CreateCompatibleDC(IntPtr.Zero);
        InfoBitmap bi = new InfoBitmap();
        bi.Tamanho = Marshal.SizeOf(typeof(InfoBitmap));
        bi.Largura = lado;
        bi.Altura  = -lado;   // de cima para baixo, igual ao Bitmap
        bi.Planos  = 1;
        bi.Bits    = 32;
        dib = CreateDIBSection(dc, ref bi, 0, out bits, IntPtr.Zero, 0);
        if (dib == IntPtr.Zero) return false;
        SelectObject(dc, dib);
        ladoDib = lado;
        return true;
    }

    // Desenha um emoji num Bitmap novo (quem chamou cuida dele). null = nao deu.
    public static Bitmap Criar(string simbolo, int lado, float tamanhoFonte)
    {
        if (string.IsNullOrEmpty(simbolo) || !Preparar()) return null;
        try
        {
            IntPtr formato = Formato(tamanhoFonte);
            if (formato == IntPtr.Zero || !PrepararDib(lado)) return null;

            Nativo.RECT r = new Nativo.RECT();
            r.Right = lado; r.Bottom = lado;
            if (ligar(alvo, dc, ref r) < 0) return null;

            RetF area = new RetF();
            area.D = lado; area.B = lado;
            CorF vazio = new CorF();
            iniciar(alvo);
            limpar(alvo, ref vazio);
            desenhar(alvo, simbolo, simbolo.Length, formato, ref area, pincel, 4, 0);   // 4 = fonte colorida
            if (terminar(alvo, IntPtr.Zero, IntPtr.Zero) < 0) return null;
            GdiFlush();

            Bitmap b = new Bitmap(lado, lado, PixelFormat.Format32bppPArgb);
            BitmapData d = b.LockBits(new Rectangle(0, 0, lado, lado), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            Nativo.CopiarMemoria(d.Scan0, bits, new IntPtr(lado * lado * 4));
            b.UnlockBits(d);
            return b;
        }
        catch (Exception ex)
        {
            App.Log("Erro ao desenhar emoji: " + ex.Message);
            falhou = true;
            return null;
        }
    }

    // Emoji da grade, em cache. Quem recebe nao pode liberar o Bitmap.
    public static Bitmap DaGrade(string simbolo)
    {
        Bitmap b;
        if (cache.TryGetValue(simbolo, out b)) return b;
        if (cache.Count >= MaxCache) LimparCache();
        b = Criar(simbolo, LadoGrade, FonteGrade);
        if (b != null) cache[simbolo] = b;
        return b;
    }

    static void LimparCache()
    {
        foreach (Bitmap b in cache.Values) b.Dispose();
        cache.Clear();
    }

    // Solta tudo quando a janela fecha
    public static void Liberar()
    {
        LimparCache();
        foreach (IntPtr f in new List<IntPtr>(formatos.Values)) { IntPtr x = f; Soltar(ref x); }
        formatos.Clear();
        Soltar(ref pincel);
        Soltar(ref alvo);
        Soltar(ref escrita);
        Soltar(ref fabrica);
        if (dib != IntPtr.Zero) { DeleteObject(dib); dib = IntPtr.Zero; }
        if (dc != IntPtr.Zero) { DeleteDC(dc); dc = IntPtr.Zero; }
        bits = IntPtr.Zero;
        ladoDib = 0;
        desenhar = null; limpar = null; iniciar = null; terminar = null; ligar = null;
    }
}


// ---------------------------------------------------------------------
// 6. NUCLEO: escuta a area de transferencia e o teclado
// ---------------------------------------------------------------------
class Nucleo : NativeWindow, IDisposable
{
    const int WM_HOTKEY          = 0x0312;
    const int WM_CLIPBOARDUPDATE = 0x031D;
    const int WM_ACAO            = 0x8001;   // mensagens proprias
    const int WM_GRAVOU          = 0x8002;

    public event EventHandler CopiaDetectada;
    public event Action<int> AcaoPedida;          // indice em Config.Atalhos
    public event Action<Atalho> TeclaGravada;     // usado na tela de configurar atalho
    public bool GanchoOk;
    public volatile bool Gravando;                // true = a proxima combinacao vai para TeclaGravada

    IntPtr gancho = IntPtr.Zero;
    IntPtr alvoMensagens;   // janela deste objeto, lida pela thread do gancho
    Nativo.HookProc proc;   // guardado para o coletor de lixo nao apagar
    int teclaEngolida;      // tecla escondida do Windows ate ser solta
    bool botaoMudoNoPlayer; // o botao do volume foi apertado e vai para o player (so a thread do gancho mexe)
    Thread threadGancho;
    uint idThreadGancho;

    public Nucleo()
    {
        CreateParams cp = new CreateParams();
        cp.Parent = new IntPtr(-3);   // janela invisivel, so recebe mensagens
        CreateHandle(cp);

        // Avisado pelo Windows a cada copia (sem ficar verificando)
        Nativo.AddClipboardFormatListener(Handle);

        RegistrarReservas();

        // Gancho de teclado: pega os atalhos antes do Windows e dos jogos.
        // Roda numa thread so dele porque TODA tecla do computador passa por
        // aqui: se o gancho dividisse a thread com a janela, gravar um PNG ou
        // abrir um dialogo deixaria o teclado inteiro travando.
        alvoMensagens = Handle;
#if !TESTE
        using (ManualResetEvent pronto = new ManualResetEvent(false))
        {
            threadGancho = new Thread(delegate() { LacoDoGancho(pronto); }, 128 * 1024);
            threadGancho.IsBackground = true;
            threadGancho.Priority = ThreadPriority.AboveNormal;
            threadGancho.Start();
            pronto.WaitOne(3000);
        }
#endif
    }

    void LacoDoGancho(ManualResetEvent pronto)
    {
        proc = Gancho;
        gancho = Nativo.SetWindowsHookEx(13, proc, Nativo.GetModuleHandle(null), 0);
        GanchoOk = gancho != IntPtr.Zero;
        idThreadGancho = Nativo.GetCurrentThreadId();
        pronto.Set();

        Nativo.MSG m;
        while (Nativo.GetMessage(out m, IntPtr.Zero, 0, 0) > 0) { }

        if (gancho != IntPtr.Zero) { Nativo.UnhookWindowsHookEx(gancho); gancho = IntPtr.Zero; }
    }

    // Reserva: registra os atalhos tambem do jeito normal do Windows
    public void RegistrarReservas()
    {
        for (int i = 0; i < Config.Atalhos.Length; i++)
        {
            Nativo.UnregisterHotKey(Handle, i + 1);
            Atalho a = Config.Atalhos[i];
            if (!a.Vazio) Nativo.RegisterHotKey(Handle, i + 1, (uint)(a.Mods | 0x4000), (uint)a.Vk);
        }
    }

    static bool Apertada(int vk) { return (Nativo.GetAsyncKeyState(vk) & 0x8000) != 0; }

    static bool EhModificador(int vk)
    {
        return vk == 0x10 || vk == 0x11 || vk == 0x12 || (vk >= 0xA0 && vk <= 0xA5) || vk == 0x5B || vk == 0x5C;
    }

    static int ModsAtuais()
    {
        int m = 0;
        if (Apertada(0x12)) m |= Atalho.Alt;
        if (Apertada(0x11)) m |= Atalho.Ctrl;
        if (Apertada(0x10)) m |= Atalho.Shift;
        if (Apertada(0x5B) || Apertada(0x5C)) m |= Atalho.Win;
        return m;
    }

    // Chamado a cada tecla. Fica o mais curto possivel.
    IntPtr Gancho(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int vk  = Marshal.ReadInt32(lParam);
            int msg = wParam.ToInt32();
            bool desce = msg == 0x0100 || msg == 0x0104;

            // 0xE8 e a tecla "vazia" que o proprio programa envia: nunca conta como atalho
            if (vk == 0xE8) return Nativo.CallNextHookEx(gancho, nCode, wParam, lParam);

            // Tecla de um atalho que ja disparou: esconde repeticao e o "soltar"
            if (vk == teclaEngolida)
            {
                if (!desce) teclaEngolida = 0;
                return new IntPtr(1);
            }

            // Teclas de midia (tocar/pausar, proxima, anterior, parar): para o
            // player enquanto ele toca; senao seguem para o Chrome e os outros
            if (desce && vk >= 0xB0 && vk <= 0xB3 && !Gravando && TeclasMidia.Pegar())
            {
                Nativo.PostMessage(alvoMensagens, WM_ACAO, new IntPtr(1000 + vk), IntPtr.Zero);
                teclaEngolida = vk;
                return new IntPtr(1);
            }

            // Botao de volume que gira (teclado MECHLANDS M75 e parecidos), v2.8:
            // com musica TOCANDO no player, girar muda o volume da musica, nao o
            // do Windows. Pausada, ou girando com Ctrl apertado, volta a ser o
            // volume normal do Windows (o jogo e o resto do PC).
            if (desce && (vk == 0xAE || vk == 0xAF) && !Gravando && TeclasMidia.Tocando && !Apertada(0x11))
            {
                Nativo.PostMessage(alvoMensagens, WM_ACAO, new IntPtr(1000 + vk), IntPtr.Zero);
                teclaEngolida = vk;
                return new IntPtr(1);
            }

            // Apertar o botao (0xAD, que o Windows trata como "mudo"): vale com o
            // player em uso, tocando ou pausado ha pouco, como as teclas de midia.
            // A janela decide pelo tempo: um clique pausa/continua, dois passam a
            // musica, segurar deixa a musica muda. Por isso o "soltar" tambem vai.
            if (vk == 0xAD)
            {
                if (desce && !botaoMudoNoPlayer && !Gravando && TeclasMidia.Pegar() && !Apertada(0x11))
                    botaoMudoNoPlayer = true;
                if (botaoMudoNoPlayer)
                {
                    Nativo.PostMessage(alvoMensagens, WM_ACAO, new IntPtr((desce ? 1000 : 2000) + 0xAD), IntPtr.Zero);
                    if (!desce) botaoMudoNoPlayer = false;
                    return new IntPtr(1);
                }
            }

            if (desce && !EhModificador(vk))
            {
                if (Gravando)
                {
                    int mods = ModsAtuais();
                    Nativo.PostMessage(alvoMensagens, WM_GRAVOU, new IntPtr(vk), new IntPtr(mods));
                    Engolir(vk, mods);
                    return new IntPtr(1);
                }

                Atalho[] lista = Config.Atalhos;
                int modsAgora = -1;
                for (int i = 0; i < lista.Length; i++)
                {
                    if (lista[i].Vk != vk) continue;
                    if (modsAgora < 0) modsAgora = ModsAtuais();
                    if (lista[i].Mods != modsAgora) continue;

                    Nativo.PostMessage(alvoMensagens, WM_ACAO, new IntPtr(i), IntPtr.Zero);
                    Engolir(vk, modsAgora);
                    return new IntPtr(1);
                }
            }
        }
        return Nativo.CallNextHookEx(gancho, nCode, wParam, lParam);
    }

    void Engolir(int vk, int mods)
    {
        teclaEngolida = vk;
        // Tecla "vazia": evita que soltar o Win abra o Iniciar
        // ou que soltar o Alt ative o menu do programa
        if ((mods & (Atalho.Win | Atalho.Alt)) != 0)
        {
            Nativo.keybd_event(0xE8, 0, 0, UIntPtr.Zero);
            Nativo.keybd_event(0xE8, 0, 2, UIntPtr.Zero);
        }
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case WM_CLIPBOARDUPDATE:
                if (CopiaDetectada != null) CopiaDetectada(this, EventArgs.Empty);
                break;
            case WM_HOTKEY:
                int id = m.WParam.ToInt32() - 1;
                if (!Gravando && AcaoPedida != null && id >= 0 && id < Config.Atalhos.Length) AcaoPedida(id);
                break;
            case WM_ACAO:
                if (AcaoPedida != null) AcaoPedida(m.WParam.ToInt32());
                break;
            case WM_GRAVOU:
                if (TeclaGravada != null) TeclaGravada(new Atalho(m.LParam.ToInt32(), m.WParam.ToInt32()));
                break;
        }
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (idThreadGancho != 0)
        {
            Nativo.PostThreadMessage(idThreadGancho, 0x0012, IntPtr.Zero, IntPtr.Zero);   // WM_QUIT
            threadGancho.Join(500);
            idThreadGancho = 0;
        }
        Nativo.RemoveClipboardFormatListener(Handle);
        for (int i = 0; i < Config.Atalhos.Length; i++) Nativo.UnregisterHotKey(Handle, i + 1);
        DestroyHandle();
    }
}


// ---------------------------------------------------------------------
// 6a. SOM DO PRINT
//
// O som de sistema do Windows depende do esquema de sons e do canal "Sons
// do sistema", que pode estar mudo ou baixo. Este e um clique de camera
// gerado aqui mesmo: toca no volume normal e nao precisa de arquivo.
// ---------------------------------------------------------------------
static class Som
{
    const uint Assincrono = 1, SemPadrao = 2, DaMemoria = 4;
    const int Amostras = 22050;
    static IntPtr wav;   // fica na memoria nao gerenciada: o toque continua depois da chamada

    public static byte[] GerarWav()
    {
        int total = Amostras * 16 / 100;   // 160 ms
        short[] sons = new short[total];
        Random ruido = new Random(7);
        for (int i = 0; i < total; i++)
        {
            double t = (double)i / Amostras;
            // Dois estalos: a cortina abrindo e fechando
            double a = t < 0.05 ? Math.Exp(-t * 180) : 0;
            double b = t >= 0.07 ? Math.Exp(-(t - 0.07) * 120) : 0;
            double v = (a + b * 0.8) * (0.65 * (ruido.NextDouble() * 2 - 1) + 0.35 * Math.Sin(2 * Math.PI * 1500 * t));
            sons[i] = (short)(Math.Max(-1, Math.Min(1, v)) * 26000);
        }

        using (MemoryStream ms = new MemoryStream(44 + total * 2))
        using (BinaryWriter w = new BinaryWriter(ms))
        {
            w.Write(Encoding.ASCII.GetBytes("RIFF"));
            w.Write(36 + total * 2);
            w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16);
            w.Write((short)1);          // PCM
            w.Write((short)1);          // mono
            w.Write(Amostras);
            w.Write(Amostras * 2);
            w.Write((short)2);
            w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data"));
            w.Write(total * 2);
            foreach (short a in sons) w.Write(a);
            w.Flush();
            return ms.ToArray();
        }
    }

    public static bool Tocar(uint extra = Assincrono)
    {
        try
        {
            if (wav == IntPtr.Zero)
            {
                byte[] b = GerarWav();
                wav = Marshal.AllocHGlobal(b.Length);
                Marshal.Copy(b, 0, wav, b.Length);
            }
            return Nativo.PlaySound(wav, IntPtr.Zero, extra | SemPadrao | DaMemoria);
        }
        catch (Exception ex)
        {
            App.Log("Erro ao tocar o som: " + ex.Message);
            return false;
        }
    }
}


// ---------------------------------------------------------------------
// 6b. PRINT (janela ativa ou tela inteira)
// ---------------------------------------------------------------------

static class Captura
{
    // Tira o print e devolve a imagem (quem chamou libera). A gravacao fica
    // para App.TirarPrint, fora da thread da janela.
    public static Bitmap Tirar(bool telaInteira)
    {
        // Le as coordenadas reais mesmo com zoom de tela (125%, 150%...)
        IntPtr dpiAntigo = IntPtr.Zero;
        try { dpiAntigo = Nativo.SetThreadDpiAwarenessContext(new IntPtr(-4)); } catch { }

        try
        {
            IntPtr h = Nativo.GetForegroundWindow();
            Rectangle area = Rectangle.Empty;
            bool janela = !telaInteira && JanelaValida(h, out area);
            if (!janela) area = MonitorDe(h);

            Bitmap bmp = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb);
            using (Graphics g = Graphics.FromImage(bmp))
                g.CopyFromScreen(area.Location, Point.Empty, area.Size, CopyPixelOperation.SourceCopy);

            // Alguns jogos aparecem pretos na copia de tela: tenta pela janela
            if (janela && QuasePreta(bmp)) TentarPrintWindow(h, area, bmp);
            return bmp;
        }
        finally
        {
            if (dpiAntigo != IntPtr.Zero)
                try { Nativo.SetThreadDpiAwarenessContext(dpiAntigo); } catch { }
        }
    }

    // Foto de todos os monitores, para o recorte. Devolve tambem onde ela fica,
    // em pixels reais. Se a janela da frente sair preta (alguns jogos), tenta
    // pela propria janela e coloca o resultado na foto.
    public static Bitmap TirarTudo(out Rectangle area)
    {
        IntPtr dpiAntigo = IntPtr.Zero;
        try { dpiAntigo = Nativo.SetThreadDpiAwarenessContext(new IntPtr(-4)); } catch { }

        try
        {
            area = SystemInformation.VirtualScreen;
            Bitmap bmp = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb);
            using (Graphics g = Graphics.FromImage(bmp))
                g.CopyFromScreen(area.Location, Point.Empty, area.Size, CopyPixelOperation.SourceCopy);

            IntPtr h = Nativo.GetForegroundWindow();
            Rectangle jan;
            if (JanelaValida(h, out jan))
            {
                Rectangle dentro = new Rectangle(jan.X - area.X, jan.Y - area.Y, jan.Width, jan.Height);
                using (Bitmap parte = new Bitmap(jan.Width, jan.Height, PixelFormat.Format32bppRgb))
                {
                    using (Graphics g = Graphics.FromImage(parte))
                        g.DrawImage(bmp, new Rectangle(0, 0, jan.Width, jan.Height), dentro, GraphicsUnit.Pixel);
                    if (QuasePreta(parte))
                    {
                        TentarPrintWindow(h, jan, parte);
                        using (Graphics g = Graphics.FromImage(bmp)) g.DrawImage(parte, dentro);
                    }
                }
            }
            return bmp;
        }
        finally
        {
            if (dpiAntigo != IntPtr.Zero)
                try { Nativo.SetThreadDpiAwarenessContext(dpiAntigo); } catch { }
        }
    }

    public static string CaminhoNovo()
    {
        Directory.CreateDirectory(Config.PastaPrints);
        string base_ = "captura-" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
        string arq = Path.Combine(Config.PastaPrints, base_ + ".png");
        for (int n = 2; File.Exists(arq); n++)
            arq = Path.Combine(Config.PastaPrints, base_ + "_" + n + ".png");
        return arq;
    }

    static bool JanelaValida(IntPtr h, out Rectangle area)
    {
        area = Rectangle.Empty;
        if (h == IntPtr.Zero) return false;

        StringBuilder sb = new StringBuilder(64);
        Nativo.GetClassName(h, sb, sb.Capacity);
        string c = sb.ToString();
        if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") return false;

        // Tamanho visivel (sem a sombra invisivel do Windows 10)
        Nativo.RECT r;
        if (Nativo.DwmGetWindowAttribute(h, 9, out r, Marshal.SizeOf(typeof(Nativo.RECT))) != 0)
            if (!Nativo.GetWindowRect(h, out r)) return false;

        area = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
        area.Intersect(SystemInformation.VirtualScreen);
        return area.Width > 1 && area.Height > 1;
    }

    static Rectangle MonitorDe(IntPtr h)
    {
        Screen s = h != IntPtr.Zero ? Screen.FromHandle(h) : Screen.FromPoint(System.Windows.Forms.Cursor.Position);
        return s.Bounds;
    }

    // Olha 400 pontos espalhados; se todos forem quase pretos, a copia falhou
    static bool QuasePreta(Bitmap b)
    {
        for (int y = 0; y < 20; y++)
            for (int x = 0; x < 20; x++)
            {
                Color c = b.GetPixel(b.Width * x / 20 + b.Width / 40, b.Height * y / 20 + b.Height / 40);
                if (c.R > 12 || c.G > 12 || c.B > 12) return false;
            }
        return true;
    }

    static void TentarPrintWindow(IntPtr h, Rectangle area, Bitmap destino)
    {
        Nativo.RECT w;
        if (!Nativo.GetWindowRect(h, out w)) return;
        int ww = w.Right - w.Left, wh = w.Bottom - w.Top;
        if (ww < 2 || wh < 2) return;

        using (Bitmap tudo = new Bitmap(ww, wh, PixelFormat.Format32bppRgb))
        {
            bool ok;
            using (Graphics g = Graphics.FromImage(tudo))
            {
                IntPtr hdc = g.GetHdc();
                ok = Nativo.PrintWindow(h, hdc, 2);   // 2 = inclui conteudo DirectX
                g.ReleaseHdc(hdc);
            }
            if (!ok || QuasePreta(tudo)) return;

            using (Graphics g = Graphics.FromImage(destino))
                g.DrawImage(tudo, new Rectangle(0, 0, area.Width, area.Height),
                    new Rectangle(area.Left - w.Left, area.Top - w.Top, area.Width, area.Height), GraphicsUnit.Pixel);
        }
    }
}

// Recorte de tela. A foto e tirada antes de esta janela existir: mesmo que um
// jogo em tela cheia perca o foco e minimize, o que se recorta e o quadro de
// quando o atalho foi apertado.
class TelaRecorte : Form
{
    readonly Bitmap foto, escura;
    readonly Point origemDica;
    bool selecionando;
    Point inicio;
    Rectangle selecao;

    public Bitmap Resultado;   // quem chamou libera; null = cancelou

    public TelaRecorte(Bitmap fotoDaTela, Rectangle area)
    {
        foto = fotoDaTela;
        escura = new Bitmap(foto.Width, foto.Height, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(escura))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(foto, new Rectangle(0, 0, foto.Width, foto.Height));
            g.CompositingMode = CompositingMode.SourceOver;
            using (Brush b = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
                g.FillRectangle(b, 0, 0, foto.Width, foto.Height);
        }

        Text = "Recortar a tela";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition   = FormStartPosition.Manual;
        ShowInTaskbar   = false;
        TopMost         = true;
        KeyPreview      = true;
        BackColor       = Color.Black;
        Cursor          = Cursors.Cross;
        Bounds          = area;

        // Canto do monitor principal, que pode nao ser o canto da area toda
        origemDica = new Point(area.X <= 0 && area.Right > 0 ? 24 - area.X : 24,
                               area.Y <= 0 && area.Bottom > 0 ? 24 - area.Y : 24);

        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);
    }

    // A janela nasce em pixels reais, como a foto. Sem isso, com zoom de tela
    // (125%, 150%...) o Windows esticaria a foto e o recorte sairia deslocado.
    public void Mostrar()
    {
        IntPtr dpiAntigo = IntPtr.Zero;
        try { dpiAntigo = Nativo.SetThreadDpiAwarenessContext(new IntPtr(-4)); } catch { }
        try { Show(); }
        finally
        {
            if (dpiAntigo != IntPtr.Zero)
                try { Nativo.SetThreadDpiAwarenessContext(dpiAntigo); } catch { }
        }
        Activate();
        Nativo.SetForegroundWindow(Handle);
    }

    Rectangle CaixaDoTamanho(Graphics g)
    {
        string t = Legenda;
        Size s = TextRenderer.MeasureText(t, Tema.Pequena);
        int x = selecao.Left;
        int y = selecao.Bottom + 6;
        if (y + s.Height + 8 > foto.Height) y = selecao.Bottom - s.Height - 14;
        if (x + s.Width + 12 > foto.Width) x = foto.Width - s.Width - 12;
        return new Rectangle(Math.Max(0, x), Math.Max(0, y), s.Width + 12, s.Height + 8);
    }

    string Legenda { get { return selecao.Width + " x " + selecao.Height; } }

    Rectangle AreaDePintura()
    {
        Rectangle r = selecao;
        using (Graphics g = CreateGraphics()) r = Rectangle.Union(r, CaixaDoTamanho(g));
        r.Inflate(3, 3);
        return r;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (solta || IsDisposed) return;
        Graphics g = e.Graphics;
        Rectangle c = e.ClipRectangle;
        g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImage(escura, c, c, GraphicsUnit.Pixel);

        if (selecao.Width > 0 && selecao.Height > 0)
        {
            g.DrawImage(foto, selecao, selecao, GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver;
            using (Pen p = new Pen(Tema.Destaque, 2))
                g.DrawRectangle(p, selecao.X - 1, selecao.Y - 1, selecao.Width + 1, selecao.Height + 1);

            Rectangle r = CaixaDoTamanho(g);
            g.FillRectangle(Tema.Pincel(Color.FromArgb(235, 20, 20, 26)), r);
            TextRenderer.DrawText(g, Legenda, Tema.Pequena, r, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        else
        {
            g.CompositingMode = CompositingMode.SourceOver;
            const string dica = "Arraste para recortar  •  Esc ou botão direito cancela";
            Size s = TextRenderer.MeasureText(dica, Tema.Normal);
            Rectangle r = new Rectangle(origemDica.X, origemDica.Y, s.Width + 24, s.Height + 14);
            g.FillRectangle(Tema.Pincel(Color.FromArgb(235, 20, 20, 26)), r);
            TextRenderer.DrawText(g, dica, Tema.Normal, r, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Right) { Close(); return; }
        if (e.Button != MouseButtons.Left) return;
        selecionando = true;
        inicio = e.Location;
        selecao = Rectangle.Empty;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!selecionando) return;
        Rectangle velha = AreaDePintura();
        int x = Math.Max(0, Math.Min(foto.Width, e.X)), y = Math.Max(0, Math.Min(foto.Height, e.Y));
        selecao = Rectangle.FromLTRB(Math.Min(inicio.X, x), Math.Min(inicio.Y, y), Math.Max(inicio.X, x), Math.Max(inicio.Y, y));
        Invalidate(Rectangle.Union(velha, AreaDePintura()));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!selecionando || e.Button != MouseButtons.Left) return;
        selecionando = false;

        // Clique sem arrastar nao recorta: continua esperando
        if (selecao.Width < 3 || selecao.Height < 3)
        {
            selecao = Rectangle.Empty;
            Invalidate();
            return;
        }

        Bitmap b = new Bitmap(selecao.Width, selecao.Height, PixelFormat.Format32bppRgb);
        using (Graphics g = Graphics.FromImage(b))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(foto, new Rectangle(0, 0, b.Width, b.Height), selecao, GraphicsUnit.Pixel);
        }
        Resultado = b;
        Close();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys k)
    {
        if (k == Keys.Escape) { Close(); return true; }
        return base.ProcessCmdKey(ref msg, k);
    }

    // A janela some primeiro: soltar a foto antes deixava um WM_PAINT atrasado
    // desenhar com ela ja solta ("Parametro invalido" no log, 09/11)
    bool solta;

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && !solta)
        {
            solta = true;
            foto.Dispose();
            escura.Dispose();
        }
    }
}

// ---------------------------------------------------------------------
// 7. CONTROLES VISUAIS
// ---------------------------------------------------------------------

// Cores do menu de botao direito (tema escuro)
class CoresMenu : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground { get { return Tema.Painel; } }
    public override Color ImageMarginGradientBegin    { get { return Tema.Painel; } }
    public override Color ImageMarginGradientMiddle   { get { return Tema.Painel; } }
    public override Color ImageMarginGradientEnd      { get { return Tema.Painel; } }
    public override Color MenuItemSelected            { get { return Tema.Selecao; } }
    public override Color MenuItemBorder              { get { return Tema.Selecao; } }
    public override Color MenuBorder                  { get { return Tema.Borda; } }
    public override Color SeparatorDark               { get { return Tema.Borda; } }
    public override Color SeparatorLight              { get { return Tema.Painel; } }
    public override Color CheckBackground             { get { return Tema.Selecao; } }
    public override Color CheckSelectedBackground     { get { return Tema.Selecao; } }
    public override Color CheckPressedBackground      { get { return Tema.Selecao; } }

    public static ContextMenuStrip NovoMenu()
    {
        ContextMenuStrip m = new ContextMenuStrip();
        m.Renderer  = new ToolStripProfessionalRenderer(new CoresMenu());
        m.BackColor = Tema.Painel;
        m.ForeColor = Tema.Texto;
        m.Font      = Tema.Normal;
        return m;
    }
}

// Dados de um cartao da lista
class Cartao
{
    public string Titulo, Info, Icone;
    public Font   FonteIcone;
    public Bitmap Mini;
}

// Lista de cartoes (usada no Historico e nos Salvos)
class ListaCartoes : ListBox
{
    public Action<int, Cartao> Preencher;
    readonly Cartao cartao = new Cartao();

    public ListaCartoes()
    {
        DrawMode       = DrawMode.OwnerDrawFixed;
        ItemHeight     = 60;
        IntegralHeight = false;
        BorderStyle    = BorderStyle.None;
        Dock           = DockStyle.Fill;
        BackColor      = Tema.Painel;
        ForeColor      = Tema.Texto;
    }

    public void Definir(int total)
    {
        BeginUpdate();
        Items.Clear();
        object[] v = new object[total];
        for (int i = 0; i < total; i++) v[i] = "";
        Items.AddRange(v);
        EndUpdate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Nativo.TemaEscuro(Handle);
    }

    // Botao direito tambem seleciona o item
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right)
        {
            int i = IndexFromPoint(e.Location);
            if (i >= 0) SelectedIndex = i;
        }
        base.OnMouseDown(e);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count || Preencher == null) return;
        Cartao c = cartao;
        c.Titulo = ""; c.Info = ""; c.Icone = null; c.FonteIcone = null; c.Mini = null;
        Preencher(e.Index, c);

        Graphics g = e.Graphics;
        Rectangle r = e.Bounds;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        bool selecionado = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        g.FillRectangle(Tema.Pincel(selecionado ? Tema.Selecao : Tema.Painel), r);
        if (selecionado) g.FillRectangle(Tema.Pincel(Tema.Destaque), r.X, r.Y + 12, 3, r.Height - 24);

        // Miniatura ou icone
        Rectangle caixa = new Rectangle(r.X + 14, r.Y + 8, 56, 44);
        using (GraphicsPath forma = Tema.Arredondado(caixa, 6))
        {
            g.FillPath(Tema.Pincel(Tema.Campo), forma);
            if (c.Mini != null)
            {
                g.SetClip(forma);
                g.DrawImage(c.Mini, caixa);
                g.ResetClip();
            }
            else if (c.Icone != null)
            {
                TextRenderer.DrawText(g, c.Icone, c.FonteIcone ?? Tema.Icone, caixa, Tema.Destaque, Tema.Centro);
            }
        }

        int x = caixa.Right + 12;
        int largura = r.Right - x - 12;
        TextRenderer.DrawText(g, c.Titulo, Tema.Normal, new Rectangle(x, r.Y + 9, largura, 22), Tema.Texto, Tema.Linha);
        TextRenderer.DrawText(g, c.Info, Tema.Pequena, new Rectangle(x, r.Y + 31, largura, 18), Tema.Suave, Tema.Linha);
        g.FillRectangle(Tema.Pincel(Tema.Fundo), r.X + 14, r.Bottom - 1, r.Width - 28, 1);
    }
}

// Grade de emotes: desenha so o que esta visivel
class GradeEmotes : Control
{
    public const int Celula = 46;
    const int Margem = 8;

    List<Emote> itens = new List<Emote>();
    int selecionado = -1, sobre = -1, rolagem;
    readonly VScrollBar barra;

    public event Action<Emote> Escolhido;
    public event Action<Emote> Destacado;

    public GradeEmotes()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Tema.Painel;
        barra = new VScrollBar();
        barra.Dock = DockStyle.Right;
        barra.Scroll += delegate { rolagem = barra.Value; Invalidate(); };
        Controls.Add(barra);
    }

    public Emote Atual
    {
        get { return selecionado >= 0 && selecionado < itens.Count ? itens[selecionado] : null; }
    }

    int Colunas { get { return Math.Max(1, (ClientSize.Width - barra.Width - Margem * 2) / Celula); } }

    int RolagemMax
    {
        get
        {
            int c = Colunas;
            int total = ((itens.Count + c - 1) / c) * Celula + Margem * 2;
            return Math.Max(0, total - ClientSize.Height);
        }
    }

    public void Definir(List<Emote> lista)
    {
        itens = lista;
        selecionado = lista.Count > 0 ? 0 : -1;
        sobre = -1;
        rolagem = 0;
        AjustarBarra();
        Invalidate();
        if (Destacado != null) Destacado(Atual);
    }

    void AjustarBarra()
    {
        int max = RolagemMax;
        rolagem = Math.Max(0, Math.Min(rolagem, max));
        int pagina = Math.Max(1, ClientSize.Height);
        barra.Minimum = 0;
        barra.Maximum = max + pagina - 1;   // primeiro o maximo, depois o tamanho da pagina
        barra.LargeChange = pagina;
        barra.SmallChange = Celula;
        barra.Value = rolagem;
        barra.Visible = max > 0;
    }

    void Rolar(int y)
    {
        rolagem = Math.Max(0, Math.Min(RolagemMax, y));
        barra.Value = rolagem;
        Invalidate();
    }

    Rectangle Ret(int i)
    {
        int c = Colunas;
        return new Rectangle(Margem + (i % c) * Celula, Margem + (i / c) * Celula - rolagem, Celula, Celula);
    }

    int Indice(Point p)
    {
        int x = p.X - Margem, y = p.Y + rolagem - Margem;
        if (x < 0 || y < 0) return -1;
        int col = x / Celula, lin = y / Celula;
        if (col >= Colunas) return -1;
        int i = lin * Colunas + col;
        return i < itens.Count ? i : -1;
    }

    public void Mover(int dx, int dy)
    {
        if (itens.Count == 0) return;
        int i = selecionado < 0 ? 0 : selecionado + dx + dy * Colunas;
        i = Math.Max(0, Math.Min(itens.Count - 1, i));
        selecionado = i;

        Rectangle r = Ret(i);
        if (r.Top < Margem) Rolar(rolagem + r.Top - Margem);
        else if (r.Bottom > ClientSize.Height - Margem) Rolar(rolagem + r.Bottom - ClientSize.Height + Margem);
        Invalidate();
        if (Destacado != null) Destacado(Atual);
    }

    public void EscolherAtual()
    {
        if (Atual != null && Escolhido != null) Escolhido(Atual);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Nativo.TemaEscuro(barra.Handle);
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); AjustarBarra(); }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        Rolar(rolagem - e.Delta / 120 * Celula * 2);
        base.OnMouseWheel(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int i = Indice(e.Location);
        if (i != sobre)
        {
            // Redesenha so as duas celulas que mudaram
            if (sobre >= 0) Invalidate(Ret(sobre));
            if (i >= 0) Invalidate(Ret(i));
            sobre = i;
            if (Destacado != null) Destacado(i >= 0 ? itens[i] : Atual);
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        sobre = -1;
        Invalidate();
        if (Destacado != null) Destacado(Atual);
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        int i = Indice(e.Location);
        if (i < 0) return;
        selecionado = i;
        Invalidate();
        if (Escolhido != null) Escolhido(itens[i]);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;   // 1 para 1: sem custo de filtro
        g.PixelOffsetMode = PixelOffsetMode.Half;
        int c = Colunas;
        int primeira = Math.Max(0, (rolagem - Margem) / Celula) * c;
        int ultima = Math.Min(itens.Count - 1, ((rolagem + ClientSize.Height) / Celula + 1) * c);

        for (int i = primeira; i <= ultima; i++)
        {
            Rectangle r = Ret(i);
            if (!r.IntersectsWith(e.ClipRectangle)) continue;
            if (i == selecionado || i == sobre)
            {
                using (GraphicsPath p = Tema.Arredondado(Rectangle.Inflate(r, -2, -2), 6))
                    g.FillPath(Tema.Pincel(i == selecionado ? Tema.Selecao : Tema.Campo), p);
            }
            Bitmap b = EmojiCor.DaGrade(itens[i].Simbolo);
            if (b != null)
                g.DrawImage(b, new Rectangle(r.X + (r.Width - b.Width) / 2, r.Y + (r.Height - b.Height) / 2, b.Width, b.Height));
            else
                TextRenderer.DrawText(g, itens[i].Simbolo, Tema.Emote, r, Tema.Texto, Tema.Centro);
        }
    }
}

// Aba do topo da janela
class BotaoAba : Control
{
    bool ativa, sobre;

    public bool Ativa { get { return ativa; } set { ativa = value; Invalidate(); } }

    public BotaoAba(string texto)
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        Text = texto;
        Font = Tema.Aba;
        BackColor = Tema.Fundo;
        Cursor = Cursors.Hand;
        Size = new Size(TextRenderer.MeasureText(texto, Tema.Aba).Width + 28, 54);
    }

    protected override void OnMouseEnter(EventArgs e) { sobre = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { sobre = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(0, 0, Width, Height - 4),
            ativa || sobre ? Tema.Texto : Tema.Suave, Tema.Centro);
        if (ativa) e.Graphics.FillRectangle(Tema.Pincel(Tema.Destaque), 14, Height - 10, Width - 28, 3);
    }
}

// Botao liga/desliga
class Interruptor : Control
{
    bool marcado;
    public event EventHandler Mudou;

    public bool Marcado { get { return marcado; } set { marcado = value; Invalidate(); } }

    public Interruptor()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        Size = new Size(46, 26);
        BackColor = Tema.Painel;
        Cursor = Cursors.Hand;
    }

    protected override void OnClick(EventArgs e)
    {
        Marcado = !Marcado;
        if (Mudou != null) Mudou(this, EventArgs.Empty);
        base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath p = Tema.Arredondado(new Rectangle(1, 2, 42, 21), 10))
            g.FillPath(Tema.Pincel(marcado ? Tema.Destaque : Tema.Campo), p);
        g.FillEllipse(Brushes.White, marcado ? 25 : 5, 6, 14, 14);
    }
}


// ---------------------------------------------------------------------
// 8. JANELA PRINCIPAL (abas)
// ---------------------------------------------------------------------
class Janela : Form
{
    public const int PgHistorico = 0, PgSalvos = 1, PgEmotes = 2, PgConfig = 3, PgOtimizacao = 4;

    public object Resultado;     // Item do historico ou texto (salvo / emote) escolhido
    public int Pagina { get { return pagina; } }

    readonly Nucleo nucleo;
    int pagina = -1;
    bool fechando;

    // Topo e partes comuns
    BotaoAba[] abas;
    Label botaoAcao, botaoConfig, rodape;
    Panel barraBusca;
    TextBox busca;
    Panel[] paginas;
    Panel conteudo;
    ToolTip dicas;
    Timer esperaBusca;           // so filtra quando a digitacao da uma pausa
    bool buscaSilenciosa;        // limpando a busca por codigo: nao agenda filtro
    bool dialogoAberto;          // janela de "Salvar como" aberta: nao fecha ao perder o foco

    // Historico
    ListaCartoes listaHist;
    Label vazioHist, infoHist;
    TextBox previaTexto;
    PictureBox previaImagem;
    Label botaoSalvarImagem, botaoEditarImagem;
    readonly List<Item> visHist = new List<Item>();
    bool confirmarLimpar;

    // Salvos
    ListaCartoes listaSalvos;
    PictureBox previaSalvo;
    Label botaoTirarImagem;
    Bitmap imagemNova;           // imagem escolhida na edicao, ainda nao salva
    bool imagemTirada;
    Label vazioSalvos, infoSalvos;
    TextBox editor;
    Panel barraEdicao;
    readonly List<Salvo> visSalvos = new List<Salvo>();
    bool editando;
    Salvo emEdicao;   // null durante a edicao = texto novo

    // Emotes
    GradeEmotes grade;
    Label[] botoesCat;
    Label statusIcone, statusNome;
    int categoria = Emotes.Recentes;

    // Configuracoes
    Label[] caixasAtalho;
    Label msgConfig;
    Interruptor optColar, optSom, optIniciar;
    Label[] botoesPrazo;
    int gravando = -1;

    // Sombra em volta da janela
    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ClassStyle |= 0x20000;
            return cp;
        }
    }

    // soOtimizacao (v2.4.2, pedido do dono): a otimizacao saiu do Win + V e
    // virou janela propria no Win + X — mesma Janela, so com essa pagina
    readonly bool soOtimizacao;
    int[] destinosAbas;

    public Janela(Nucleo n, int paginaInicial, bool soOtimizacao = false)
    {
        nucleo = n;
        nucleo.TeclaGravada += TeclaGravada;
        this.soOtimizacao = soOtimizacao;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition   = FormStartPosition.Manual;
        Size            = soOtimizacao
            ? new Size(920, Math.Min(860, Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea.Height - 60))
            : new Size(920, 580);
        BackColor       = Tema.Borda;
        Padding         = new Padding(1);
        TopMost         = true;
        ShowInTaskbar   = false;
        Text            = Config.Nome;

        Rectangle tela = Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea;
        Location = new Point(tela.X + (tela.Width - Width) / 2, tela.Y + (tela.Height - Height) / 2);

        dicas = new ToolTip();

        Panel raiz = NovoPainel(DockStyle.Fill, Tema.Fundo);

        // ---- Cabecalho: abas, botao de acao, engrenagem e fechar ----
        Panel cabecalho = NovoPainel(DockStyle.Top, Tema.Fundo);
        cabecalho.Height = 54;

        string[] nomes = soOtimizacao ? new[] { "Otimiza\u00e7\u00e3o" } : new[] { "Hist\u00f3rico", "Salvos", "Emotes" };
        int[] destinos = soOtimizacao ? new[] { PgOtimizacao } : new[] { PgHistorico, PgSalvos, PgEmotes };
        destinosAbas = destinos;
        abas = new BotaoAba[nomes.Length];
        int x = 8;
        for (int i = 0; i < nomes.Length; i++)
        {
            BotaoAba a = new BotaoAba(nomes[i]);
            a.Location = new Point(x, 0);
            x += a.Width;
            int pg = destinos[i];
            a.MouseDown += delegate { MostrarPagina(pg); };
            abas[i] = a;
        }

        Label botaoFechar = NovoBotao("r", Tema.Simbolo, 50);
        botaoFechar.MouseEnter += delegate { botaoFechar.BackColor = Tema.Fechar; botaoFechar.ForeColor = Color.White; };
        botaoFechar.MouseLeave += delegate { botaoFechar.BackColor = Tema.Fundo; botaoFechar.ForeColor = Tema.Suave; };
        botaoFechar.MouseDown  += delegate { Fechar(); };
        dicas.SetToolTip(botaoFechar, "Fechar (Esc)");

        botaoConfig = NovoBotao("\u2699", Tema.Engrenagem, 48);
        botaoConfig.MouseEnter += delegate { botaoConfig.BackColor = Tema.Campo; };
        botaoConfig.MouseLeave += delegate { botaoConfig.BackColor = Tema.Fundo; };
        botaoConfig.MouseDown  += delegate { MostrarPagina(pagina == PgConfig ? PgHistorico : PgConfig); };
        dicas.SetToolTip(botaoConfig, "Configura\u00e7\u00f5es");

        botaoAcao = NovoBotao("", Tema.Pequena, 190);
        botaoAcao.MouseEnter += delegate { if (!confirmarLimpar) botaoAcao.ForeColor = Tema.Texto; };
        botaoAcao.MouseLeave += delegate { ResetarLimpar(); };
        botaoAcao.MouseDown  += delegate(object s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (pagina == PgSalvos) ComecarEdicao(null);
            else if (pagina == PgHistorico) CliqueLimpar();
        };

        MouseEventHandler arrastar = delegate(object s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            Nativo.ReleaseCapture();
            Nativo.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
        };
        cabecalho.MouseDown += arrastar;

        cabecalho.Controls.AddRange(abas);
        cabecalho.Controls.AddRange(new Control[] { botaoAcao, botaoConfig, botaoFechar });
        if (soOtimizacao) botaoConfig.Visible = false;   // a engrenagem e do Win + V

        // ---- Busca ----
        barraBusca = NovoPainel(DockStyle.Top, Tema.Fundo);
        barraBusca.Height = 50;
        barraBusca.Padding = new Padding(16, 2, 16, 12);
        Panel caixaBusca = NovoPainel(DockStyle.Fill, Tema.Campo);
        caixaBusca.Padding = new Padding(12, 9, 12, 0);
        busca = new TextBox();
        busca.BorderStyle = BorderStyle.None;
        busca.Dock = DockStyle.Fill;
        busca.BackColor = Tema.Campo;
        busca.ForeColor = Tema.Texto;
        busca.Font = Tema.Normal;
        esperaBusca = new Timer();
        esperaBusca.Interval = 120;
        esperaBusca.Tick += delegate { esperaBusca.Stop(); Filtrar(); };
        busca.TextChanged += delegate
        {
            if (buscaSilenciosa) return;
            esperaBusca.Stop();
            esperaBusca.Start();
        };
        caixaBusca.Controls.Add(busca);
        barraBusca.Controls.Add(caixaBusca);

        // ---- Rodape ----
        rodape = NovoRotulo("", Tema.Pequena, Tema.Suave, Tema.Fundo);
        rodape.Dock = DockStyle.Bottom;
        rodape.Height = 36;
        rodape.TextAlign = ContentAlignment.MiddleLeft;
        rodape.Padding = new Padding(14, 0, 0, 0);

        // ---- Paginas ----
        // Cada pagina so e montada na primeira vez que abre
        conteudo = NovoPainel(DockStyle.Fill, Tema.Fundo);
        conteudo.Padding = new Padding(16, 0, 16, 0);
        paginas = new Panel[5];

        // A ordem importa: o ultimo adicionado fica na borda de fora
        raiz.Controls.AddRange(new Control[] { conteudo, rodape, barraBusca, cabecalho });
        Controls.Add(raiz);

        MostrarPagina(paginaInicial);
    }

    // =================================================================
    // Utilidades de construcao
    // =================================================================
    static Panel NovoPainel(DockStyle dock, Color fundo)
    {
        Panel p = new Panel();
        p.Dock = dock;
        p.BackColor = fundo;
        return p;
    }

    static Label NovoRotulo(string texto, Font fonte, Color cor, Color fundo)
    {
        Label l = new Label();
        l.Text = texto;
        l.Font = fonte;
        l.ForeColor = cor;
        l.BackColor = fundo;
        l.UseMnemonic = false;
        return l;
    }

    static Label NovoBotao(string texto, Font fonte, int largura)
    {
        Label l = NovoRotulo(texto, fonte, Tema.Suave, Tema.Fundo);
        l.Dock = DockStyle.Right;
        l.Width = largura;
        l.TextAlign = ContentAlignment.MiddleCenter;
        l.Cursor = Cursors.Hand;
        return l;
    }

    // Botao retangular dentro das paginas
    static Label BotaoCheio(string texto, Color fundo, Color fundoSob)
    {
        Label l = NovoRotulo(texto, Tema.Negrito, Tema.Texto, fundo);
        l.TextAlign = ContentAlignment.MiddleCenter;
        l.Cursor = Cursors.Hand;
        l.MouseEnter += delegate { if (l.BackColor == fundo) l.BackColor = fundoSob; };
        l.MouseLeave += delegate { if (l.BackColor == fundoSob) l.BackColor = fundo; };
        return l;
    }

    static Label Posicionar(Label l, int x, int y, int w, int h)
    {
        l.Location = new Point(x, y);
        l.Size = new Size(w, h);
        if (l.TextAlign == ContentAlignment.TopLeft) l.TextAlign = ContentAlignment.MiddleLeft;
        return l;
    }

    TextBox NovoTextoPrevia()
    {
        TextBox t = new TextBox();
        t.Multiline = true;
        t.ReadOnly = true;
        t.WordWrap = true;
        t.ScrollBars = ScrollBars.Vertical;
        t.BorderStyle = BorderStyle.None;
        t.Dock = DockStyle.Fill;
        t.BackColor = Tema.Painel;
        t.ForeColor = Tema.Texto;
        t.Font = Tema.Mono;
        t.HandleCreated += delegate { Nativo.TemaEscuro(t.Handle); };
        return t;
    }

    static string Quebras(string t)
    {
        if (t.Length > 200000) t = t.Substring(0, 200000) + "\n...";
        StringBuilder sb = new StringBuilder(t.Length + 64);
        char antes = '\0';
        foreach (char c in t)
        {
            if (c == '\n' && antes != '\r') sb.Append('\r');
            sb.Append(c);
            antes = c;
        }
        return sb.ToString();
    }

    void LimparBusca()
    {
        esperaBusca.Stop();
        buscaSilenciosa = true;
        busca.Text = "";
        buscaSilenciosa = false;
    }

    // Digitar com a lista em foco vai para a busca
    void RedirecionarDigitacao(object s, KeyPressEventArgs e)
    {
        if (char.IsControl(e.KeyChar)) return;
        busca.Focus();
        busca.SelectedText = e.KeyChar.ToString();
        e.Handled = true;
    }

    // =================================================================
    // Navegacao entre paginas
    // =================================================================
    public void MostrarPagina(int p)
    {
        if (p == pagina) return;
        if (editando) SalvarEdicao();
        PararGravacao();
        ResetarLimpar();

        if (paginas[p] == null)
        {
            paginas[p] = p == PgHistorico ? CriarHistorico() : p == PgSalvos ? CriarSalvos() :
                         p == PgEmotes ? CriarEmotes() : p == PgOtimizacao ? CriarOtimizacao() : CriarConfig();
            paginas[p].Visible = false;
            conteudo.Controls.Add(paginas[p]);
        }

        pagina = p;
        for (int i = 0; i < paginas.Length; i++) if (paginas[i] != null) paginas[i].Visible = i == p;
        for (int i = 0; i < abas.Length; i++) abas[i].Ativa = destinosAbas[i] == p;
        botaoConfig.ForeColor = p == PgConfig ? Tema.Destaque : Tema.Suave;
        barraBusca.Visible = p != PgConfig && p != PgOtimizacao;
        botaoAcao.Visible = p == PgHistorico || p == PgSalvos;
        botaoAcao.Text = p == PgSalvos ? "+  Novo salvo" : "Limpar tudo";

        switch (p)
        {
            case PgHistorico:
                rodape.Text = "Clique  ver" + Tema.Ponto + "Duplo clique ou Enter  " + AcaoDeUsar() + Tema.Ponto +
                              "Bot\u00e3o direito  mais op\u00e7\u00f5es" + Tema.Ponto + "Ctrl+E  editar imagem" +
                              Tema.Ponto + "Shift+Del  apagar" + Tema.Ponto + "Esc  fechar";
                break;
            case PgSalvos:
                rodape.Text = "Clique  ver" + Tema.Ponto + "Duplo clique ou Enter  " + AcaoDeUsar() + Tema.Ponto +
                              "Bot\u00e3o direito  editar ou apagar" + Tema.Ponto + "Ctrl+S  salvar a edi\u00e7\u00e3o";
                break;
            case PgEmotes:
                rodape.Text = "Clique ou Enter  copiar" + Tema.Ponto + "Setas  navegar" + Tema.Ponto + "Digite para buscar";
                break;
            case PgOtimizacao:
                rodape.Text = "Esta janela: " + Config.Atalhos[Config.AbrirOtimizacao] + Tema.Ponto + "Modo jogo: " + Config.Atalhos[Config.ModoJogo] + Tema.Ponto + "Tamb\u00e9m no bot\u00e3o direito da \u00e1rea de trabalho" + Tema.Ponto + "\ud83d\udee1 pede administrador";
                break;
            default:
                rodape.Text = "As mudan\u00e7as s\u00e3o salvas na hora";
                AtualizarConfig();
                break;
        }

        LimparBusca();
        Filtrar();
        AtualizarDicaBusca();
        if (IsHandleCreated && p != PgConfig && p != PgOtimizacao) busca.Focus();
    }

    static string AcaoDeUsar() { return Config.ColarAuto ? "colar" : "copiar"; }

    void AtualizarDicaBusca()
    {
        if (!busca.IsHandleCreated) return;
        string dica = pagina == PgSalvos ? "Buscar nos textos salvos..." :
                      pagina == PgEmotes ? "Buscar emotes (ex.: cora\u00e7\u00e3o, risada, fogo)..." :
                                           "Buscar no hist\u00f3rico...";
        Nativo.SendMessageTexto(busca.Handle, 0x1501, new IntPtr(1), dica);
    }

    void Filtrar()
    {
        if (pagina == PgHistorico) RecarregarHistorico();
        else if (pagina == PgSalvos) RecarregarSalvos();
        else if (pagina == PgEmotes) RecarregarEmotes();
    }

    // Chamado pelo programa quando algo novo e copiado
    public void Recarregar()
    {
        if (pagina == PgHistorico) RecarregarHistorico();
    }

    public void Fechar()
    {
        if (fechando) return;
        fechando = true;
        BeginInvoke(new MethodInvoker(Close));
    }

    void Escolher(object resultado)
    {
        Resultado = resultado;
        Fechar();
    }

    // =================================================================
    // Pagina: HISTORICO
    // =================================================================
    Panel CriarHistorico()
    {
        Panel pg = NovoPainel(DockStyle.Fill, Tema.Fundo);

        Panel esquerda = NovoPainel(DockStyle.Left, Tema.Painel);
        esquerda.Width = 370;
        listaHist = new ListaCartoes();
        listaHist.Preencher = delegate(int i, Cartao c)
        {
            Item it = visHist[i];
            c.Titulo = it.Titulo;
            c.Info   = Tema.Hora(it.Hora) + Tema.Ponto + it.Info;
            c.Mini   = it.Mini;
            c.Icone  = it.Imagem ? null : "Aa";
        };
        listaHist.SelectedIndexChanged += delegate { PreviaHistorico(); };
        // Um clique so seleciona e mostra a previa; dois cliques usam o item
        listaHist.MouseDoubleClick += delegate(object s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            int i = listaHist.IndexFromPoint(e.Location);
            if (i >= 0 && i < visHist.Count) Escolher(visHist[i]);
        };
        listaHist.KeyPress += RedirecionarDigitacao;
        listaHist.ContextMenuStrip = MenuHistorico();

        vazioHist = NovoRotulo("", Tema.Normal, Tema.Suave, Tema.Painel);
        vazioHist.Dock = DockStyle.Fill;
        vazioHist.TextAlign = ContentAlignment.MiddleCenter;
        esquerda.Controls.AddRange(new Control[] { listaHist, vazioHist });

        Panel espaco = NovoPainel(DockStyle.Left, Tema.Fundo);
        espaco.Width = 12;

        Panel direita = NovoPainel(DockStyle.Fill, Tema.Painel);
        direita.Padding = new Padding(16, 10, 10, 12);
        infoHist = NovoRotulo("", Tema.Pequena, Tema.Suave, Tema.Painel);
        infoHist.Dock = DockStyle.Top;
        infoHist.Height = 30;
        infoHist.TextAlign = ContentAlignment.MiddleLeft;

        botaoSalvarImagem = BotaoCheio("Salvar como...", Tema.Campo, Tema.CampoSob);
        botaoSalvarImagem.Font = Tema.Pequena;
        botaoSalvarImagem.Dock = DockStyle.Right;
        botaoSalvarImagem.Width = 110;
        botaoSalvarImagem.Visible = false;
        botaoSalvarImagem.MouseClick += delegate(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) SalvarImagemComo();
        };
        dicas.SetToolTip(botaoSalvarImagem, "Salvar esta imagem como arquivo no computador (Ctrl+S)");
        infoHist.Controls.Add(botaoSalvarImagem);

        botaoEditarImagem = BotaoCheio("Editar", Tema.Destaque, Color.FromArgb(156, 116, 250));
        botaoEditarImagem.Font = Tema.Pequena;
        botaoEditarImagem.Dock = DockStyle.Right;
        botaoEditarImagem.Width = 76;
        botaoEditarImagem.Visible = false;
        botaoEditarImagem.MouseClick += delegate(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) EditarImagem();
        };
        dicas.SetToolTip(botaoEditarImagem, "Abrir em tela cheia para rabiscar, borrar, apagar ou colocar outra imagem por cima (Ctrl+E)");
        infoHist.Controls.Add(botaoEditarImagem);

        previaTexto = NovoTextoPrevia();
        previaImagem = new PictureBox();
        previaImagem.Dock = DockStyle.Fill;
        previaImagem.SizeMode = PictureBoxSizeMode.Zoom;
        previaImagem.BackColor = Tema.Painel;
        previaImagem.Visible = false;
        previaImagem.Cursor = Cursors.Hand;
        previaImagem.MouseDoubleClick += delegate(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) EditarImagem();
        };
        dicas.SetToolTip(previaImagem, "Dois cliques para editar em tela cheia");
        direita.Controls.AddRange(new Control[] { previaTexto, previaImagem, infoHist });

        pg.Controls.AddRange(new Control[] { direita, espaco, esquerda });
        return pg;
    }

    ContextMenuStrip MenuHistorico()
    {
        ContextMenuStrip m = CoresMenu.NovoMenu();
        ToolStripMenuItem copiar = new ToolStripMenuItem("Copiar");
        ToolStripMenuItem salvar = new ToolStripMenuItem("Salvar na aba Salvos");
        ToolStripMenuItem salvarArquivo = new ToolStripMenuItem("Salvar imagem como...");
        ToolStripMenuItem editar = new ToolStripMenuItem("Editar imagem");
        ToolStripMenuItem apagar = new ToolStripMenuItem("Apagar");
        salvarArquivo.Click += delegate { SalvarImagemComo(); };
        editar.Click += delegate { EditarImagem(); };
        copiar.Click += delegate { Item it = ItemHistAtual(); if (it != null) Escolher(it); };
        salvar.Click += delegate
        {
            Item it = ItemHistAtual();
            if (it == null) return;
            try
            {
                if (!it.Imagem) Salvos.Adicionar(it.Texto);
                else using (Bitmap img = Historico.LerImagem(it.Caminho)) Salvos.Adicionar("", img);
                infoHist.Text = it.Imagem ? "\u2713  Salva. Edite na aba Salvos para colocar o texto"
                                          : "\u2713  Salvo na aba Salvos";
            }
            catch (Exception ex)
            {
                App.Log("Erro ao salvar item: " + ex.Message);
                infoHist.Text = "N\u00e3o consegui salvar.";
            }
        };
        apagar.Click += delegate { ApagarHistorico(); };
        m.Items.AddRange(new ToolStripItem[] { copiar, editar, salvar, salvarArquivo, new ToolStripSeparator(), apagar });
        m.Opening += delegate(object s, System.ComponentModel.CancelEventArgs e)
        {
            Item it = ItemHistAtual();
            if (it == null) { e.Cancel = true; return; }
            salvarArquivo.Visible = it.Imagem;
            editar.Visible = it.Imagem;
        };
        return m;
    }

    // A imagem e lida antes de fechar: se o arquivo sumiu, o aviso ainda aparece
    void EditarImagem()
    {
        Item it = ItemHistAtual();
        if (it == null || !it.Imagem) return;
        Bitmap img;
        try { img = Historico.LerImagem(it.Caminho); }
        catch (Exception ex)
        {
            App.Log("Erro ao abrir no editor: " + ex.Message);
            infoHist.Text = "N\u00e3o consegui abrir esta imagem.";
            return;
        }
        Fechar();
        App.Editar(img);
    }

    // Abre "Salvar como" para a imagem selecionada no historico
    void SalvarImagemComo()
    {
        Item it = ItemHistAtual();
        if (it == null || !it.Imagem) return;

        dialogoAberto = true;
        try
        {
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Title = "Salvar imagem como";
                d.Filter = "Imagem PNG (*.png)|*.png|Imagem JPG (*.jpg)|*.jpg|Bitmap (*.bmp)|*.bmp";
                d.FileName = "imagem-" + it.Hora.ToString("yyyy-MM-dd_HH-mm-ss") + ".png";
                d.DefaultExt = "png";
                d.AddExtension = true;
                d.OverwritePrompt = true;
                d.RestoreDirectory = true;
                if (Directory.Exists(Config.PastaPrints)) d.InitialDirectory = Config.PastaPrints;
                if (d.ShowDialog(this) != DialogResult.OK) return;

                try
                {
                    Historico.SalvarComo(it, d.FileName);
                    infoHist.Text = "\u2713  Salvo em " + d.FileName;
                }
                catch (Exception ex)
                {
                    App.Log("Erro ao salvar imagem: " + ex.Message);
                    infoHist.Text = "N\u00e3o consegui salvar: " + ex.Message;
                }
            }
        }
        finally
        {
            dialogoAberto = false;
            Activate();
            busca.Focus();
            App.Aparar();
        }
    }

    Item ItemHistAtual()
    {
        int i = listaHist.SelectedIndex;
        return i >= 0 && i < visHist.Count ? visHist[i] : null;
    }

    void RecarregarHistorico()
    {
        string filtro = busca.Text.Trim();
        visHist.Clear();
        foreach (Item it in Historico.Itens)
        {
            bool passa = filtro.Length == 0 ||
                (it.Imagem ? "imagem".IndexOf(filtro, StringComparison.OrdinalIgnoreCase) >= 0 : it.Contem(filtro));
            if (passa) visHist.Add(it);
        }
        listaHist.Definir(visHist.Count);

        bool tem = visHist.Count > 0;
        listaHist.Visible = tem;
        vazioHist.Visible = !tem;
        vazioHist.Text = filtro.Length > 0 ? "Nenhum resultado" : "Nada copiado ainda. Copie um texto ou uma imagem.";

        if (tem) listaHist.SelectedIndex = 0;
        else PreviaHistorico();
    }

    void PreviaHistorico()
    {
        Image velha = previaImagem.Image;
        previaImagem.Image = null;
        if (velha != null) velha.Dispose();

        Item it = ItemHistAtual();
        botaoSalvarImagem.Visible = botaoEditarImagem.Visible = it != null && it.Imagem;
        if (it == null)
        {
            infoHist.Text = "";
            previaTexto.Text = "";
            previaTexto.Visible = true;
            previaImagem.Visible = false;
            return;
        }

        if (it.Imagem)
        {
            try { previaImagem.Image = Historico.LerPrevia(it.Caminho, 520, 460); } catch { }
            previaImagem.Visible = true;
            previaTexto.Visible = false;
            infoHist.Text = "IMAGEM" + Tema.Ponto + it.Info + Tema.Ponto + Tema.Hora(it.Hora);
        }
        else
        {
            previaTexto.Text = Quebras(it.Texto);
            previaTexto.Visible = true;
            previaImagem.Visible = false;
            infoHist.Text = "TEXTO" + Tema.Ponto + it.Info + Tema.Ponto + Tema.Hora(it.Hora);
        }
    }

    void ApagarHistorico()
    {
        int i = listaHist.SelectedIndex;
        if (i < 0 || i >= visHist.Count) return;
        Historico.Remover(visHist[i]);
        RecarregarHistorico();
        if (listaHist.Items.Count > 0) listaHist.SelectedIndex = Math.Min(i, listaHist.Items.Count - 1);
    }

    // "Limpar tudo": o primeiro clique pede confirmacao, o segundo apaga
    void CliqueLimpar()
    {
        if (confirmarLimpar)
        {
            ResetarLimpar();
            Historico.LimparTudo();
            RecarregarHistorico();
            App.Aparar();
        }
        else
        {
            confirmarLimpar = true;
            botaoAcao.Text = "Clique de novo para apagar";
            botaoAcao.ForeColor = Tema.Perigo;
        }
    }

    void ResetarLimpar()
    {
        confirmarLimpar = false;
        if (botaoAcao == null) return;
        botaoAcao.ForeColor = Tema.Suave;
        if (pagina == PgHistorico) botaoAcao.Text = "Limpar tudo";
    }

    // =================================================================
    // Pagina: SALVOS
    // =================================================================
    Panel CriarSalvos()
    {
        Panel pg = NovoPainel(DockStyle.Fill, Tema.Fundo);

        Panel esquerda = NovoPainel(DockStyle.Left, Tema.Painel);
        esquerda.Width = 370;
        listaSalvos = new ListaCartoes();
        listaSalvos.Preencher = delegate(int i, Cartao c)
        {
            Salvo s = visSalvos[i];
            c.Titulo = s.Titulo;
            c.Info = !s.TemImagem ? s.Texto.Length + " caracteres" :
                     s.TemTexto ? "Imagem + " + s.Texto.Length + " caracteres" : "S\u00f3 imagem";
            if (s.TemImagem) c.Mini = s.Foto.Mini;
            if (c.Mini == null)
            {
                c.Icone = "\u2605";
                c.FonteIcone = Tema.Engrenagem;
            }
        };
        listaSalvos.SelectedIndexChanged += delegate { if (!editando) PreviaSalvo(); };
        listaSalvos.MouseDoubleClick += delegate(object s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            int i = listaSalvos.IndexFromPoint(e.Location);
            if (i < 0 || i >= visSalvos.Count) return;
            Salvo alvo = visSalvos[i];   // a edicao pode mudar a ordem da lista
            if (editando) SalvarEdicao();
            Escolher(Envio(alvo));
        };
        listaSalvos.KeyPress += RedirecionarDigitacao;
        listaSalvos.ContextMenuStrip = MenuSalvos();

        vazioSalvos = NovoRotulo("", Tema.Normal, Tema.Suave, Tema.Painel);
        vazioSalvos.Dock = DockStyle.Fill;
        vazioSalvos.TextAlign = ContentAlignment.MiddleCenter;
        esquerda.Controls.AddRange(new Control[] { listaSalvos, vazioSalvos });

        Panel espaco = NovoPainel(DockStyle.Left, Tema.Fundo);
        espaco.Width = 12;

        Panel direita = NovoPainel(DockStyle.Fill, Tema.Painel);
        direita.Padding = new Padding(16, 10, 10, 12);
        infoSalvos = NovoRotulo("", Tema.Pequena, Tema.Suave, Tema.Painel);
        infoSalvos.Dock = DockStyle.Top;
        infoSalvos.Height = 30;
        infoSalvos.TextAlign = ContentAlignment.MiddleLeft;

        editor = NovoTextoPrevia();
        editor.Font = Tema.Normal;
        editor.AcceptsTab = true;

        barraEdicao = NovoPainel(DockStyle.Bottom, Tema.Painel);
        barraEdicao.Height = 46;
        barraEdicao.Padding = new Padding(0, 10, 0, 0);
        Label salvar = BotaoCheio("Salvar", Tema.Destaque, Color.FromArgb(156, 116, 250));
        salvar.Dock = DockStyle.Left;
        salvar.Width = 110;
        salvar.MouseDown += delegate { SalvarEdicao(); };
        Panel vao = NovoPainel(DockStyle.Left, Tema.Painel);
        vao.Width = 8;
        Label cancelar = BotaoCheio("Cancelar", Tema.Campo, Tema.CampoSob);
        cancelar.Dock = DockStyle.Left;
        cancelar.Width = 110;
        cancelar.MouseDown += delegate { CancelarEdicao(); };
        Panel vao2 = NovoPainel(DockStyle.Left, Tema.Painel);
        vao2.Width = 8;
        Label imagem = BotaoCheio("Imagem", Tema.Campo, Tema.CampoSob);
        imagem.Dock = DockStyle.Left;
        imagem.Width = 110;
        imagem.MouseDown += delegate { MenuImagemSalvo(imagem); };
        dicas.SetToolTip(imagem, "Colocar uma imagem junto com o texto. Ctrl+V cola uma imagem copiada");
        Panel vao3 = NovoPainel(DockStyle.Left, Tema.Painel);
        vao3.Width = 8;
        botaoTirarImagem = BotaoCheio("Tirar imagem", Tema.Campo, Tema.CampoSob);
        botaoTirarImagem.Dock = DockStyle.Left;
        botaoTirarImagem.Width = 110;
        botaoTirarImagem.MouseDown += delegate { TirarImagemSalvo(); };
        barraEdicao.Controls.AddRange(new Control[] { botaoTirarImagem, vao3, imagem, vao2, cancelar, vao, salvar });
        barraEdicao.Visible = false;

        previaSalvo = new PictureBox();
        previaSalvo.Dock = DockStyle.Top;
        previaSalvo.Height = 210;
        previaSalvo.SizeMode = PictureBoxSizeMode.Zoom;
        previaSalvo.BackColor = Tema.Painel;
        previaSalvo.Visible = false;

        direita.Controls.AddRange(new Control[] { editor, barraEdicao, previaSalvo, infoSalvos });
        pg.Controls.AddRange(new Control[] { direita, espaco, esquerda });
        return pg;
    }

    ContextMenuStrip MenuSalvos()
    {
        ContextMenuStrip m = CoresMenu.NovoMenu();
        ToolStripMenuItem copiar = new ToolStripMenuItem("Copiar");
        ToolStripMenuItem soTexto = new ToolStripMenuItem("Copiar s\u00f3 o texto");
        ToolStripMenuItem soImagem = new ToolStripMenuItem("Copiar s\u00f3 a imagem");
        ToolStripMenuItem editar = new ToolStripMenuItem("Editar");
        ToolStripMenuItem apagar = new ToolStripMenuItem("Apagar");
        copiar.Click += delegate { Salvo s = SalvoAtual(); if (s != null) Escolher(Envio(s)); };
        soTexto.Click += delegate { Salvo s = SalvoAtual(); if (s != null) Escolher(s.Texto); };
        soImagem.Click += delegate { Salvo s = SalvoAtual(); if (s != null) Escolher(new EnvioSalvo(s, false)); };
        editar.Click += delegate { Salvo s = SalvoAtual(); if (s != null) ComecarEdicao(s); };
        apagar.Click += delegate { ApagarSalvo(); };
        m.Items.AddRange(new ToolStripItem[] { copiar, soTexto, soImagem, editar, new ToolStripSeparator(), apagar });
        m.Opening += delegate(object s, System.ComponentModel.CancelEventArgs e)
        {
            Salvo atual = SalvoAtual();
            if (atual == null) { e.Cancel = true; return; }
            soTexto.Visible = soImagem.Visible = atual.TemImagem && atual.TemTexto;
            copiar.Text = atual.TemImagem && atual.TemTexto ? "Colar imagem e texto" : "Copiar";
        };
        return m;
    }

    // Salvo com imagem entrega os dois de uma vez; so com texto, segue como sempre
    static object Envio(Salvo s) { return s.TemImagem ? (object)new EnvioSalvo(s, s.TemTexto) : s.Texto; }

    Salvo SalvoAtual()
    {
        int i = listaSalvos.SelectedIndex;
        return i >= 0 && i < visSalvos.Count ? visSalvos[i] : null;
    }

    void RecarregarSalvos()
    {
        string filtro = Tema.Dobrar(busca.Text.Trim());
        visSalvos.Clear();
        foreach (Salvo s in Salvos.Itens)
            if (filtro.Length == 0 || Tema.Dobrar(s.Texto).Contains(filtro)) visSalvos.Add(s);
        listaSalvos.Definir(visSalvos.Count);

        bool tem = visSalvos.Count > 0;
        listaSalvos.Visible = tem;
        vazioSalvos.Visible = !tem;
        vazioSalvos.Text = filtro.Length > 0 ? "Nenhum resultado" : "Nada salvo ainda.\nClique em \"+ Novo salvo\" no topo.";

        if (tem) listaSalvos.SelectedIndex = 0;
        else if (!editando) PreviaSalvo();
    }

    void PreviaSalvo()
    {
        Salvo s = SalvoAtual();
        editor.Text = s == null ? "" : Quebras(s.Texto);
        Bitmap b = null;
        if (s != null && s.TemImagem)
            try { b = Historico.LerPrevia(s.Foto.Caminho, 520, 210); }
            catch (Exception ex) { App.Log("Erro ao abrir imagem do salvo: " + ex.Message); }
        TrocarPreviaSalvo(b);
        infoSalvos.Text = s == null ? "" :
            !s.TemImagem ? "TEXTO SALVO" + Tema.Ponto + s.Texto.Length + " caracteres" + Tema.Ponto + "bot\u00e3o direito para editar" :
            s.TemTexto ? "IMAGEM E TEXTO" + Tema.Ponto + "duplo clique cola os dois" + Tema.Ponto + "bot\u00e3o direito para editar" :
            "IMAGEM SALVA" + Tema.Ponto + "bot\u00e3o direito para editar";
    }

    void TrocarPreviaSalvo(Bitmap nova)
    {
        Image velha = previaSalvo.Image;
        previaSalvo.Image = nova;
        previaSalvo.Visible = nova != null;
        if (velha != null) velha.Dispose();
    }

    void MenuImagemSalvo(Control perto)
    {
        ContextMenuStrip m = CoresMenu.NovoMenu();
        ToolStripMenuItem arquivo = new ToolStripMenuItem("Escolher arquivo...");
        arquivo.Click += delegate { ImagemSalvoDeArquivo(); };
        ToolStripMenuItem colar = new ToolStripMenuItem("Colar imagem copiada (Ctrl+V)");
        colar.Click += delegate { ColarImagemSalvo(); };
        colar.Enabled = Clipboard.ContainsImage();
        m.Items.AddRange(new ToolStripItem[] { arquivo, colar });
        m.Closed += delegate { BeginInvoke(new MethodInvoker(m.Dispose)); };
        m.Show(perto, new Point(0, 0), ToolStripDropDownDirection.AboveRight);
    }

    void ImagemSalvoDeArquivo()
    {
        dialogoAberto = true;
        try
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "Escolher imagem";
                d.Filter = "Imagens|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp|Todos os arquivos|*.*";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { AnexarImagem(Historico.LerImagem(d.FileName)); }
                catch (Exception ex)
                {
                    App.Log("Erro ao abrir imagem para o salvo: " + ex.Message);
                    infoSalvos.Text = "N\u00e3o consegui abrir essa imagem.";
                }
            }
        }
        finally { dialogoAberto = false; }
    }

    void ColarImagemSalvo()
    {
        try
        {
            Image img = Clipboard.ContainsImage() ? Clipboard.GetImage() : null;
            if (img == null) return;
            AnexarImagem(img as Bitmap ?? new Bitmap(img));
        }
        catch (Exception ex) { App.Log("Erro ao colar imagem no salvo: " + ex.Message); }
    }

    // A imagem so vai para o disco ao salvar: Cancelar nao muda nada
    void AnexarImagem(Bitmap img)
    {
        if (!editando) { img.Dispose(); return; }
        if (imagemNova != null) imagemNova.Dispose();
        imagemNova = img;
        imagemTirada = false;
        TrocarPreviaSalvo(new Bitmap(img));
        botaoTirarImagem.Visible = true;
    }

    void TirarImagemSalvo()
    {
        if (!editando) return;
        if (imagemNova != null) { imagemNova.Dispose(); imagemNova = null; }
        imagemTirada = true;
        TrocarPreviaSalvo(null);
        botaoTirarImagem.Visible = false;
    }

    void ComecarEdicao(Salvo s)
    {
        if (editando) SalvarEdicao();
        editando = true;
        emEdicao = s;
        editor.ReadOnly = false;
        editor.BackColor = Tema.Campo;
        editor.Text = s == null ? "" : Quebras(s.Texto);
        imagemTirada = false;
        if (s == null) TrocarPreviaSalvo(null);
        botaoTirarImagem.Visible = s != null && s.TemImagem;
        infoSalvos.Text = s == null ? "NOVO SALVO" + Tema.Ponto + "escreva, coloque uma imagem se quiser e clique em Salvar (Ctrl+S)"
                                    : "EDITANDO" + Tema.Ponto + "Ctrl+S salva" + Tema.Ponto + "Esc cancela";
        barraEdicao.Visible = true;
        editor.Focus();
        editor.SelectionStart = editor.TextLength;
    }

    void SalvarEdicao()
    {
        if (!editando) return;
        string t = editor.Text;
        Salvo alvo = emEdicao;
        Bitmap nova = imagemNova;
        bool tirar = imagemTirada;
        imagemNova = null;
        SairDaEdicao();

        bool teraImagem = nova != null || (alvo != null && alvo.TemImagem && !tirar);
        string erro = null;
        if (t.Trim().Length > 0 || teraImagem)
        {
            try
            {
                if (alvo == null) alvo = Salvos.Adicionar(t, nova);
                else
                {
                    Salvos.Alterar(alvo, t);
                    if (nova != null) Salvos.DefinirImagem(alvo, nova);
                    else if (tirar) Salvos.DefinirImagem(alvo, null);
                }
            }
            catch (Exception ex)
            {
                App.Log("Erro ao salvar: " + ex.Message);
                erro = "N\u00e3o consegui salvar: " + ex.Message;
            }
        }
        if (nova != null) nova.Dispose();
        RecarregarSalvos();
        int i = alvo == null ? -1 : visSalvos.IndexOf(alvo);
        if (i >= 0) listaSalvos.SelectedIndex = i;
        PreviaSalvo();
        if (erro != null) infoSalvos.Text = erro;
    }

    void CancelarEdicao()
    {
        if (!editando) return;
        SairDaEdicao();
        PreviaSalvo();
    }

    void SairDaEdicao()
    {
        editando = false;
        emEdicao = null;
        editor.ReadOnly = true;
        editor.BackColor = Tema.Painel;
        barraEdicao.Visible = false;
        if (imagemNova != null) { imagemNova.Dispose(); imagemNova = null; }
        imagemTirada = false;
    }

    void ApagarSalvo()
    {
        Salvo s = SalvoAtual();
        if (s == null) return;
        int i = listaSalvos.SelectedIndex;
        Salvos.Remover(s);
        RecarregarSalvos();
        if (listaSalvos.Items.Count > 0) listaSalvos.SelectedIndex = Math.Min(i, listaSalvos.Items.Count - 1);
    }

    // =================================================================
    // Pagina: EMOTES
    // =================================================================
    Panel CriarEmotes()
    {
        Panel pg = NovoPainel(DockStyle.Fill, Tema.Painel);

        // Categorias (Recentes + 9)
        Panel cats = NovoPainel(DockStyle.Top, Tema.Painel);
        cats.Height = 48;
        cats.Padding = new Padding(8, 4, 8, 4);
        botoesCat = new Label[10];
        for (int k = 9; k >= 0; k--)   // ao contrario: o ultimo adicionado fica mais a esquerda
        {
            int cat = k == 0 ? Emotes.Recentes : k - 1;
            string icone = k == 0 ? "\U0001F552" : Emotes.IconesCategorias[k - 1];
            Label b = NovoRotulo("", Tema.Normal, Tema.Suave, Tema.Painel);
            b.Dock = DockStyle.Left;
            b.Width = 46;
            b.Image = EmojiCor.Criar(icone, 30, 20f);
            b.ImageAlign = ContentAlignment.MiddleCenter;
            if (b.Image == null) { b.Text = icone; b.TextAlign = ContentAlignment.MiddleCenter; }
            b.Cursor = Cursors.Hand;
            b.MouseDown += delegate { MostrarCategoria(cat); };
            dicas.SetToolTip(b, k == 0 ? "Recentes" : Emotes.Categorias[k - 1]);
            botoesCat[k] = b;
            cats.Controls.Add(b);
        }

        // Rodape da aba: emote destacado em tamanho grande + nome
        Panel status = NovoPainel(DockStyle.Bottom, Tema.Painel);
        status.Height = 54;
        status.Padding = new Padding(10, 0, 10, 0);
        Panel linha = NovoPainel(DockStyle.Top, Tema.Fundo);
        linha.Height = 1;
        statusIcone = NovoRotulo("", Tema.Emote, Tema.Texto, Tema.Painel);
        statusIcone.Dock = DockStyle.Left;
        statusIcone.Width = 60;
        statusIcone.ImageAlign = ContentAlignment.MiddleCenter;
        statusIcone.TextAlign = ContentAlignment.MiddleCenter;
        statusNome = NovoRotulo("", Tema.Normal, Tema.Texto, Tema.Painel);
        statusNome.Dock = DockStyle.Fill;
        statusNome.TextAlign = ContentAlignment.MiddleLeft;
        status.Controls.AddRange(new Control[] { statusNome, statusIcone, linha });

        grade = new GradeEmotes();
        grade.Dock = DockStyle.Fill;
        grade.Destacado += MostrarEmote;
        grade.Escolhido += delegate(Emote e)
        {
            Emotes.MarcarUsado(e.Simbolo);
            Escolher(e.Simbolo);
        };
        grade.KeyPress += RedirecionarDigitacao;

        pg.Controls.AddRange(new Control[] { grade, status, cats });
        return pg;
    }

    void MostrarCategoria(int cat)
    {
        categoria = cat;
        LimparBusca();
        RecarregarEmotes();
    }

    void RecarregarEmotes()
    {
        bool buscando = busca.Text.Trim().Length > 0;
        List<Emote> lista = Emotes.Filtrar(categoria, busca.Text);
        if (!buscando && categoria == Emotes.Recentes && lista.Count == 0)
        {
            categoria = 0;   // ainda nao tem recentes: abre nas carinhas
            lista = Emotes.Filtrar(categoria, "");
        }
        grade.Definir(lista);

        for (int k = 0; k < botoesCat.Length; k++)
        {
            int cat = k == 0 ? Emotes.Recentes : k - 1;
            bool ativo = !buscando && cat == categoria;
            botoesCat[k].BackColor = ativo ? Tema.Selecao : Tema.Painel;
            botoesCat[k].ForeColor = ativo ? Tema.Texto : Tema.Suave;
        }
        if (lista.Count == 0) statusNome.Text = "Nenhum emote encontrado";
    }

    void MostrarEmote(Emote e)
    {
        Image velha = statusIcone.Image;
        statusIcone.Image = null;
        if (velha != null) velha.Dispose();

        if (e == null) { statusIcone.Text = ""; statusNome.Text = ""; return; }
        statusIcone.Image = EmojiCor.Criar(e.Simbolo, 46, 31f);
        statusIcone.Text = statusIcone.Image == null ? e.Simbolo : "";
        statusNome.Text = e.Nome.Length > 0 ? char.ToUpper(e.Nome[0]) + e.Nome.Substring(1) : "";
    }

    // =================================================================
    // Pagina: CONFIGURACOES
    // =================================================================
    Panel CriarConfig()
    {
        Panel pg = NovoPainel(DockStyle.Fill, Tema.Painel);
        pg.AutoScroll = true;
        int y = 16;

        pg.Controls.Add(Posicionar(NovoRotulo("Atalhos", Tema.Titulo, Tema.Texto, Tema.Painel), 24, y, 400, 30));
        y += 42;

        caixasAtalho = new Label[Config.Atalhos.Length];
        for (int i = 0; i < Config.Atalhos.Length; i++)
        {
            pg.Controls.Add(Posicionar(NovoRotulo(Config.NomesAcoes[i], Tema.Normal, Tema.Texto, Tema.Painel), 24, y, 290, 38));

            Label caixa = NovoRotulo("", Tema.Negrito, Tema.Texto, Tema.Campo);
            Posicionar(caixa, 320, y, 300, 38);
            caixa.TextAlign = ContentAlignment.MiddleCenter;
            caixa.Cursor = Cursors.Hand;
            int idx = i;
            caixa.MouseEnter += delegate { caixa.BackColor = Tema.CampoSob; };
            caixa.MouseLeave += delegate { caixa.BackColor = Tema.Campo; };
            caixa.MouseDown  += delegate { IniciarGravacao(idx); };
            dicas.SetToolTip(caixa, "Clique e aperte a nova combina\u00e7\u00e3o");
            caixasAtalho[i] = caixa;
            pg.Controls.Add(caixa);
            y += 48;
        }

        pg.Controls.Add(Posicionar(NovoRotulo(
            "Clique numa caixa e aperte a nova combina\u00e7\u00e3o." + Tema.Ponto + "Esc cancela" + Tema.Ponto + "Backspace remove o atalho",
            Tema.Pequena, Tema.Suave, Tema.Painel), 24, y, 640, 22));
        y += 26;

        msgConfig = Posicionar(NovoRotulo("", Tema.Pequena, Tema.Suave, Tema.Painel), 24, y, 640, 22);
        pg.Controls.Add(msgConfig);
        y += 30;

        Label restaurar = BotaoCheio("Restaurar atalhos padr\u00e3o", Tema.Campo, Tema.CampoSob);
        Posicionar(restaurar, 24, y, 230, 34);
        restaurar.TextAlign = ContentAlignment.MiddleCenter;
        restaurar.MouseDown += delegate
        {
            PararGravacao();
            Config.Atalhos = (Atalho[])Config.Padrao.Clone();
            AplicarAtalhos("Atalhos padr\u00e3o restaurados.", false);
        };
        pg.Controls.Add(restaurar);
        y += 60;

        pg.Controls.Add(Posicionar(NovoRotulo("Op\u00e7\u00f5es", Tema.Titulo, Tema.Texto, Tema.Painel), 24, y, 400, 30));
        y += 42;

        optColar   = LinhaOpcao(pg, ref y, "Colar sozinho ao escolher um item (al\u00e9m de copiar)");
        optSom     = LinhaOpcao(pg, ref y, "Tocar um som ao tirar print");
        optIniciar = LinhaOpcao(pg, ref y, "Iniciar junto com o Windows");
        optColar.Mudou   += delegate { Config.ColarAuto = optColar.Marcado; Config.Salvar(); };
        optSom.Mudou     += delegate { Config.SomAoCapturar = optSom.Marcado; Config.Salvar(); };
        optIniciar.Mudou += delegate { App.DefinirIniciar(optIniciar.Marcado); };
        y += 6;

        pg.Controls.Add(Posicionar(NovoRotulo("Apagar do hist\u00f3rico depois de", Tema.Normal, Tema.Texto, Tema.Painel), 24, y, 240, 32));
        botoesPrazo = new Label[Config.Prazos.Length];
        for (int i = 0; i < Config.Prazos.Length; i++)
        {
            int horas = Config.Prazos[i];
            Label b = BotaoCheio(Config.NomesPrazos[i], Tema.Campo, Tema.CampoSob);
            b.Font = Tema.Pequena;
            Posicionar(b, 270 + i * 70, y, 66, 32);
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.MouseDown += delegate
            {
                Config.PrazoHoras = horas;
                Config.Salvar();
                AtualizarConfig();
                App.PrazoMudou();
            };
            botoesPrazo[i] = b;
            pg.Controls.Add(b);
        }
        y += 36;
        pg.Controls.Add(Posicionar(NovoRotulo(
            "Vale para textos e imagens do hist\u00f3rico. Os textos salvos e a pasta de prints n\u00e3o s\u00e3o apagados.",
            Tema.Pequena, Tema.Suave, Tema.Painel), 24, y, 640, 20));
        y += 34;

        pg.Controls.Add(LinhaPasta(24, ref y, "Prints: ", Config.PastaPrints));
        pg.Controls.Add(LinhaPasta(24, ref y, "Clipes: ", ConfigClipe.Pasta));
        pg.Controls.Add(LinhaPasta(24, ref y, "Hist\u00f3rico: ", Config.Pasta));
        pg.Controls.Add(LinhaPasta(24, ref y, "Salvos e configura\u00e7\u00f5es: ", Config.PastaDados));

        return pg;
    }

    // =================================================================
    // ABA OTIMIZACAO (v2.4)
    // =================================================================
    Timer relogioOtim;
    Label otimJogoStatus, otimJogoBotao, otimJogoPlano, otimRamTexto, otimLimpezaMsg, otimFerrMsg, otimDiscordTexto;
    Panel otimRamBarra, otimLimpezaLista, otimProgLista, otimInicioLista;
    Label[] otimAutoRam;
    List<Otimizacao.Categoria> otimCategorias;
    readonly HashSet<string> otimMarcadas = new HashSet<string>();
    int otimRamPct;
    bool otimOcupado;

    // Roda na thread da janela; a janela fecha ao clicar fora, entao confere
    void NaJanela(MethodInvoker a)
    {
        try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); } catch { }
    }

    Label Titulo(Panel pg, string texto, ref int y)
    {
        Label l = Posicionar(NovoRotulo(texto, Tema.Titulo, Tema.Texto, Tema.Painel), 24, y, 600, 30);
        pg.Controls.Add(l);
        y += 36;
        return l;
    }

    Label Pequeno(Panel pg, string texto, int x, int y, int w, int h)
    {
        Label l = Posicionar(NovoRotulo(texto, Tema.Pequena, Tema.Suave, Tema.Painel), x, y, w, h);
        pg.Controls.Add(l);
        return l;
    }

    Label Acao(Panel pg, string texto, int x, int y, int w, bool destaque, MethodInvoker clique)
    {
        Label b = BotaoCheio(texto, destaque ? Tema.Destaque : Tema.Campo, destaque ? ControlPaint.Light(Tema.Destaque, 0.15f) : Tema.CampoSob);
        Posicionar(b, x, y, w, 34);
        b.MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) clique(); };
        pg.Controls.Add(b);
        return b;
    }

    Panel CriarOtimizacao()
    {
        Panel pg = NovoPainel(DockStyle.Fill, Tema.Painel);
        pg.AutoScroll = true;
        int y = 16;
        const int L = 820;   // largura util

        // ---- Modo jogo ----
        Titulo(pg, "Modo jogo", ref y);
        otimJogoStatus = Posicionar(NovoRotulo("", Tema.Negrito, Tema.Texto, Tema.Painel), 24, y, 520, 30);
        pg.Controls.Add(otimJogoStatus);
        otimJogoBotao = Acao(pg, "Ligar modo jogo", 24 + L - 200, y - 2, 200, true, delegate { App.AlternarModoJogo(); AtualizarOtimizacao(); });
        y += 34;
        Pequeno(pg, "Plano de energia no máximo (núcleos do processador sem \"dormir\"), BlueStacks em prioridade alta, relógio do Windows em 0,5 ms " +
                    "(quadros mais regulares), RAM dos outros programas liberada (o jogo não é tocado) e os programas marcados abaixo são fechados. " +
                    "Desligar desfaz tudo. Atalho: " + Config.Atalhos[Config.ModoJogo] + ".", 24, y, L, 48);
        y += 52;
        otimJogoPlano = Pequeno(pg, "", 24, y, L, 20);
        y += 26;
        Interruptor auto = LinhaOpcao(pg, ref y, "Ligar sozinho quando o BlueStacks abrir (e desligar quando fechar)");
        auto.Location = new Point(24 + L - 46, auto.Top);
        auto.Marcado = Config.ModoJogoAuto;
        auto.Mudou += delegate { Config.ModoJogoAuto = auto.Marcado; Config.Salvar(); };
        Interruptor dvr = LinhaOpcao(pg, ref y, "Desligar a gravação em segundo plano do Xbox Game Bar (gasta CPU e GPU)");
        dvr.Location = new Point(24 + L - 46, dvr.Top);
        dvr.Marcado = !Otimizacao.GameDvrLigado();
        dvr.Mudou += delegate { Otimizacao.DefinirGameDvr(!dvr.Marcado); };
        y += 10;

        // ---- Memoria ----
        Titulo(pg, "Memória RAM", ref y);
        otimRamBarra = new Panel();
        otimRamBarra.Bounds = new Rectangle(24, y, L, 22);
        otimRamBarra.BackColor = Tema.Campo;
        otimRamBarra.Paint += delegate(object s, PaintEventArgs e)
        {
            int w = otimRamBarra.Width * Math.Max(0, Math.Min(100, otimRamPct)) / 100;
            Color c = otimRamPct >= 90 ? Tema.Perigo : otimRamPct >= 75 ? Color.FromArgb(240, 180, 60) : Tema.Sucesso;
            using (SolidBrush b = new SolidBrush(c)) e.Graphics.FillRectangle(b, 0, 0, w, otimRamBarra.Height);
        };
        pg.Controls.Add(otimRamBarra);
        y += 28;
        otimRamTexto = Posicionar(NovoRotulo("", Tema.Normal, Tema.Texto, Tema.Painel), 24, y, 400, 30);
        pg.Controls.Add(otimRamTexto);
        Acao(pg, "Liberar RAM", 24 + L - 420, y, 200, false, delegate { RodarAcao("ram"); });
        Label cache = Acao(pg, "Limpar cache da RAM 🛡", 24 + L - 210, y, 210, false, delegate { RodarAcao("cache"); });
        dicas.SetToolTip(cache, "Esvazia a memória em espera do Windows. Pede permissão de administrador.");
        y += 42;
        pg.Controls.Add(Posicionar(NovoRotulo("Liberar sozinho quando passar de", Tema.Normal, Tema.Texto, Tema.Painel), 24, y, 260, 32));
        int[] limites = { 0, 75, 80, 85, 90 };
        otimAutoRam = new Label[limites.Length];
        for (int i = 0; i < limites.Length; i++)
        {
            int lim = limites[i];
            Label b = BotaoCheio(lim == 0 ? "Nunca" : lim + "%", Tema.Campo, Tema.CampoSob);
            b.Font = Tema.Pequena;
            Posicionar(b, 290 + i * 72, y, 66, 32);
            b.MouseDown += delegate { Config.AutoRam = lim; Config.Salvar(); AtualizarOtimizacao(); };
            otimAutoRam[i] = b;
            pg.Controls.Add(b);
        }
        y += 48;

        // ---- Discord (v2.4.2) ----
        Titulo(pg, "Discord", ref y);
        otimDiscordTexto = Posicionar(NovoRotulo("", Tema.Normal, Tema.Texto, Tema.Painel), 24, y, 420, 34);
        pg.Controls.Add(otimDiscordTexto);
        Acao(pg, "Enxugar o Discord agora", 24 + L - 260, y, 260, false, delegate { RodarAcao("discord"); });
        y += 42;
        Interruptor discLeve = LinhaOpcao(pg, ref y, "No modo jogo: Discord em prioridade baixa e enxugado a cada minuto");
        discLeve.Location = new Point(24 + L - 46, discLeve.Top);
        discLeve.Marcado = Config.DiscordLeve;
        discLeve.Mudou += delegate { Config.DiscordLeve = discLeve.Marcado; Config.Salvar(); };
        Pequeno(pg, "A voz e as mensagens continuam funcionando. Para ele pesar menos de vez, no próprio Discord (Configurações): " +
                    "Avançado → desligar \"Aceleração de hardware\"; Sobreposição de jogo → desligar; Acessibilidade → \"Reduzir movimento\" " +
                    "e não reproduzir GIFs e emojis animados automaticamente.", 24, y - 4, L, 48);
        y += 56;

        // ---- Limpeza ----
        Titulo(pg, "Limpeza", ref y);
        otimLimpezaLista = new Panel();
        otimLimpezaLista.Bounds = new Rectangle(24, y, L, 7 * 44);
        otimLimpezaLista.BackColor = Tema.Painel;
        pg.Controls.Add(otimLimpezaLista);
        y += otimLimpezaLista.Height + 6;
        Acao(pg, "Limpar selecionados", 24, y, 200, true, delegate { LimparSelecionados(); });
        Acao(pg, "Medir de novo", 232, y, 150, false, delegate { MedirLimpeza(); });
        otimLimpezaMsg = Posicionar(NovoRotulo("", Tema.Normal, Tema.Suave, Tema.Painel), 396, y, L - 372, 34);
        pg.Controls.Add(otimLimpezaMsg);
        y += 52;

        // ---- Programas pesados ----
        Titulo(pg, "Programas que mais pesam agora", ref y);
        Pequeno(pg, "CPU e memória de cada programa (somando as janelas e abas dele). ★ = fechar sozinho ao ligar o modo jogo. Programas do Windows não aparecem.", 24, y - 6, L, 20);
        y += 18;
        otimProgLista = new Panel();
        otimProgLista.Bounds = new Rectangle(24, y, L, 10 * 38);
        otimProgLista.BackColor = Tema.Painel;
        pg.Controls.Add(otimProgLista);
        y += otimProgLista.Height + 6;
        Acao(pg, "Atualizar a lista", 24, y, 180, false, delegate { CarregarProgramas(); });
        y += 52;

        // ---- Inicializacao ----
        Titulo(pg, "Abrem junto com o Windows", ref y);
        Pequeno(pg, "Desligar não apaga nada: o programa só deixa de abrir sozinho (como no Gerenciador de Tarefas). 🛡 = pede administrador.", 24, y - 6, L, 20);
        y += 18;
        otimInicioLista = new Panel();
        otimInicioLista.Bounds = new Rectangle(24, y, L, 40);
        otimInicioLista.BackColor = Tema.Painel;
        pg.Controls.Add(otimInicioLista);
        y += 46;
        int yDepoisInicio = y;

        // ---- Ferramentas ----
        Label tf = Titulo(pg, "Ferramentas", ref y);
        Label dns = Acao(pg, "Limpar cache de DNS 🛡", 24, y, 230, false, delegate { RodarAcao("dns"); });
        dicas.SetToolTip(dns, "Resolve site que não abre ou ping estranho depois de trocar de rede");
        Acao(pg, "Reiniciar o Explorer", 262, y, 200, false, delegate { RodarAcao("explorer"); });
        Acao(pg, "Esvaziar Lixeira", 470, y, 170, false, delegate { RodarAcao("lixeira"); });
        y += 42;
        otimFerrMsg = Posicionar(NovoRotulo("", Tema.Normal, Tema.Suave, Tema.Painel), 24, y, L, 26);
        pg.Controls.Add(otimFerrMsg);
        y += 30;
        Interruptor menu = LinhaOpcao(pg, ref y, "Atalhos \"Trajado Tools\" no botão direito da área de trabalho");
        menu.Location = new Point(24 + L - 46, menu.Top);
        menu.Marcado = Config.MenuDireito;
        menu.Mudou += delegate { Config.MenuDireito = menu.Marcado; Config.Salvar(); MenuDireito.Aplicar(menu.Marcado); };
        y += 10;

        // ---- Dicas ----
        Titulo(pg, "Para o Free Fire no BlueStacks", ref y);
        Pequeno(pg,
            "• No BlueStacks: Configurações → Desempenho → CPU \"Alta (4 núcleos)\" ou mais, memória \"Alta (4 GB)\", modo de desempenho \"Alto desempenho\" e taxa de quadros 60 ou mais (com \"Ativar alta taxa de quadros\").\n" +
            "• Gráficos: motor \"Desempenho (DirectX)\" ou \"Compatibilidade (OpenGL)\" — teste os dois; o que der mais FPS no seu PC é o certo. Placa de vídeo dedicada selecionada.\n" +
            "• Virtualização (VT-x/AMD-V) ligada na BIOS faz enorme diferença: o BlueStacks avisa na tela inicial se estiver desligada.\n" +
            "• Feche o navegador durante a partida: abas abertas disputam processador com o jogo. Marque ★ nele acima para o modo jogo fechar sozinho.",
            24, y, L, 112);
        y += 120;
        Pequeno(pg, "", 24, y, 10, 10);   // margem no fim da rolagem

        // a lista de inicializacao muda de tamanho: o que vem depois desce junto
        otimInicioLista.Tag = new object[] { yDepoisInicio, pg };

        relogioOtim = new Timer();
        relogioOtim.Interval = 1000;
        relogioOtim.Tick += delegate { if (pagina == PgOtimizacao) AtualizarOtimizacao(); };
        relogioOtim.Start();
        ModoJogo.Mudou += AtualizarOtimizacao;

        AtualizarOtimizacao();
        MedirLimpeza();
        CarregarProgramas();
        CarregarInicio();
        return pg;
    }

    void AtualizarOtimizacao()
    {
        if (otimJogoStatus == null || IsDisposed) return;
        bool lig = ModoJogo.Ligado;
        otimJogoStatus.Text = lig ? "● Ligado" + (ModoJogo.LigadoSozinho ? " (o BlueStacks abriu)" : "") : "○ Desligado" + (ModoJogo.JogoAberto() ? " — o BlueStacks está aberto" : "");
        otimJogoStatus.ForeColor = lig ? Tema.Sucesso : Tema.Suave;
        otimJogoBotao.Text = lig ? "Desligar modo jogo" : "Ligar modo jogo";
        otimJogoPlano.Text = lig && ModoJogo.PlanoUsado.Length > 0 ? "Plano de energia em uso: " + ModoJogo.PlanoUsado : "";
        ulong usado, total;
        otimRamPct = Otimizacao.Memoria(out usado, out total);
        CultureInfo br = CultureInfo.GetCultureInfo("pt-BR");
        otimRamTexto.Text = (usado / 1073741824.0).ToString("0.0", br) + " de " + (total / 1073741824.0).ToString("0.0", br) + " GB em uso (" + otimRamPct + "%)";
        otimRamBarra.Invalidate();
        int procDisc;
        long mbDisc = Otimizacao.MemoriaDiscord(out procDisc);
        otimDiscordTexto.Text = procDisc == 0 ? "O Discord não está aberto" : mbDisc + " MB em uso (" + procDisc + " processos)" + (ModoJogo.Ligado && Config.DiscordLeve ? " — leve (modo jogo)" : "");
        otimDiscordTexto.ForeColor = procDisc == 0 ? Tema.Suave : mbDisc >= 600 ? Color.FromArgb(240, 180, 60) : Tema.Texto;
        int[] limites = { 0, 75, 80, 85, 90 };
        for (int i = 0; i < otimAutoRam.Length; i++)
        {
            bool at = limites[i] == Config.AutoRam;
            otimAutoRam[i].BackColor = at ? Tema.Destaque : Tema.Campo;
            otimAutoRam[i].ForeColor = at ? Color.White : Tema.Texto;
        }
    }

    // Acoes rapidas (as mesmas do botao direito). O pedido de administrador
    // tira o foco: a janela nao pode fechar por isso.
    void RodarAcao(string acao)
    {
        if (otimOcupado) return;
        otimOcupado = true;
        bool admin = acao == "cache" || acao == "dns";
        if (admin) dialogoAberto = true;
        otimFerrMsg.Text = "Trabalhando...";
        System.Threading.Thread t = new System.Threading.Thread(delegate()
        {
            string msg;
            try
            {
                switch (acao)
                {
                    case "ram": msg = "RAM liberada: " + Otimizacao.LiberarRam() + " MB devolvidos ao Windows."; break;
                    case "cache":
                        {
                            int r = Otimizacao.ComoAdmin("cache-ram");
                            msg = r == -1223 ? "Cancelado." : r >= 0 ? "Cache da RAM esvaziado." : "Não deu para limpar o cache (precisa de administrador).";
                            break;
                        }
                    case "dns":
                        {
                            int r = Otimizacao.ComoAdmin("dns");
                            msg = r == -1223 ? "Cancelado." : r >= 0 ? "Cache de DNS limpo." : "Não deu para limpar o DNS.";
                            break;
                        }
                    case "explorer": Otimizacao.ReiniciarExplorer(); msg = "Explorer reiniciado."; break;
                    case "discord":
                        {
                            int n;
                            if (Otimizacao.MemoriaDiscord(out n) == 0 && n == 0) { msg = "O Discord não está aberto."; break; }
                            msg = "Discord enxugado: " + Otimizacao.EnxugarDiscord() + " MB devolvidos ao Windows (o que ele precisar volta sozinho).";
                            break;
                        }
                    case "lixeira":
                        msg = "Lixeira esvaziada: " + Otimizacao.Tamanho(Otimizacao.Limpar(Otimizacao.Categorias().Find(x => x.Lixeira))) + ".";
                        break;
                    default: msg = ""; break;
                }
            }
            catch (Exception ex) { msg = "Não deu: " + ex.Message; }
            NaJanela(delegate
            {
                otimOcupado = false;
                if (admin) { dialogoAberto = false; Activate(); }
                otimFerrMsg.Text = msg;
                if (acao == "ram" || acao == "cache") otimLimpezaMsg.Text = "";
                AtualizarOtimizacao();
                if (acao == "lixeira") MedirLimpeza();
            });
        });
        t.IsBackground = true;
        t.Start();
    }

    // ---- Limpeza ----
    void MedirLimpeza()
    {
        otimCategorias = Otimizacao.Categorias();
        if (otimMarcadas.Count == 0) foreach (Otimizacao.Categoria c in otimCategorias) if (c.MarcadaPadrao) otimMarcadas.Add(c.Nome);
        MontarLimpeza();
        List<Otimizacao.Categoria> lista = otimCategorias;
        System.Threading.Thread t = new System.Threading.Thread(delegate()
        {
            foreach (Otimizacao.Categoria c in lista) { Otimizacao.Medir(c); NaJanela(delegate { if (lista == otimCategorias) MontarLimpeza(); }); }
        });
        t.IsBackground = true;
        t.Start();
    }

    void MontarLimpeza()
    {
        Panel p = otimLimpezaLista;
        p.SuspendLayout();
        Control[] velhos = new Control[p.Controls.Count];
        p.Controls.CopyTo(velhos, 0);
        p.Controls.Clear();
        foreach (Control c in velhos) c.Dispose();
        int y = 0;
        long soma = 0;
        foreach (Otimizacao.Categoria c in otimCategorias)
        {
            Otimizacao.Categoria cat = c;
            Interruptor marca = new Interruptor();
            marca.Location = new Point(0, y + 6);
            marca.Marcado = otimMarcadas.Contains(c.Nome);
            marca.Mudou += delegate { if (marca.Marcado) otimMarcadas.Add(cat.Nome); else otimMarcadas.Remove(cat.Nome); MontarLimpeza(); };
            p.Controls.Add(marca);
            p.Controls.Add(Posicionar(NovoRotulo(c.Nome + (c.Admin ? "  🛡" : ""), Tema.Normal, Tema.Texto, Tema.Painel), 58, y, 360, 22));
            Label d = Posicionar(NovoRotulo(c.Dica, Tema.Pequena, Tema.Suave, Tema.Painel), 58, y + 20, 640, 20);
            p.Controls.Add(d);
            Label tam = Posicionar(NovoRotulo(Otimizacao.Tamanho(c.Bytes), Tema.Negrito, c.Bytes > 100L * 1024 * 1024 ? Tema.Destaque : Tema.Texto, Tema.Painel), p.Width - 140, y, 140, 40);
            tam.TextAlign = ContentAlignment.MiddleRight;
            p.Controls.Add(tam);
            if (marca.Marcado && c.Bytes > 0) soma += c.Bytes;
            y += 44;
        }
        p.ResumeLayout();
        if (otimLimpezaMsg != null && !otimOcupado) otimLimpezaMsg.Text = soma > 0 ? "Selecionado: " + Otimizacao.Tamanho(soma) : "";
    }

    void LimparSelecionados()
    {
        if (otimOcupado || otimCategorias == null) return;
        List<Otimizacao.Categoria> sel = otimCategorias.FindAll(c => otimMarcadas.Contains(c.Nome));
        if (sel.Count == 0) { otimLimpezaMsg.Text = "Marque pelo menos uma categoria."; return; }
        bool comAdmin = sel.Exists(c => c.Admin);
        otimOcupado = true;
        if (comAdmin) dialogoAberto = true;
        otimLimpezaMsg.Text = "Limpando...";
        System.Threading.Thread t = new System.Threading.Thread(delegate()
        {
            long total = 0;
            bool adminFalhou = false;
            foreach (Otimizacao.Categoria c in sel)
            {
                if (c.Admin)
                {
                    int r = Otimizacao.ComoAdmin("limpar-sistema");
                    if (r >= 0) total += (long)r * 1024 * 1024; else adminFalhou = true;
                }
                else total += Otimizacao.Limpar(c);
            }
            NaJanela(delegate
            {
                otimOcupado = false;
                if (comAdmin) { dialogoAberto = false; Activate(); }
                MedirLimpeza();
                otimLimpezaMsg.Text = "Liberado: " + Otimizacao.Tamanho(total) + (adminFalhou ? " (os temporários do Windows ficaram: sem administrador)" : "") +
                                      ". O que estava em uso ficou.";
                otimLimpezaMsg.ForeColor = Tema.Sucesso;
            });
        });
        t.IsBackground = true;
        t.Start();
    }

    // ---- Programas ----
    readonly HashSet<string> confirmarFechar = new HashSet<string>();

    void CarregarProgramas()
    {
        Panel p = otimProgLista;
        Control[] velhos = new Control[p.Controls.Count];
        p.Controls.CopyTo(velhos, 0);
        p.Controls.Clear();
        foreach (Control c in velhos) c.Dispose();
        p.Controls.Add(Posicionar(NovoRotulo("Medindo por 1 segundo...", Tema.Normal, Tema.Suave, Tema.Painel), 0, 0, 400, 30));
        System.Threading.Thread t = new System.Threading.Thread(delegate()
        {
            List<Otimizacao.Programa> l = Otimizacao.Pesados(1000);
            l.RemoveAll(x => x.Protegido);
            if (l.Count > 10) l.RemoveRange(10, l.Count - 10);
            NaJanela(delegate { MontarProgramas(l); });
        });
        t.IsBackground = true;
        t.Start();
    }

    void MontarProgramas(List<Otimizacao.Programa> l)
    {
        Panel p = otimProgLista;
        p.SuspendLayout();
        Control[] velhos = new Control[p.Controls.Count];
        p.Controls.CopyTo(velhos, 0);
        p.Controls.Clear();
        foreach (Control c in velhos) c.Dispose();
        confirmarFechar.Clear();
        int y = 0;
        foreach (Otimizacao.Programa g in l)
        {
            Otimizacao.Programa prog = g;
            bool jogo = Otimizacao.EhJogo(g.Nome);
            string nome = g.Nome + (g.Quantos > 1 ? "  (" + g.Quantos + ")" : "") + (jogo ? "  — jogo" : "");
            Label n = Posicionar(NovoRotulo(nome, Tema.Normal, jogo ? Tema.Sucesso : Tema.Texto, Tema.Painel), 0, y, 330, 34);
            if (!string.IsNullOrEmpty(g.Titulo)) dicas.SetToolTip(n, g.Titulo);
            p.Controls.Add(n);
            Label cpu = Posicionar(NovoRotulo(g.Cpu.ToString("0.0", CultureInfo.GetCultureInfo("pt-BR")) + "% CPU", Tema.Normal, g.Cpu >= 10 ? Tema.Perigo : Tema.Suave, Tema.Painel), 340, y, 120, 34);
            p.Controls.Add(cpu);
            Label ram = Posicionar(NovoRotulo(g.RamMb + " MB", Tema.Normal, g.RamMb >= 1000 ? Tema.Perigo : Tema.Suave, Tema.Painel), 470, y, 110, 34);
            p.Controls.Add(ram);
            if (!jogo)
            {
                bool marcado = Config.FecharNoJogo.Exists(x => x.Equals(prog.Nome, StringComparison.OrdinalIgnoreCase));
                Label estrela = BotaoCheio(marcado ? "★" : "☆", Tema.Campo, Tema.CampoSob);
                estrela.ForeColor = marcado ? Color.FromArgb(255, 200, 60) : Tema.Suave;
                Posicionar(estrela, 590, y + 2, 40, 30);
                dicas.SetToolTip(estrela, "Fechar sozinho ao ligar o modo jogo");
                estrela.MouseDown += delegate
                {
                    int i = Config.FecharNoJogo.FindIndex(x => x.Equals(prog.Nome, StringComparison.OrdinalIgnoreCase));
                    if (i >= 0) Config.FecharNoJogo.RemoveAt(i); else Config.FecharNoJogo.Add(prog.Nome);
                    Config.Salvar();
                    bool agora = i < 0;
                    estrela.Text = agora ? "★" : "☆";
                    estrela.ForeColor = agora ? Color.FromArgb(255, 200, 60) : Tema.Suave;
                };
                p.Controls.Add(estrela);
                Label fechar = BotaoCheio("Fechar", Tema.Campo, Tema.CampoSob);
                Posicionar(fechar, 640, y + 2, 180, 30);
                fechar.MouseDown += delegate
                {
                    // 1o clique pede confirmacao no proprio botao (dialogo fecharia a janela)
                    if (!confirmarFechar.Contains(prog.Nome))
                    {
                        confirmarFechar.Add(prog.Nome);
                        fechar.Text = "Fechar mesmo? (perde o que não salvou)";
                        fechar.BackColor = Tema.Perigo;
                        return;
                    }
                    int qt = Otimizacao.Fechar(prog.Nome);
                    otimFerrMsg.Text = qt > 0 ? prog.Nome + " fechado (" + qt + " processo(s))." : "Não deu para fechar " + prog.Nome + ".";
                    CarregarProgramas();
                };
                p.Controls.Add(fechar);
            }
            y += 38;
        }
        if (l.Count == 0) p.Controls.Add(Posicionar(NovoRotulo("Nada pesado agora.", Tema.Normal, Tema.Suave, Tema.Painel), 0, 0, 400, 30));
        p.ResumeLayout();
    }

    // ---- Inicializacao ----
    void CarregarInicio()
    {
        List<Inicializacao.Entrada> l = Inicializacao.Listar();
        Panel p = otimInicioLista;
        p.SuspendLayout();
        Control[] velhos = new Control[p.Controls.Count];
        p.Controls.CopyTo(velhos, 0);
        p.Controls.Clear();
        foreach (Control c in velhos) c.Dispose();
        int y = 0;
        foreach (Inicializacao.Entrada e in l)
        {
            Inicializacao.Entrada ent = e;
            Interruptor o = new Interruptor();
            o.Location = new Point(0, y + 5);
            o.Marcado = e.Ligado;
            o.Mudou += delegate
            {
                bool quer = o.Marcado;
                if (ent.PrecisaAdmin)
                {
                    dialogoAberto = true;
                    System.Threading.Thread t = new System.Threading.Thread(delegate()
                    {
                        bool ok = Inicializacao.Definir(ent, quer);
                        NaJanela(delegate { dialogoAberto = false; Activate(); if (!ok) { o.Marcado = !quer; otimFerrMsg.Text = "Não mudou (precisa de administrador)."; } });
                    });
                    t.IsBackground = true;
                    t.Start();
                }
                else if (!Inicializacao.Definir(ent, quer)) o.Marcado = !quer;
            };
            p.Controls.Add(o);
            p.Controls.Add(Posicionar(NovoRotulo(e.Nome + (e.PrecisaAdmin ? "  🛡" : ""), Tema.Normal, Tema.Texto, Tema.Painel), 58, y, 300, 36));
            Label cmd = Posicionar(NovoRotulo(e.Comando, Tema.Pequena, Tema.Suave, Tema.Painel), 360, y, p.Width - 360, 36);
            dicas.SetToolTip(cmd, e.Comando);
            p.Controls.Add(cmd);
            y += 40;
        }
        if (l.Count == 0) { p.Controls.Add(Posicionar(NovoRotulo("Nenhum programa abre sozinho.", Tema.Normal, Tema.Suave, Tema.Painel), 0, 0, 400, 30)); y = 36; }
        int altura = Math.Max(36, y);
        int diferenca = altura - p.Height;
        p.Height = altura;
        // o que esta abaixo da lista desce (ou sobe) junto
        if (diferenca != 0)
            foreach (Control c in p.Parent.Controls)
                if (c != p && c.Top > p.Top) c.Top += diferenca;
        p.ResumeLayout();
    }

    // Caminho clicavel: abre a pasta no Explorer
    Label LinhaPasta(int x, ref int y, string nome, string pasta)
    {
        string texto = nome + pasta;
        Label l = NovoRotulo(texto, Tema.Pequena, Tema.Suave, Tema.Painel);
        Posicionar(l, x, y, TextRenderer.MeasureText(texto, Tema.Pequena).Width + 8, 20);
        l.Cursor = Cursors.Hand;
        l.MouseEnter += delegate { l.ForeColor = Tema.Destaque; };
        l.MouseLeave += delegate { l.ForeColor = Tema.Suave; };
        l.MouseDown  += delegate(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) App.AbrirPasta(pasta);
        };
        dicas.SetToolTip(l, "Clique para abrir a pasta");
        y += 22;
        return l;
    }

    Interruptor LinhaOpcao(Panel pg, ref int y, string texto)
    {
        pg.Controls.Add(Posicionar(NovoRotulo(texto, Tema.Normal, Tema.Texto, Tema.Painel), 24, y, 500, 32));
        Interruptor o = new Interruptor();
        o.Location = new Point(574, y + 3);
        pg.Controls.Add(o);
        y += 42;
        return o;
    }

    void AtualizarConfig()
    {
        for (int i = 0; i < caixasAtalho.Length; i++)
        {
            Atalho a = Config.Atalhos[i];
            caixasAtalho[i].Text = a.ToString();
            caixasAtalho[i].ForeColor = a.Vazio ? Tema.Suave : Tema.Texto;
        }
        optColar.Marcado   = Config.ColarAuto;
        optSom.Marcado     = Config.SomAoCapturar;
        optIniciar.Marcado = App.IniciaComWindows();
        for (int i = 0; i < botoesPrazo.Length; i++)
        {
            bool ativo = Config.Prazos[i] == Config.PrazoHoras;
            botoesPrazo[i].BackColor = ativo ? Tema.Destaque : Tema.Campo;
            botoesPrazo[i].ForeColor = ativo ? Color.White : Tema.Texto;
        }
    }

    void IniciarGravacao(int i)
    {
        PararGravacao();
        gravando = i;
        caixasAtalho[i].Text = "Aperte as teclas...";
        caixasAtalho[i].ForeColor = Tema.Destaque;
        msgConfig.Text = "";
        nucleo.Gravando = true;
    }

    void PararGravacao()
    {
        if (gravando < 0) return;
        gravando = -1;
        nucleo.Gravando = false;
        AtualizarConfig();
    }

    void Mensagem(string texto, bool erro)
    {
        msgConfig.Text = texto;
        msgConfig.ForeColor = erro ? Tema.Perigo : Tema.Sucesso;
    }

    // Recebe a combinacao apertada (vinda do gancho de teclado)
    void TeclaGravada(Atalho a)
    {
        if (gravando < 0) return;
        int i = gravando;

        if (a.Vk == 0x1B && a.Mods == 0) { PararGravacao(); return; }   // Esc

        if (a.Vk == 0x08 && a.Mods == 0)                               // Backspace
        {
            Config.Atalhos[i] = new Atalho(0, 0);
            AplicarAtalhos("Atalho removido.", false);
            return;
        }

        if ((a.Mods & ~Atalho.Shift) == 0 && !Atalho.PodeSozinha(a.Vk))
        {
            PararGravacao();
            Mensagem("Use junto com Ctrl, Alt ou Win (ex.: Ctrl + Alt + " + Atalho.NomeTecla(a.Vk) + ").", true);
            return;
        }

        for (int j = 0; j < Config.Atalhos.Length; j++)
        {
            if (j != i && Config.Atalhos[j].Igual(a))
            {
                PararGravacao();
                Mensagem(a + " j\u00e1 est\u00e1 em: " + Config.NomesAcoes[j], true);
                return;
            }
        }

        Config.Atalhos[i] = a;
        AplicarAtalhos("Salvo: " + Config.NomesAcoes[i] + " = " + a, false);
    }

    void AplicarAtalhos(string mensagem, bool erro)
    {
        gravando = -1;
        nucleo.Gravando = false;
        Config.Salvar();
        nucleo.RegistrarReservas();
        AtualizarConfig();
        Mensagem(mensagem, erro);
    }

    // =================================================================
    // Teclado e ciclo de vida
    // =================================================================
    protected override bool ProcessCmdKey(ref Message msg, Keys k)
    {
        // Editando um texto salvo: so Esc e Ctrl+S sao especiais
        if (editando && editor.Focused)
        {
            if (k == Keys.Escape) { CancelarEdicao(); return true; }
            if (k == (Keys.Control | Keys.S) || k == (Keys.Control | Keys.Enter)) { SalvarEdicao(); return true; }
            return base.ProcessCmdKey(ref msg, k);
        }

        if (k == Keys.Escape) { Fechar(); return true; }
        // Ctrl + Tab passa pelas abas do topo (Historico, Salvos, Emotes, Otimizacao)
        int[] ordemAbas = destinosAbas;
        int naOrdem = Math.Max(0, Array.IndexOf(ordemAbas, pagina));
        if (k == (Keys.Control | Keys.Tab))              { MostrarPagina(ordemAbas[(naOrdem + 1) % ordemAbas.Length]); return true; }
        if (k == (Keys.Control | Keys.Shift | Keys.Tab)) { MostrarPagina(ordemAbas[(naOrdem + ordemAbas.Length - 1) % ordemAbas.Length]); return true; }

        if (pagina == PgHistorico || pagina == PgSalvos)
        {
            ListaCartoes l = pagina == PgHistorico ? listaHist : listaSalvos;
            if (pagina == PgSalvos && editando && k == (Keys.Control | Keys.V) &&
                Clipboard.ContainsImage() && !Clipboard.ContainsText())
            {
                ColarImagemSalvo();
                return true;
            }
            AplicarBuscaPendente(k);
            switch (k)
            {
                case Keys.Control | Keys.S:
                    if (pagina == PgHistorico) SalvarImagemComo();
                    return true;
                case Keys.Control | Keys.E:
                    if (pagina == PgHistorico) EditarImagem();
                    return true;
                case Keys.Enter:
                    if (pagina == PgHistorico) { Item it = ItemHistAtual(); if (it != null) Escolher(it); }
                    else { Salvo s = SalvoAtual(); if (s != null) Escolher(Envio(s)); }
                    return true;
                case Keys.Down:
                    if (l.SelectedIndex < l.Items.Count - 1) l.SelectedIndex++;
                    return true;
                case Keys.Up:
                    if (l.SelectedIndex > 0) l.SelectedIndex--;
                    return true;
                case Keys.Shift | Keys.Delete:
                    if (pagina == PgHistorico) ApagarHistorico(); else ApagarSalvo();
                    return true;
                case Keys.F2:
                    if (pagina == PgSalvos) { Salvo s = SalvoAtual(); if (s != null) ComecarEdicao(s); }
                    return true;
            }
            if (k == Keys.Delete && l.Focused)
            {
                if (pagina == PgHistorico) ApagarHistorico(); else ApagarSalvo();
                return true;
            }
        }
        else if (pagina == PgEmotes)
        {
            bool textoNaBusca = busca.Focused && busca.TextLength > 0;
            AplicarBuscaPendente(k);
            switch (k)
            {
                case Keys.Enter: grade.EscolherAtual(); return true;
                case Keys.Down:  grade.Mover(0, 1); return true;
                case Keys.Up:    grade.Mover(0, -1); return true;
                case Keys.Right: if (textoNaBusca) break; grade.Mover(1, 0); return true;
                case Keys.Left:  if (textoNaBusca) break; grade.Mover(-1, 0); return true;
            }
        }
        return base.ProcessCmdKey(ref msg, k);
    }

    // Enter ou seta logo depois de digitar: filtra antes de agir
    void AplicarBuscaPendente(Keys k)
    {
        if (!esperaBusca.Enabled) return;
        if (k == Keys.Enter || k == Keys.Down || k == Keys.Up || k == Keys.Left || k == Keys.Right)
        {
            esperaBusca.Stop();
            Filtrar();
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        AtualizarDicaBusca();
#if !TESTE
        Activate();
#endif
        if (pagina != PgConfig && pagina != PgOtimizacao) busca.Focus();
    }

#if TESTE
    protected override bool ShowWithoutActivation { get { return true; } }
#endif

    // Fecha ao clicar fora, como o Win + V original
    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (gravando < 0 && !dialogoAberto) Fechar();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (editando) SalvarEdicao();
        PararGravacao();
        nucleo.TeclaGravada -= TeclaGravada;
        if (relogioOtim != null) { relogioOtim.Stop(); relogioOtim.Dispose(); relogioOtim = null; }
        ModoJogo.Mudou -= AtualizarOtimizacao;
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (previaImagem != null && previaImagem.Image != null)
            {
                previaImagem.Image.Dispose();
                previaImagem.Image = null;
            }
            if (dicas != null) dicas.Dispose();
            if (esperaBusca != null) esperaBusca.Dispose();
            if (botoesCat != null)
                foreach (Label b in botoesCat)
                    if (b != null && b.Image != null) { b.Image.Dispose(); b.Image = null; }
            if (statusIcone != null && statusIcone.Image != null) { statusIcone.Image.Dispose(); statusIcone.Image = null; }
            EmojiCor.Liberar();
            Emotes.Liberar();
        }
        base.Dispose(disposing);
    }
}

// ---------------------------------------------------------------------
// 8b. EDITOR DE IMAGEM: abre em tela cheia a partir do historico
// ---------------------------------------------------------------------
enum Ferramenta { Mover, Lapis, Marca, Borracha, Borrar, BorrarArea, Seta, Retangulo, Elipse, Texto, Recortar }

// Os pixels e o desfazer, sem nada de tela: da para testar sem abrir janela.
// Tudo e desenhado direto na imagem, entao o que foi borrado ou apagado deixa
// de existir no arquivo final, em vez de ficar escondido embaixo de uma camada.
class Quadro : IDisposable
{
    const long LimiteDesfazer = 256L * 1024 * 1024;   // processo de 32 bits: nao passa disso
    const int  LimitePassos   = 60;

    // Um passo guarda so a area que mudou. Desfazer e refazer trocam os
    // pixels guardados pelos que estao na imagem.
    class Passo
    {
        public Rectangle Area;
        public Bitmap    Pixels;
        public bool      Inteiro;   // recorte: guarda a imagem toda
        public int       Versao;
        public long Bytes { get { return (long)Pixels.Width * Pixels.Height * 4; } }
    }

    public Bitmap Imagem;
    Bitmap antes;       // ultimo estado confirmado
    Bitmap borrada;     // copia borrada da imagem, feita so quando alguem borra
    readonly List<Passo> desfazer = new List<Passo>();
    readonly List<Passo> refazer  = new List<Passo>();
    int versao, versaoSalva, contador;

    // Traco em andamento
    Ferramenta tipo;
    bool emTraco;
    Pen caneta;
    TextureBrush textura;
    PointF inicio, ultimo;
    readonly List<PointF> pontos = new List<PointF>();
    Rectangle tocado, desenhado;   // tudo o que o traco mexeu / o ultimo redesenho

    public Quadro(Image origem)
    {
        Imagem = NovaCopia(origem);
        antes  = NovaCopia(Imagem);
    }

    public int  Largura     { get { return Imagem.Width; } }
    public int  Altura      { get { return Imagem.Height; } }
    public bool Alterado    { get { return versao != versaoSalva; } }
    public bool PodeDesfazer { get { return desfazer.Count > 0; } }
    public bool PodeRefazer  { get { return refazer.Count > 0; } }
    public void MarcarSalvo() { versaoSalva = versao; }
    public int  Versao { get { return versao; } }
    public void EsquecerRefazer() { Soltar(refazer); }
    Rectangle Limites { get { return new Rectangle(0, 0, Imagem.Width, Imagem.Height); } }

    static Bitmap NovaCopia(Image img)
    {
        Bitmap b = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(b))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(img, new Rectangle(0, 0, img.Width, img.Height));
        }
        return b;
    }

    static Bitmap Recorte(Bitmap de, Rectangle r)
    {
        Bitmap b = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(b))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(de, new Rectangle(0, 0, r.Width, r.Height), r, GraphicsUnit.Pixel);
        }
        return b;
    }

    static void Colar(Bitmap em, Bitmap pixels, Rectangle r)
    {
        using (Graphics g = Graphics.FromImage(em))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(pixels, r, new Rectangle(0, 0, r.Width, r.Height), GraphicsUnit.Pixel);
        }
    }

    static void CopiarArea(Bitmap de, Bitmap em, Rectangle r)
    {
        using (Graphics g = Graphics.FromImage(em))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(de, r, r, GraphicsUnit.Pixel);
        }
    }

    Graphics Pintor()
    {
        Graphics g = Graphics.FromImage(Imagem);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        return g;
    }

    // ---- Tracos ----
    public void ComecarTraco(Ferramenta f, Color cor, int espessura, PointF p)
    {
        if (emTraco) CancelarTraco();
        tipo    = f;
        inicio  = ultimo = p;
        tocado  = desenhado = Rectangle.Empty;
        emTraco = true;
        pontos.Clear();
        pontos.Add(p);

        if (f == Ferramenta.Borrar || f == Ferramenta.BorrarArea) textura = new TextureBrush(Borrada());

        int largura = f == Ferramenta.Marca ? Math.Max(10, espessura * 3) : espessura;
        if (f == Ferramenta.Marca) cor = Color.FromArgb(105, cor);
        if (f == Ferramenta.Borracha) cor = Color.Transparent;
        caneta = f == Ferramenta.Borrar ? new Pen(textura, largura) : new Pen(cor, largura);
        caneta.StartCap = caneta.EndCap = LineCap.Round;
        caneta.LineJoin = LineJoin.Round;

        if (f == Ferramenta.Seta)
        {
            caneta.StartCap = LineCap.Round;
            using (AdjustableArrowCap ponta = new AdjustableArrowCap(3.5f, 4.5f, true)) caneta.CustomEndCap = ponta;
        }

        if (f == Ferramenta.Lapis || f == Ferramenta.Borracha || f == Ferramenta.Borrar) Ponto(p);
        else MoverTraco(p);
    }

    public Rectangle MoverTraco(PointF p)
    {
        if (!emTraco) return Rectangle.Empty;
        Rectangle area;
        if (tipo == Ferramenta.Lapis || tipo == Ferramenta.Borracha || tipo == Ferramenta.Borrar)
        {
            using (Graphics g = Pintor())
            {
                Preparar(g);
                g.DrawLine(caneta, ultimo, p);
            }
            area = Caixa(ultimo, p, caneta.Width);
            Marcar(area);
        }
        else
        {
            pontos.Add(p);
            area = Redesenhar(p);
        }
        ultimo = p;
        return area;
    }

    // Marca-texto e formas sao refeitos do zero a cada movimento: o marca-texto
    // e transparente e escureceria onde o traco passa por cima dele mesmo.
    Rectangle Redesenhar(PointF p)
    {
        Rectangle anterior = desenhado;
        if (!anterior.IsEmpty) CopiarArea(antes, Imagem, anterior);

        float folga = caneta.Width;
        if (tipo == Ferramenta.Seta) folga = caneta.Width * 6;
        Rectangle nova;
        using (Graphics g = Pintor())
        {
            switch (tipo)
            {
                case Ferramenta.Marca:
                    if (pontos.Count > 1) g.DrawLines(caneta, pontos.ToArray());
                    nova = CaixaDe(pontos, folga);
                    break;
                case Ferramenta.Seta:
                    if (Distancia(inicio, p) >= 2) g.DrawLine(caneta, inicio, p);
                    nova = Caixa(inicio, p, folga);
                    break;
                case Ferramenta.Retangulo:
                    RectangleF r = Retangulo(inicio, p);
                    if (r.Width >= 1 && r.Height >= 1) g.DrawRectangle(caneta, r.X, r.Y, r.Width, r.Height);
                    nova = Caixa(inicio, p, folga);
                    break;
                default:   // BorrarArea
                    g.FillRectangle(textura, Retangulo(inicio, p));
                    nova = Caixa(inicio, p, 2);
                    break;
            }
        }
        desenhado = Rectangle.Intersect(nova, Limites);
        Marcar(desenhado);
        return anterior.IsEmpty ? desenhado : Rectangle.Union(anterior, desenhado);
    }

    // A borracha troca os pixels em vez de somar: deixa a area transparente
    void Preparar(Graphics g)
    {
        if (tipo != Ferramenta.Borracha) return;
        g.SmoothingMode = SmoothingMode.None;
        g.CompositingMode = CompositingMode.SourceCopy;
    }

    // Um clique sem arrastar tambem marca
    void Ponto(PointF p)
    {
        float d = caneta.Width;
        using (Graphics g = Pintor())
        {
            Preparar(g);
            using (Brush b = tipo == Ferramenta.Borrar ? (Brush)textura.Clone() : new SolidBrush(caneta.Color))
                g.FillEllipse(b, p.X - d / 2, p.Y - d / 2, d, d);
        }
        Marcar(Caixa(p, p, d));
    }

    void Marcar(Rectangle r)
    {
        r = Rectangle.Intersect(r, Limites);
        if (r.Width <= 0 || r.Height <= 0) return;
        tocado = tocado.IsEmpty ? r : Rectangle.Union(tocado, r);
    }

    public void TerminarTraco()
    {
        if (!emTraco) return;
        Rectangle area = tocado;
        bool vazio = tipo != Ferramenta.Lapis && tipo != Ferramenta.Borracha && tipo != Ferramenta.Borrar &&
                     tipo != Ferramenta.Marca && Distancia(inicio, ultimo) < 2;
        FecharTraco();
        if (vazio) { if (!area.IsEmpty) CopiarArea(antes, Imagem, area); return; }
        Confirmar(area);
    }

    public void CancelarTraco()
    {
        if (!emTraco) return;
        Rectangle area = tocado;
        FecharTraco();
        if (!area.IsEmpty) CopiarArea(antes, Imagem, area);
    }

    void FecharTraco()
    {
        emTraco = false;
        if (caneta != null)  { caneta.Dispose(); caneta = null; }
        if (textura != null) { textura.Dispose(); textura = null; }
        pontos.Clear();
    }

    static float Distancia(PointF a, PointF b)
    {
        float x = a.X - b.X, y = a.Y - b.Y;
        return (float)Math.Sqrt(x * x + y * y);
    }

    public static RectangleF Retangulo(PointF a, PointF b)
    {
        return RectangleF.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
    }

    static Rectangle Caixa(PointF a, PointF b, float folga)
    {
        RectangleF r = Retangulo(a, b);
        r.Inflate(folga / 2 + 2, folga / 2 + 2);
        return Rectangle.FromLTRB((int)Math.Floor(r.Left), (int)Math.Floor(r.Top), (int)Math.Ceiling(r.Right), (int)Math.Ceiling(r.Bottom));
    }

    static Rectangle CaixaDe(List<PointF> ps, float folga)
    {
        Rectangle r = Caixa(ps[0], ps[0], folga);
        foreach (PointF p in ps) r = Rectangle.Union(r, Caixa(p, p, folga));
        return r;
    }

    // Reduz bastante e amplia de volta. O tamanho do bloco cresce com a imagem
    // para um print 4K ficar tao ilegivel quanto um Full HD.
    Bitmap Borrada()
    {
        if (borrada != null) return borrada;
        int w = Imagem.Width, h = Imagem.Height;
        int passo = Math.Max(10, Math.Max(w, h) / 150);
        int pw = Math.Max(1, w / passo), ph = Math.Max(1, h / passo);

        using (ImageAttributes borda = new ImageAttributes())
        using (Bitmap pequena = new Bitmap(pw, ph, PixelFormat.Format32bppPArgb))
        {
            borda.SetWrapMode(WrapMode.TileFlipXY);   // sem isso as beiradas escurecem
            using (Graphics g = Graphics.FromImage(pequena))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode   = PixelOffsetMode.HighQuality;
                g.DrawImage(Imagem, new Rectangle(0, 0, pw, ph), 0, 0, w, h, GraphicsUnit.Pixel, borda);
            }
            Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode   = PixelOffsetMode.HighQuality;
                g.DrawImage(pequena, new Rectangle(0, 0, w, h), 0, 0, pw, ph, GraphicsUnit.Pixel, borda);
            }
            borrada = b;
        }
        return borrada;
    }

    void SoltarBorrada()
    {
        if (borrada != null) { borrada.Dispose(); borrada = null; }
    }

    // ---- Texto, imagem por cima e recorte ----
    public void Escrever(string texto, Font fonte, Color cor, PointF onde)
    {
        if (string.IsNullOrEmpty(texto)) return;
        using (Graphics g = Pintor())
        {
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            SizeF t = g.MeasureString(texto, fonte);
            g.DrawString(texto, fonte, Tema.Pincel(cor), onde);
            Confirmar(Caixa(onde, new PointF(onde.X + t.Width, onde.Y + t.Height), 4));
        }
    }

    public void Estampar(Image img, RectangleF onde)
    {
        using (Graphics g = Pintor())
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(img, onde);
        }
        Confirmar(Caixa(onde.Location, new PointF(onde.Right, onde.Bottom), 2));
    }

    public bool Recortar(Rectangle r)
    {
        r = Rectangle.Intersect(r, Limites);
        if (r.Width < 2 || r.Height < 2) return false;

        Passo p = new Passo();
        p.Inteiro = true;
        p.Pixels  = Imagem;
        p.Versao  = versao;
        Imagem = Recorte(p.Pixels, r);
        antes.Dispose();
        antes = NovaCopia(Imagem);
        Registrar(p);
        return true;
    }

    // ---- Desfazer ----
    void Confirmar(Rectangle area)
    {
        area = Rectangle.Intersect(area, Limites);
        if (area.Width <= 0 || area.Height <= 0) return;

        Passo p = new Passo();
        p.Area   = area;
        p.Pixels = Recorte(antes, area);
        p.Versao = versao;
        CopiarArea(Imagem, antes, area);
        Registrar(p);
    }

    void Registrar(Passo p)
    {
        desfazer.Add(p);
        Soltar(refazer);
        versao = ++contador;
        SoltarBorrada();

        long total = 0;
        foreach (Passo d in desfazer) total += d.Bytes;
        while (desfazer.Count > 1 && (desfazer.Count > LimitePassos || total > LimiteDesfazer))
        {
            total -= desfazer[0].Bytes;
            desfazer[0].Pixels.Dispose();
            desfazer.RemoveAt(0);
        }
    }

    static void Soltar(List<Passo> lista)
    {
        foreach (Passo p in lista) p.Pixels.Dispose();
        lista.Clear();
    }

    public bool Desfazer() { return Trocar(desfazer, refazer); }
    public bool Refazer()  { return Trocar(refazer, desfazer); }

    bool Trocar(List<Passo> de, List<Passo> para)
    {
        if (de.Count == 0) return false;
        Passo p = de[de.Count - 1];
        de.RemoveAt(de.Count - 1);

        if (p.Inteiro)
        {
            Bitmap atual = Imagem;
            Imagem   = p.Pixels;
            p.Pixels = atual;
            antes.Dispose();
            antes = NovaCopia(Imagem);
        }
        else
        {
            Bitmap atual = Recorte(Imagem, p.Area);
            Colar(Imagem, p.Pixels, p.Area);
            Colar(antes, p.Pixels, p.Area);
            p.Pixels.Dispose();
            p.Pixels = atual;
        }

        int v = versao;
        versao   = p.Versao;
        p.Versao = v;
        para.Add(p);
        SoltarBorrada();
        return true;
    }

    public void Dispose()
    {
        FecharTraco();
        Soltar(desfazer);
        Soltar(refazer);
        SoltarBorrada();
        if (antes != null)  { antes.Dispose(); antes = null; }
        if (Imagem != null) { Imagem.Dispose(); Imagem = null; }
    }
}

// ---- Objetos do editor ----
// Texto, imagem por cima, rabisco, seta, forma e borrao ficam soltos por cima
// da imagem de fundo ate copiar ou salvar: da para pegar de novo, mover,
// mudar o tamanho, recortar e trocar a cor quantas vezes quiser.
static class Geo
{
    public static float Distancia(PointF a, PointF b)
    {
        float x = a.X - b.X, y = a.Y - b.Y;
        return (float)Math.Sqrt(x * x + y * y);
    }

    public static float DistSegmento(PointF p, PointF a, PointF b)
    {
        float vx = b.X - a.X, vy = b.Y - a.Y;
        float l = vx * vx + vy * vy;
        if (l < 0.0001f) return Distancia(p, a);
        float t = Math.Max(0, Math.Min(1, ((p.X - a.X) * vx + (p.Y - a.Y) * vy) / l));
        return Distancia(p, new PointF(a.X + t * vx, a.Y + t * vy));
    }

    public static float DistLinha(List<PointF> ps, PointF p)
    {
        if (ps.Count == 1) return Distancia(p, ps[0]);
        float m = float.MaxValue;
        for (int i = 1; i < ps.Count; i++) m = Math.Min(m, DistSegmento(p, ps[i - 1], ps[i]));
        return m;
    }

    public static RectangleF Limites(List<PointF> ps, float folga)
    {
        float l = ps[0].X, t = ps[0].Y, r = l, b = t;
        foreach (PointF p in ps)
        {
            l = Math.Min(l, p.X); t = Math.Min(t, p.Y);
            r = Math.Max(r, p.X); b = Math.Max(b, p.Y);
        }
        return RectangleF.FromLTRB(l - folga, t - folga, r + folga, b + folga);
    }

    // 0 a 7 no sentido do relogio a partir do canto de cima a esquerda: os pares sao cantos
    public static PointF[] Alcas(RectangleF r)
    {
        float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        return new[]
        {
            new PointF(r.Left, r.Top), new PointF(cx, r.Top), new PointF(r.Right, r.Top), new PointF(r.Right, cy),
            new PointF(r.Right, r.Bottom), new PointF(cx, r.Bottom), new PointF(r.Left, r.Bottom), new PointF(r.Left, cy)
        };
    }

    public static bool Canto(int alca) { return alca >= 0 && alca < 8 && alca % 2 == 0; }

    // Retangulo puxado por uma alca. Canto com proporcao: o canto oposto fica parado.
    public static RectangleF Puxar(RectangleF r, int alca, PointF p, bool proporcao, float minimo)
    {
        if (proporcao && Canto(alca) && r.Width > 0 && r.Height > 0)
        {
            PointF a = Alcas(r)[(alca + 4) % 8];
            float esc = Math.Max(Math.Abs(p.X - a.X) / r.Width, Math.Abs(p.Y - a.Y) / r.Height);
            esc = Math.Max(esc, minimo / Math.Min(r.Width, r.Height));
            float w = r.Width * esc, h = r.Height * esc;
            bool direita = alca == 2 || alca == 4, baixo = alca == 4 || alca == 6;
            return new RectangleF(direita ? a.X : a.X - w, baixo ? a.Y : a.Y - h, w, h);
        }
        float l = r.Left, t = r.Top, d = r.Right, b = r.Bottom;
        if (alca == 0 || alca == 6 || alca == 7) l = Math.Min(p.X, d - minimo);
        if (alca == 2 || alca == 3 || alca == 4) d = Math.Max(p.X, l + minimo);
        if (alca == 0 || alca == 1 || alca == 2) t = Math.Min(p.Y, b - minimo);
        if (alca == 4 || alca == 5 || alca == 6) b = Math.Max(p.Y, t + minimo);
        return RectangleF.FromLTRB(l, t, d, b);
    }

    // Rabisco puxado por um canto: cresce e encolhe sem entortar
    public static List<PointF> Esticar(List<PointF> ps, float espessura, int alca, PointF p)
    {
        RectangleF de = Limites(ps, espessura / 2);
        RectangleF para = Puxar(de, alca, p, true, espessura + 4);
        float esc = de.Width > 0 ? para.Width / de.Width : 1;
        PointF a = Alcas(de)[(alca + 4) % 8];
        List<PointF> r = new List<PointF>(ps.Count);
        foreach (PointF q in ps) r.Add(new PointF(a.X + (q.X - a.X) * esc, a.Y + (q.Y - a.Y) * esc));
        return r;
    }

    public static GraphicsPath Arredondado(RectangleF r, float raio)
    {
        GraphicsPath p = new GraphicsPath();
        float d = Math.Min(raio * 2, Math.Min(r.Width, r.Height));
        if (d < 1) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

abstract class Camada
{
    public static readonly int[] Todas  = { 0, 2, 4, 6, 1, 3, 5, 7 };   // cantos primeiro: ganham quando o objeto e pequeno
    public static readonly int[] Cantos = { 0, 2, 4, 6 };
    public static readonly int[] Pontas = { 8, 9 };

    public abstract string Nome { get; }
    public abstract RectangleF Moldura { get; }                     // onde ficam as alcas
    public virtual RectangleF Caixa { get { return Moldura; } }    // tudo o que o desenho ocupa
    public virtual int[] Alcas { get { return Todas; } }
    public virtual PointF Alca(int i) { return Geo.Alcas(Moldura)[i]; }
    public abstract void Desenhar(Graphics g);                      // em coordenadas da imagem
    public abstract bool Acerta(PointF p, float folga);
    public abstract void Mover(float dx, float dy);
    public abstract void Puxar(Camada inicio, int alca, PointF p, bool shift);   // a partir do estado de quando comecou a puxar
    public virtual Camada Copia() { return (Camada)MemberwiseClone(); }
}

class CamadaImagem : Camada
{
    public Bitmap Origem;          // nunca muda: girar e espelhar criam outra
    public RectangleF Fonte;       // parte da origem que aparece (o recorte)
    public RectangleF Destino;     // onde aparece
    public float Opacidade = 1;

    public CamadaImagem(Bitmap origem, RectangleF destino)
    {
        Origem  = origem;
        Fonte   = new RectangleF(0, 0, origem.Width, origem.Height);
        Destino = destino;
    }

    public override string Nome { get { return "Imagem"; } }
    public override RectangleF Moldura { get { return Destino; } }

    public bool Recortada
    {
        get { return Fonte.X > 0.5f || Fonte.Y > 0.5f || Fonte.Right < Origem.Width - 0.5f || Fonte.Bottom < Origem.Height - 0.5f; }
    }

    public override void Desenhar(Graphics g)
    {
        PointF[] d = { Destino.Location, new PointF(Destino.Right, Destino.Top), new PointF(Destino.Left, Destino.Bottom) };
        PixelOffsetMode antes = g.PixelOffsetMode;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        using (ImageAttributes a = new ImageAttributes())
        {
            a.SetWrapMode(WrapMode.TileFlipXY);   // sem isso a beirada escurece
            if (Opacidade < 0.999f)
            {
                ColorMatrix m = new ColorMatrix();
                m.Matrix33 = Opacidade;
                a.SetColorMatrix(m);
            }
            g.DrawImage(Origem, d, Fonte, GraphicsUnit.Pixel, a);
        }
        g.PixelOffsetMode = antes;
    }

    public override bool Acerta(PointF p, float folga)
    {
        RectangleF r = Destino;
        r.Inflate(folga / 2, folga / 2);
        return r.Contains(p);
    }

    public override void Mover(float dx, float dy) { Destino.Offset(dx, dy); }

    // Como no Canva: os cantos mudam o tamanho (Shift deixa esticar) e as laterais recortam
    public override void Puxar(Camada inicio, int alca, PointF p, bool shift)
    {
        CamadaImagem o = (CamadaImagem)inicio;
        Fonte = o.Fonte;
        Destino = o.Destino;
        if (Geo.Canto(alca)) { Destino = Geo.Puxar(o.Destino, alca, p, !shift, 8); return; }

        const float minimo = 8;
        RectangleF d = o.Destino, f = o.Fonte;
        float ex = d.Width / f.Width, ey = d.Height / f.Height;
        switch (alca)
        {
            case 7:
            {
                float x = Math.Max(d.Left - f.Left * ex, Math.Min(p.X, d.Right - minimo));
                Fonte   = RectangleF.FromLTRB(Math.Max(0, f.Left + (x - d.Left) / ex), f.Top, f.Right, f.Bottom);
                Destino = RectangleF.FromLTRB(x, d.Top, d.Right, d.Bottom);
                break;
            }
            case 3:
            {
                float x = Math.Min(d.Right + (Origem.Width - f.Right) * ex, Math.Max(p.X, d.Left + minimo));
                Fonte   = RectangleF.FromLTRB(f.Left, f.Top, Math.Min(Origem.Width, f.Right + (x - d.Right) / ex), f.Bottom);
                Destino = RectangleF.FromLTRB(d.Left, d.Top, x, d.Bottom);
                break;
            }
            case 1:
            {
                float y = Math.Max(d.Top - f.Top * ey, Math.Min(p.Y, d.Bottom - minimo));
                Fonte   = RectangleF.FromLTRB(f.Left, Math.Max(0, f.Top + (y - d.Top) / ey), f.Right, f.Bottom);
                Destino = RectangleF.FromLTRB(d.Left, y, d.Right, d.Bottom);
                break;
            }
            case 5:
            {
                float y = Math.Min(d.Bottom + (Origem.Height - f.Bottom) * ey, Math.Max(p.Y, d.Top + minimo));
                Fonte   = RectangleF.FromLTRB(f.Left, f.Top, f.Right, Math.Min(Origem.Height, f.Bottom + (y - d.Bottom) / ey));
                Destino = RectangleF.FromLTRB(d.Left, d.Top, d.Right, y);
                break;
            }
        }
    }

    // Gira 90 graus no sentido do relogio, em volta do centro
    public Bitmap Girar()
    {
        Bitmap nova = new Bitmap(Origem);
        nova.RotateFlip(RotateFlipType.Rotate90FlipNone);
        int h = Origem.Height;
        Fonte = new RectangleF(h - Fonte.Bottom, Fonte.X, Fonte.Height, Fonte.Width);
        float cx = Destino.X + Destino.Width / 2, cy = Destino.Y + Destino.Height / 2;
        Destino = new RectangleF(cx - Destino.Height / 2, cy - Destino.Width / 2, Destino.Height, Destino.Width);
        Origem = nova;
        return nova;
    }

    public Bitmap Espelhar()
    {
        Bitmap nova = new Bitmap(Origem);
        nova.RotateFlip(RotateFlipType.RotateNoneFlipX);
        Fonte = new RectangleF(Origem.Width - Fonte.Right, Fonte.Y, Fonte.Width, Fonte.Height);
        Origem = nova;
        return nova;
    }

    // Desfaz o recorte sem mudar o tamanho de quem ja aparece
    public void MostrarTudo()
    {
        float ex = Destino.Width / Fonte.Width, ey = Destino.Height / Fonte.Height;
        Destino = new RectangleF(Destino.X - Fonte.X * ex, Destino.Y - Fonte.Y * ey, Origem.Width * ex, Origem.Height * ey);
        Fonte = new RectangleF(0, 0, Origem.Width, Origem.Height);
    }

    public void TamanhoReal()
    {
        float cx = Destino.X + Destino.Width / 2, cy = Destino.Y + Destino.Height / 2;
        Destino = new RectangleF(cx - Fonte.Width / 2, cy - Fonte.Height / 2, Fonte.Width, Fonte.Height);
    }
}

class CamadaTexto : Camada
{
    public string Texto = "";
    public string Familia = "Segoe UI Semibold";
    public float Tamanho = 40;
    public FontStyle Estilo = FontStyle.Regular;
    public Color Cor = Color.White;
    public Color Fundo = Color.Empty;       // vazio = sem fundo
    public Color Contorno = Color.Empty;    // vazio = sem contorno
    public StringAlignment Alinhamento = StringAlignment.Near;
    public PointF Pos;

    // Medidas guardadas: so mudam quando o texto ou a letra mudam
    string chave;
    float[] larguras;
    float largura, alturaLinha;

    static readonly Dictionary<string, FontFamily> familias = new Dictionary<string, FontFamily>();
    static Bitmap folha;
    static Graphics medidor;
    static StringFormat formato;

    public static FontFamily AcharFamilia(string nome)
    {
        FontFamily f;
        if (familias.TryGetValue(nome, out f)) return f;
        try { f = new FontFamily(nome); }
        catch (ArgumentException) { f = new FontFamily(System.Drawing.Text.GenericFontFamilies.SansSerif); }
        familias[nome] = f;
        return f;
    }

    static StringFormat Formato
    {
        get
        {
            if (formato == null)
            {
                formato = (StringFormat)StringFormat.GenericTypographic.Clone();
                formato.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
            }
            return formato;
        }
    }

    // Tem fonte que nao vem em todos os estilos (so negrito, por exemplo)
    public FontStyle EstiloUsado(FontFamily f)
    {
        if (f.IsStyleAvailable(Estilo)) return Estilo;
        FontStyle linhas = Estilo & (FontStyle.Underline | FontStyle.Strikeout);
        foreach (FontStyle s in new[] { FontStyle.Regular, FontStyle.Bold, FontStyle.Italic, FontStyle.Bold | FontStyle.Italic })
            if (f.IsStyleAvailable(s | linhas)) return s | linhas;
        return Estilo;
    }

    public float Folga { get { return Tamanho * 0.28f; } }

    string[] Linhas() { return (Texto.Length == 0 ? " " : Texto).Replace("\r\n", "\n").Split('\n'); }

    void Medir()
    {
        string k = Texto + "\u0001" + Familia + "\u0001" + Tamanho.ToString(CultureInfo.InvariantCulture) + "\u0001" + (int)Estilo;
        if (k == chave) return;
        FontFamily f = AcharFamilia(Familia);
        FontStyle s = EstiloUsado(f);
        if (medidor == null)
        {
            folha = new Bitmap(1, 1);
            medidor = Graphics.FromImage(folha);
            medidor.PageUnit = GraphicsUnit.Pixel;
        }
        string[] ls = Linhas();
        float[] w = new float[ls.Length];
        float maior = 0;
        using (Font fonte = new Font(f, Tamanho, s, GraphicsUnit.Pixel))
            for (int i = 0; i < ls.Length; i++)
            {
                w[i] = ls[i].Length == 0 ? 0 : medidor.MeasureString(ls[i], fonte, PointF.Empty, Formato).Width;
                maior = Math.Max(maior, w[i]);
            }
        larguras = w;
        largura = Math.Max(maior, Tamanho * 0.3f);
        alturaLinha = Tamanho * f.GetLineSpacing(s) / f.GetEmHeight(s);
        chave = k;
    }

    public override string Nome { get { return "Texto"; } }

    public override RectangleF Moldura
    {
        get
        {
            Medir();
            float f = Folga;
            return new RectangleF(Pos.X, Pos.Y, largura + f * 2, alturaLinha * larguras.Length + f * 2);
        }
    }

    public override int[] Alcas { get { return Cantos; } }

    public GraphicsPath Caminho()
    {
        Medir();
        FontFamily f = AcharFamilia(Familia);
        FontStyle s = EstiloUsado(f);
        string[] ls = Linhas();
        float folga = Folga;
        GraphicsPath p = new GraphicsPath();
        for (int i = 0; i < ls.Length; i++)
        {
            if (ls[i].Length == 0) continue;
            float x = Pos.X + folga;
            if (Alinhamento == StringAlignment.Center) x += (largura - larguras[i]) / 2;
            else if (Alinhamento == StringAlignment.Far) x += largura - larguras[i];
            p.AddString(ls[i], f, (int)s, Tamanho, new PointF(x, Pos.Y + folga + i * alturaLinha), Formato);
        }
        return p;
    }

    public override void Desenhar(Graphics g)
    {
        SmoothingMode antes = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (!Fundo.IsEmpty)
            using (GraphicsPath fundo = Geo.Arredondado(Moldura, Tamanho * 0.22f))
            using (SolidBrush b = new SolidBrush(Fundo))
                g.FillPath(b, fundo);
        using (GraphicsPath p = Caminho())
        {
            if (!Contorno.IsEmpty)
                using (Pen c = new Pen(Contorno, Math.Max(1, Tamanho * 0.14f)))
                {
                    c.LineJoin = LineJoin.Round;
                    g.DrawPath(c, p);
                }
            using (SolidBrush b = new SolidBrush(Cor)) g.FillPath(b, p);
        }
        g.SmoothingMode = antes;
    }

    public override bool Acerta(PointF p, float folga)
    {
        RectangleF r = Moldura;
        r.Inflate(folga / 2, folga / 2);
        return r.Contains(p);
    }

    public override void Mover(float dx, float dy) { Pos = new PointF(Pos.X + dx, Pos.Y + dy); }

    // Os cantos aumentam e diminuem a letra; o canto oposto fica parado
    public override void Puxar(Camada inicio, int alca, PointF p, bool shift)
    {
        CamadaTexto o = (CamadaTexto)inicio;
        RectangleF r0 = o.Moldura;
        RectangleF r = Geo.Puxar(r0, alca, p, true, 8);
        Tamanho = Math.Max(6, Math.Min(800, o.Tamanho * r.Width / r0.Width));
        PointF a = Geo.Alcas(r0)[(alca + 4) % 8];
        RectangleF m = Moldura;
        bool direita = alca == 2 || alca == 4, baixo = alca == 4 || alca == 6;
        Pos = new PointF(direita ? a.X : a.X - m.Width, baixo ? a.Y : a.Y - m.Height);
    }

    public Font FonteNaTela(float zoom)
    {
        FontFamily f = AcharFamilia(Familia);
        return new Font(f, Math.Max(2, Tamanho * zoom), EstiloUsado(f), GraphicsUnit.Pixel);
    }
}

class CamadaForma : Camada
{
    public Ferramenta Tipo;   // Seta, Retangulo ou Elipse
    public PointF A, B;
    public Color Cor;
    public float Espessura;
    public bool Preenchida;

    public override string Nome { get { return Tipo == Ferramenta.Seta ? "Seta" : Tipo == Ferramenta.Elipse ? "C\u00edrculo" : "Ret\u00e2ngulo"; } }
    public override RectangleF Moldura { get { return Quadro.Retangulo(A, B); } }

    public override RectangleF Caixa
    {
        get
        {
            RectangleF r = Moldura;
            float f = Espessura * (Tipo == Ferramenta.Seta ? 4 : 1) + 2;
            r.Inflate(f, f);
            return r;
        }
    }

    public override int[] Alcas { get { return Tipo == Ferramenta.Seta ? Pontas : Todas; } }
    public override PointF Alca(int i) { return i == 8 ? A : i == 9 ? B : base.Alca(i); }
    public bool Valida { get { return Geo.Distancia(A, B) >= 2; } }

    public override void Desenhar(Graphics g)
    {
        SmoothingMode antes = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        RectangleF r = Moldura;
        using (Pen p = new Pen(Cor, Espessura))
        {
            p.LineJoin = LineJoin.Round;
            p.StartCap = p.EndCap = LineCap.Round;
            if (Tipo == Ferramenta.Seta)
            {
                if (Valida)
                    using (AdjustableArrowCap ponta = new AdjustableArrowCap(3.5f, 4.5f, true))
                    {
                        p.CustomEndCap = ponta;
                        g.DrawLine(p, A, B);
                    }
            }
            else if (Preenchida)
            {
                using (SolidBrush b = new SolidBrush(Cor))
                    if (Tipo == Ferramenta.Elipse) g.FillEllipse(b, r);
                    else g.FillRectangle(b, r);
            }
            else if (r.Width >= 1 && r.Height >= 1)
            {
                if (Tipo == Ferramenta.Elipse) g.DrawEllipse(p, r);
                else g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
            }
        }
        g.SmoothingMode = antes;
    }

    // Forma vazia so e pega pela borda: da para clicar no que esta dentro dela
    public override bool Acerta(PointF p, float folga)
    {
        float t = Espessura / 2 + folga;
        RectangleF r = Moldura;
        if (Tipo == Ferramenta.Seta) return Geo.DistSegmento(p, A, B) <= t || Geo.Distancia(p, B) <= Espessura * 3 + folga;
        if (Tipo == Ferramenta.Elipse)
        {
            float rx = r.Width / 2, ry = r.Height / 2;
            if (rx < 1 || ry < 1) { RectangleF f = r; f.Inflate(t, t); return f.Contains(p); }
            float dx = (p.X - r.X - rx) / rx, dy = (p.Y - r.Y - ry) / ry;
            float d = (float)Math.Sqrt(dx * dx + dy * dy);
            float menor = Math.Min(rx, ry);
            return Preenchida ? d <= 1 + t / menor : Math.Abs(d - 1) * menor <= t;
        }
        RectangleF fora = r;
        fora.Inflate(t, t);
        if (!fora.Contains(p)) return false;
        if (Preenchida) return true;
        RectangleF dentro = r;
        dentro.Inflate(-t, -t);
        return dentro.Width <= 0 || dentro.Height <= 0 || !dentro.Contains(p);
    }

    public override void Mover(float dx, float dy)
    {
        A = new PointF(A.X + dx, A.Y + dy);
        B = new PointF(B.X + dx, B.Y + dy);
    }

    public override void Puxar(Camada inicio, int alca, PointF p, bool shift)
    {
        CamadaForma o = (CamadaForma)inicio;
        if (alca == 8) { A = p; B = o.B; return; }
        if (alca == 9) { B = p; A = o.A; return; }
        RectangleF r = Geo.Puxar(o.Moldura, alca, p, shift, 2);
        A = r.Location;
        B = new PointF(r.Right, r.Bottom);
    }
}

class CamadaTraco : Camada
{
    public List<PointF> Pontos = new List<PointF>();
    public Color Cor;
    public float Espessura;
    public bool Marca;   // marca-texto: transparente

    public override string Nome { get { return Marca ? "Marca-texto" : "Rabisco"; } }
    public override RectangleF Moldura { get { return Geo.Limites(Pontos, Espessura / 2); } }
    public override int[] Alcas { get { return Cantos; } }

    public override void Desenhar(Graphics g)
    {
        SmoothingMode antes = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color c = Marca ? Color.FromArgb(105, Cor) : Cor;
        if (Pontos.Count == 1)
        {
            using (SolidBrush b = new SolidBrush(c))
                g.FillEllipse(b, Pontos[0].X - Espessura / 2, Pontos[0].Y - Espessura / 2, Espessura, Espessura);
        }
        else
        {
            // Uma linha so: o marca-texto nao escurece onde passa por cima dele mesmo
            using (Pen p = new Pen(c, Espessura))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                g.DrawLines(p, Pontos.ToArray());
            }
        }
        g.SmoothingMode = antes;
    }

    public override bool Acerta(PointF p, float folga) { return Geo.DistLinha(Pontos, p) <= Espessura / 2 + folga; }

    public override void Mover(float dx, float dy)
    {
        for (int i = 0; i < Pontos.Count; i++) Pontos[i] = new PointF(Pontos[i].X + dx, Pontos[i].Y + dy);
    }

    public override void Puxar(Camada inicio, int alca, PointF p, bool shift)
    {
        CamadaTraco o = (CamadaTraco)inicio;
        Pontos = Geo.Esticar(o.Pontos, o.Espessura, alca, p);
    }

    public override Camada Copia()
    {
        CamadaTraco c = (CamadaTraco)MemberwiseClone();
        c.Pontos = new List<PointF>(Pontos);
        return c;
    }
}

// Borra o que estiver embaixo, inclusive textos e imagens por cima
class CamadaBorrao : Camada
{
    public bool Traco;   // pincel de borrar; sem isso, e um retangulo
    public RectangleF Area;
    public List<PointF> Pontos = new List<PointF>();
    public float Espessura;

    public override string Nome { get { return "Borr\u00e3o"; } }
    public override RectangleF Moldura { get { return Traco ? Geo.Limites(Pontos, Espessura / 2) : Area; } }
    public override int[] Alcas { get { return Traco ? Cantos : Todas; } }
    public bool Valida { get { return Traco || (Area.Width >= 2 && Area.Height >= 2); } }

    public override void Desenhar(Graphics g) { }   // quem borra e o Compositor: precisa do que esta embaixo

    public override bool Acerta(PointF p, float folga)
    {
        if (Traco) return Geo.DistLinha(Pontos, p) <= Espessura / 2 + folga;
        RectangleF r = Area;
        r.Inflate(folga / 2, folga / 2);
        return r.Contains(p);
    }

    public override void Mover(float dx, float dy)
    {
        if (!Traco) { Area.Offset(dx, dy); return; }
        for (int i = 0; i < Pontos.Count; i++) Pontos[i] = new PointF(Pontos[i].X + dx, Pontos[i].Y + dy);
    }

    public override void Puxar(Camada inicio, int alca, PointF p, bool shift)
    {
        CamadaBorrao o = (CamadaBorrao)inicio;
        if (Traco) Pontos = Geo.Esticar(o.Pontos, o.Espessura, alca, p);
        else Area = Geo.Puxar(o.Area, alca, p, shift, 4);
    }

    public override Camada Copia()
    {
        CamadaBorrao c = (CamadaBorrao)MemberwiseClone();
        c.Pontos = new List<PointF>(Pontos);
        return c;
    }
}

// Junta os objetos por cima de uma imagem: na tela (com zoom) e no arquivo final
static class Compositor
{
    // Reduz bastante e amplia de volta. O bloco cresce com a imagem para um
    // print 4K ficar tao ilegivel quanto um Full HD.
    public static float PassoDoBorrao(int w, int h) { return Math.Max(10, Math.Max(w, h) / 150); }

    // escala, dx e dy levam da imagem ao alvo
    public static void Desenhar(Bitmap alvo, Graphics g, List<Camada> camadas, Camada extra, Camada pular,
                                float escala, float dx, float dy, float passo)
    {
        using (Matrix m = new Matrix(escala, 0, 0, escala, dx, dy))
        {
            int n = camadas.Count + (extra != null ? 1 : 0);
            for (int i = 0; i < n; i++)
            {
                Camada c = i < camadas.Count ? camadas[i] : extra;
                if (c == pular) continue;
                CamadaBorrao b = c as CamadaBorrao;
                if (b != null)
                {
                    g.ResetTransform();
                    Borrar(alvo, g, b, escala, dx, dy, passo * escala);
                    continue;
                }
                g.Transform = m;
                c.Desenhar(g);
            }
            g.ResetTransform();
        }
    }

    static void Borrar(Bitmap alvo, Graphics g, CamadaBorrao b, float escala, float dx, float dy, float passo)
    {
        RectangleF m = b.Moldura;
        RectangleF t = new RectangleF(m.X * escala + dx, m.Y * escala + dy, m.Width * escala, m.Height * escala);
        Rectangle r = Rectangle.FromLTRB((int)Math.Floor(t.Left), (int)Math.Floor(t.Top), (int)Math.Ceiling(t.Right), (int)Math.Ceiling(t.Bottom));
        r.Intersect(new Rectangle(0, 0, alvo.Width, alvo.Height));
        if (r.Width < 1 || r.Height < 1) return;

        int p = Math.Max(2, (int)Math.Round(passo));
        int pw = Math.Max(1, (r.Width + p - 1) / p), ph = Math.Max(1, (r.Height + p - 1) / p);
        g.Flush();
        using (ImageAttributes borda = new ImageAttributes())
        using (Bitmap pequena = new Bitmap(pw, ph, PixelFormat.Format32bppPArgb))
        using (Bitmap grande = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppPArgb))
        {
            borda.SetWrapMode(WrapMode.TileFlipXY);
            using (Graphics gp = Graphics.FromImage(pequena))
            {
                gp.InterpolationMode = InterpolationMode.HighQualityBilinear;
                gp.PixelOffsetMode   = PixelOffsetMode.HighQuality;
                gp.DrawImage(alvo, new Rectangle(0, 0, pw, ph), r.X, r.Y, r.Width, r.Height, GraphicsUnit.Pixel, borda);
            }
            using (Graphics gg = Graphics.FromImage(grande))
            {
                gg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                gg.PixelOffsetMode   = PixelOffsetMode.HighQuality;
                gg.DrawImage(pequena, new Rectangle(0, 0, r.Width, r.Height), 0, 0, pw, ph, GraphicsUnit.Pixel, borda);
            }

            GraphicsState estado = g.Save();
            if (!b.Traco)
            {
                // Substitui em vez de somar: nada do original passa, nem onde e transparente
                Rectangle dentro = Rectangle.Intersect(Rectangle.Round(t), r);
                g.CompositingMode   = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode   = PixelOffsetMode.Half;
                if (dentro.Width > 0 && dentro.Height > 0)
                    g.DrawImage(grande, dentro, new Rectangle(dentro.X - r.X, dentro.Y - r.Y, dentro.Width, dentro.Height), GraphicsUnit.Pixel);
            }
            else
            {
                using (TextureBrush tex = new TextureBrush(grande))
                {
                    tex.TranslateTransform(r.X, r.Y);
                    float w = Math.Max(1, b.Espessura * escala);
                    PointF[] ps = new PointF[b.Pontos.Count];
                    for (int i = 0; i < ps.Length; i++) ps[i] = new PointF(b.Pontos[i].X * escala + dx, b.Pontos[i].Y * escala + dy);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    if (ps.Length == 1) g.FillEllipse(tex, ps[0].X - w / 2, ps[0].Y - w / 2, w, w);
                    else
                        using (Pen pen = new Pen(tex, w))
                        {
                            pen.StartCap = pen.EndCap = LineCap.Round;
                            pen.LineJoin = LineJoin.Round;
                            g.DrawLines(pen, ps);
                        }
                }
            }
            g.Restore(estado);
        }
    }
}

// Superficie de desenho, sem piscar
class TelaEditor : Control
{
    public TelaEditor()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque | ControlStyles.Selectable, true);
        BackColor = Color.FromArgb(14, 14, 18);
    }

    // Setas e Tab ficam para o editor, em vez de trocar de controle
    protected override bool IsInputKey(Keys k) { return true; }
}

class EditorImagem : Form
{
    static readonly Color[] Cores =
    {
        Color.FromArgb(239, 68, 68), Color.FromArgb(250, 204, 21), Color.FromArgb(34, 197, 94),
        Color.FromArgb(59, 130, 246), Color.FromArgb(139, 92, 246), Color.FromArgb(236, 72, 153),
        Color.White, Color.Black
    };
    static readonly string[] NomesDasCores = { "Vermelho", "Amarelo", "Verde", "Azul", "Roxo", "Rosa", "Branco", "Preto" };
    static readonly int[] Tamanhos = { 2, 3, 4, 6, 8, 12, 16, 24, 32, 48, 64, 96 };
    static readonly int[] TamanhosDeLetra = { 8, 10, 12, 14, 16, 18, 20, 24, 28, 32, 36, 40, 48, 56, 64, 72, 80, 96, 112, 128, 160, 200, 240, 300, 400, 500, 600, 800 };

    // As que costumam vir no Windows, mostradas primeiro e com a cara delas
    static readonly string[] FontesBoas =
    {
        "Segoe UI", "Segoe UI Semibold", "Segoe UI Black", "Arial", "Arial Black", "Impact", "Bahnschrift",
        "Calibri", "Verdana", "Tahoma", "Trebuchet MS", "Franklin Gothic Medium", "Georgia", "Times New Roman",
        "Cambria", "Constantia", "Comic Sans MS", "Segoe Print", "Segoe Script", "Ink Free", "Gabriola",
        "Courier New", "Consolas"
    };

    static readonly Font LetraNegrito    = new Font("Segoe UI", 10f, FontStyle.Bold);
    static readonly Font LetraItalico    = new Font("Segoe UI", 10f, FontStyle.Italic);
    static readonly Font LetraSublinhado = new Font("Segoe UI", 10f, FontStyle.Underline);

    // Ficam guardados entre uma edicao e outra
    static Color cor = Cores[0];
    static int indiceTamanho = 3;
    static CamadaTexto modeloTexto;   // o ultimo jeito de texto usado
    static List<string> fontesInstaladas;

    // Um passo do desfazer: pixels do quadro, objetos, ou os dois (recorte)
    class Acao
    {
        public bool Pixels;
        public List<Camada> Camadas;   // o outro estado: trocado com o atual ao desfazer e refazer
        public int Versao;
    }

    enum Gesto { Nenhum, Mover, Puxar }

    readonly Quadro quadro;
    readonly TelaEditor tela;
    readonly ToolTip dicas = new ToolTip();
    readonly Label rotuloTamanho, rotuloZoom, rotuloDica, rotuloAviso;
    readonly Dictionary<Ferramenta, Label> botoes = new Dictionary<Ferramenta, Label>();
    readonly List<Label> botoesCor = new List<Label>();
    readonly Label botaoDesfazer, botaoRefazer, botaoImagem;
    readonly Panel barra;   // opcoes do objeto selecionado, flutuando em cima da tela
    readonly TextureBrush xadrez;
    readonly Icon icone;
    readonly Timer apagaAviso = new Timer();
    readonly List<Bitmap> imagens = new List<Bitmap>();   // de todos os objetos de imagem, inclusive os guardados no desfazer
    Bitmap buffer;
    int xBarra;

    Ferramenta ferramenta = Ferramenta.Lapis;
    bool saindo;

    // Objetos soltos, do fundo para a frente
    List<Camada> camadas = new List<Camada>();
    Camada selecionada, sobMouse, desenho;
    PointF inicioDesenho;

    readonly List<Acao> desfazer = new List<Acao>();
    readonly List<Acao> refazer  = new List<Acao>();
    int versao, versaoSalva, contador;

    // Vista: ponto da imagem (x, y) aparece na tela em (x * zoom + ox, y * zoom + oy)
    float zoom = 1, ox, oy;
    bool ajustada = true;

    // Mouse
    bool desenhando, recortando, arrastando, espaco;   // desenhando = borracha, que mexe nos pixels
    int versaoQuadro;
    Point arrasteMouse;
    PointF arrasteVista;
    PointF cantoRecorte, fimRecorte;
    Point mouse = new Point(-100, -100);

    // Mexendo num objeto
    Gesto gesto;
    int alcaGesto;
    PointF inicioGesto, ultimoGesto;
    Camada copiaGesto;
    List<Camada> antesGesto;
    bool gestoMudou;

    // Texto sendo digitado
    TextBox caixaTexto;
    Font fonteCaixa;
    CamadaTexto editando;
    List<Camada> antesTexto;
    bool textoNovo, textoMudou;

    public EditorImagem(Bitmap imagem)
    {
        quadro = new Quadro(imagem);
        imagem.Dispose();

        icone = Tema.CriarIcone();
        Icon = icone;
        Text = "Editor de imagem";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition   = FormStartPosition.Manual;
        BackColor       = Tema.Fundo;
        KeyPreview      = true;
        Bounds          = Screen.FromPoint(Cursor.Position).Bounds;

        using (Bitmap b = new Bitmap(16, 16))
        {
            using (Graphics g = Graphics.FromImage(b))
            {
                g.Clear(Color.FromArgb(58, 58, 66));
                g.FillRectangle(Tema.Pincel(Color.FromArgb(44, 44, 50)), 0, 0, 8, 8);
                g.FillRectangle(Tema.Pincel(Color.FromArgb(44, 44, 50)), 8, 8, 8, 8);
            }
            xadrez = new TextureBrush(b);
        }

        tela = new TelaEditor();
        tela.Dock = DockStyle.Fill;
        tela.Paint      += Pintar;
        tela.MouseDown  += MouseApertou;
        tela.MouseMove  += MouseMoveu;
        tela.MouseUp    += MouseSoltou;
        tela.MouseWheel += Roda;
        tela.MouseLeave += delegate
        {
            Point velho = mouse;
            mouse = new Point(-100, -100);
            InvalidarPincel(velho);
            if (sobMouse != null) { InvalidarObjeto(sobMouse); sobMouse = null; }
        };
        tela.Resize += delegate { if (ajustada) Ajustar(); PosicionarBarra(); };

        barra = new Panel();
        barra.Visible = false;
        barra.Height = 40;
        barra.BackColor = Tema.Painel;
        barra.Paint += delegate(object s, PaintEventArgs e)
        {
            using (Pen p = new Pen(Tema.Borda)) e.Graphics.DrawRectangle(p, 0, 0, barra.Width - 1, barra.Height - 1);
        };
        tela.Controls.Add(barra);

        // ---- Primeira linha: ferramentas e acoes ----
        Panel linha1 = new Panel();
        linha1.Dock = DockStyle.Top;
        linha1.Height = 46;
        linha1.Width = Width;   // os botoes ancorados a direita medem a partir daqui
        linha1.BackColor = Tema.Fundo;

        int x = 10;
        x = BotaoFerramenta(linha1, Ferramenta.Mover,      "Selecionar",  "Pegar e mexer em textos, imagens e desenhos (V). Arrastar o fundo move a vis\u00e3o", 82, x);
        x = BotaoFerramenta(linha1, Ferramenta.Lapis,      "L\u00e1pis",  "Rabiscar (L)", 58, x);
        x = BotaoFerramenta(linha1, Ferramenta.Marca,      "Marca-texto", "Grifar por cima (M)", 92, x);
        x = BotaoFerramenta(linha1, Ferramenta.Borracha,   "Borracha",    "Apagar parte da imagem de fundo (E)", 76, x);
        x = BotaoFerramenta(linha1, Ferramenta.Borrar,     "Borrar",      "Passar o pincel para borrar (B)", 62, x);
        x = BotaoFerramenta(linha1, Ferramenta.BorrarArea, "Borrar \u00e1rea", "Arrastar um ret\u00e2ngulo para borrar (A)", 92, x);
        x = BotaoFerramenta(linha1, Ferramenta.Seta,       "Seta",        "Desenhar seta (S)", 52, x);
        x = BotaoFerramenta(linha1, Ferramenta.Retangulo,  "Ret\u00e2ngulo", "Desenhar ret\u00e2ngulo (R)", 82, x);
        x = BotaoFerramenta(linha1, Ferramenta.Elipse,     "C\u00edrculo", "Desenhar c\u00edrculo ou oval (O)", 66, x);
        x = BotaoFerramenta(linha1, Ferramenta.Texto,      "Texto",       "Escrever na imagem (T)", 56, x);
        x = BotaoFerramenta(linha1, Ferramenta.Recortar,   "Recortar",    "Recortar a imagem toda (C)", 72, x);

        botaoImagem = Botao("Imagem por cima", 124, "Colocar outra imagem por cima (I). Ctrl+V cola da \u00e1rea de transfer\u00eancia");
        botaoImagem.Location = new Point(x + 8, 7);
        botaoImagem.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) MenuImagem(); };
        linha1.Controls.Add(botaoImagem);

        Label fechar = BotaoDireita(linha1, "Fechar", 66, "Fechar o editor (Esc)");
        fechar.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Close(); };

        Label salvar = BotaoDireita(linha1, "Salvar como...", 104, "Salvar em arquivo (Ctrl+S)");
        salvar.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) SalvarComo(); };

        Label copiar = BotaoDireita(linha1, "Copiar", 72, "Copiar o resultado e guardar no hist\u00f3rico (Ctrl+C)");
        copiar.BackColor = Tema.Destaque;
        copiar.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Copiar(); };

        // ---- Segunda linha: cor, tamanho e avisos ----
        Panel linha2 = new Panel();
        linha2.Dock = DockStyle.Top;
        linha2.Height = 38;
        linha2.Width = Width;
        linha2.BackColor = Tema.Painel;

        x = 12;
        foreach (Color c in Cores)
        {
            Label l = new Label();
            l.Location = new Point(x, 8);
            l.Size = new Size(22, 22);
            l.BackColor = c;
            l.Cursor = Cursors.Hand;
            Color esta = c;
            l.MouseDown += delegate { EscolherCor(esta); };
            l.Paint += delegate(object s, PaintEventArgs e)
            {
                if (l.BackColor.ToArgb() != cor.ToArgb()) return;
                Color contraste = l.BackColor.GetBrightness() > 0.5f ? Color.Black : Color.White;
                using (Pen p = new Pen(contraste, 2)) e.Graphics.DrawRectangle(p, 2, 2, 17, 17);
            };
            botoesCor.Add(l);
            linha2.Controls.Add(l);
            x += 26;
        }

        Label outra = Botao("Outra...", 62, "Escolher outra cor");
        outra.Location = new Point(x + 4, 5);
        outra.Height = 28;
        outra.Font = Tema.Pequena;
        outra.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) OutraCor(); };
        linha2.Controls.Add(outra);
        x += 80;

        Label menos = Botao("\u2212", 28, "Tra\u00e7o mais fino ([)");
        menos.Location = new Point(x, 5);
        menos.Height = 28;
        menos.MouseDown += delegate { MudarTamanho(-1); };
        rotuloTamanho = NovoRotulo("", Tema.Normal, Tema.Texto, HorizontalAlignment.Center);
        rotuloTamanho.Location = new Point(x + 28, 5);
        rotuloTamanho.Size = new Size(58, 28);
        Label mais = Botao("+", 28, "Tra\u00e7o mais grosso (])");
        mais.Location = new Point(x + 86, 5);
        mais.Height = 28;
        mais.MouseDown += delegate { MudarTamanho(1); };
        linha2.Controls.AddRange(new Control[] { menos, rotuloTamanho, mais });
        x += 128;

        botaoDesfazer = Botao("Desfazer", 74, "Desfazer (Ctrl+Z)");
        botaoDesfazer.Location = new Point(x, 5);
        botaoDesfazer.Height = 28;
        botaoDesfazer.Font = Tema.Pequena;
        botaoDesfazer.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Desfazer(); };
        botaoRefazer = Botao("Refazer", 68, "Refazer (Ctrl+Y)");
        botaoRefazer.Location = new Point(x + 78, 5);
        botaoRefazer.Height = 28;
        botaoRefazer.Font = Tema.Pequena;
        botaoRefazer.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Refazer(); };
        linha2.Controls.AddRange(new Control[] { botaoDesfazer, botaoRefazer });
        x += 158;

        rotuloZoom = NovoRotulo("", Tema.Pequena, Tema.Suave, HorizontalAlignment.Right);
        rotuloZoom.Dock = DockStyle.Right;
        rotuloZoom.Width = 170;
        rotuloZoom.Cursor = Cursors.Hand;
        rotuloZoom.MouseDown += delegate { Ajustar(); };
        dicas.SetToolTip(rotuloZoom, "Clique para caber na tela (Ctrl+0)");

        rotuloDica = NovoRotulo("", Tema.Pequena, Tema.Suave, HorizontalAlignment.Left);
        rotuloDica.Location = new Point(x + 6, 5);
        rotuloDica.Size = new Size(Math.Max(100, Width - x - 190), 28);
        rotuloDica.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;

        rotuloAviso = rotuloDica;
        linha2.Controls.Add(rotuloDica);
        linha2.Controls.Add(rotuloZoom);

        Controls.Add(tela);
        Controls.Add(linha2);
        Controls.Add(linha1);

        apagaAviso.Interval = 4000;
        apagaAviso.Tick += delegate { apagaAviso.Stop(); MostrarDica(); };

        AtualizarTamanho();
        TrocarFerramenta(Ferramenta.Lapis);
        AtualizarBotoes();
    }

    // Para os testes
    internal List<Camada> Camadas    { get { return camadas; } }
    internal Camada       Selecionada { get { return selecionada; } }
    internal TextBox      CaixaTexto  { get { return caixaTexto; } }
    public bool Alterado { get { return versao != versaoSalva; } }

    // ---- Montagem dos controles ----
    static Label NovoRotulo(string texto, Font fonte, Color corTexto, HorizontalAlignment lado)
    {
        Label l = new Label();
        l.Text = texto;
        l.Font = fonte;
        l.ForeColor = corTexto;
        l.BackColor = Color.Transparent;
        l.UseMnemonic = false;
        l.TextAlign = lado == HorizontalAlignment.Center ? ContentAlignment.MiddleCenter :
                      lado == HorizontalAlignment.Right ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;
        return l;
    }

    Label Botao(string texto, int largura, string dica)
    {
        Label l = NovoRotulo(texto, Tema.Normal, Tema.Texto, HorizontalAlignment.Center);
        l.Size = new Size(largura, 32);
        l.BackColor = Tema.Campo;
        l.Cursor = Cursors.Hand;
        l.MouseEnter += delegate { if (l.BackColor == Tema.Campo) l.BackColor = Tema.CampoSob; };
        l.MouseLeave += delegate { if (l.BackColor == Tema.CampoSob) l.BackColor = Tema.Campo; };
        dicas.SetToolTip(l, dica);
        return l;
    }

    int BotaoFerramenta(Panel p, Ferramenta f, string texto, string dica, int largura, int x)
    {
        Label l = Botao(texto, largura, dica);
        l.Location = new Point(x, 7);
        l.MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) TrocarFerramenta(f); };
        botoes[f] = l;
        p.Controls.Add(l);
        return x + largura + 4;
    }

    Label BotaoDireita(Panel p, string texto, int largura, string dica)
    {
        Label l = Botao(texto, largura, dica);
        int direita = p.Tag == null ? Width - 10 : (int)p.Tag;
        l.Location = new Point(direita - largura, 7);
        l.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        p.Tag = direita - largura - 6;
        p.Controls.Add(l);
        return l;
    }

    // ---- Estado ----
    bool UsaTamanho { get { return ferramenta == Ferramenta.Lapis || ferramenta == Ferramenta.Marca || ferramenta == Ferramenta.Borracha || ferramenta == Ferramenta.Borrar; } }
    bool Ocupado { get { return desenhando || recortando || gesto != Gesto.Nenhum || desenho != null; } }

    public void TrocarFerramenta(Ferramenta f)
    {
        FecharTexto(true);
        ferramenta = f;
        // Com uma ferramenta de desenhar, clicar em cima do objeto desenha em vez de mexer nele
        if (f != Ferramenta.Mover && !(f == Ferramenta.Texto && selecionada is CamadaTexto)) Selecionar(null);
        foreach (KeyValuePair<Ferramenta, Label> b in botoes)
            b.Value.BackColor = b.Key == f ? Tema.Selecao : Tema.Campo;
        Point velho = mouse;
        InvalidarPincel(velho);
        tela.Cursor = CursorDaFerramenta();
        apagaAviso.Stop();
        if (selecionada == null) MostrarDica();
    }

    Cursor CursorDaFerramenta()
    {
        if (espaco) return Cursors.Hand;
        if (ferramenta == Ferramenta.Mover) return Cursors.Default;
        if (ferramenta == Ferramenta.Texto) return Cursors.IBeam;
        return Cursors.Cross;
    }

    void MostrarDica()
    {
        if (selecionada != null && editando == null) { MostrarDicaDo(selecionada); return; }
        string d;
        switch (ferramenta)
        {
            case Ferramenta.Mover:      d = "Clique num texto, imagem ou desenho para mexer nele. Arrastar o fundo move a vis\u00e3o. Bot\u00e3o direito: mais op\u00e7\u00f5es."; break;
            case Ferramenta.Lapis:      d = "Arraste para rabiscar. Depois d\u00e1 para pegar o rabisco de novo com Selecionar (V)."; break;
            case Ferramenta.Marca:      d = "Arraste para grifar."; break;
            case Ferramenta.Borracha:   d = "Apaga a imagem de fundo (fica transparente). Para tirar um objeto, selecione e aperte Delete."; break;
            case Ferramenta.Borrar:     d = "Arraste por cima do que quer esconder."; break;
            case Ferramenta.BorrarArea: d = "Arraste um ret\u00e2ngulo por cima do que quer esconder. Borra tamb\u00e9m textos e imagens por cima."; break;
            case Ferramenta.Seta:       d = "Arraste do come\u00e7o at\u00e9 a ponta da seta."; break;
            case Ferramenta.Retangulo:
            case Ferramenta.Elipse:     d = "Arraste de um canto ao outro."; break;
            case Ferramenta.Texto:      d = "Clique onde quer escrever. Clique num texto para mexer, duas vezes para editar."; break;
            default:                    d = "Arraste sobre a parte que quer manter. Ctrl+Z volta atr\u00e1s."; break;
        }
        rotuloDica.ForeColor = Tema.Suave;
        rotuloDica.Text = d;
    }

    void MostrarDicaDo(Camada c)
    {
        string d;
        if (c is CamadaTexto)       d = "Arraste para mover, puxe os cantos para mudar o tamanho. Duas vezes ou Enter edita. Delete tira.";
        else if (c is CamadaImagem) d = "Arraste para mover. Os cantos mudam o tamanho (Shift estica), as laterais recortam. Delete tira.";
        else if (c is CamadaForma && ((CamadaForma)c).Tipo == Ferramenta.Seta) d = "Arraste para mover, puxe as pontas para mudar a seta. Delete tira.";
        else                        d = "Arraste para mover, puxe as al\u00e7as para mudar o tamanho. Setas do teclado empurram. Delete tira.";
        rotuloDica.ForeColor = Tema.Suave;
        rotuloDica.Text = d;
    }

    void Avisar(string texto, bool erro)
    {
        rotuloAviso.ForeColor = erro ? Tema.Perigo : Tema.Sucesso;
        rotuloAviso.Text = texto;
        apagaAviso.Stop();
        apagaAviso.Start();
    }

    void AtualizarBotoes()
    {
        botaoDesfazer.ForeColor = desfazer.Count > 0 ? Tema.Texto : Tema.Suave;
        botaoRefazer.ForeColor  = refazer.Count > 0  ? Tema.Texto : Tema.Suave;
        rotuloZoom.Text = quadro.Largura + " x " + quadro.Altura + Tema.Ponto + (int)Math.Round(zoom * 100) + "%  ";
    }

    // A cor da paleta vale para o que vier e tambem para o objeto selecionado
    void EscolherCor(Color c)
    {
        cor = c;
        foreach (Label l in botoesCor) l.Invalidate();
        Camada s = selecionada;
        if (s is CamadaTexto)      Mudar(delegate { ((CamadaTexto)s).Cor = c; });
        else if (s is CamadaForma) Mudar(delegate { ((CamadaForma)s).Cor = c; });
        else if (s is CamadaTraco) Mudar(delegate { ((CamadaTraco)s).Cor = c; });
    }

    void OutraCor()
    {
        using (ColorDialog d = new ColorDialog())
        {
            d.Color = cor;
            d.FullOpen = true;
            if (d.ShowDialog(this) == DialogResult.OK) EscolherCor(d.Color);
        }
    }

    void MudarTamanho(int passo)
    {
        Point velho = mouse;
        indiceTamanho = Math.Max(0, Math.Min(Tamanhos.Length - 1, indiceTamanho + passo));
        AtualizarTamanho();
        InvalidarPincel(velho);
        Camada s = selecionada;
        float t = Tamanhos[indiceTamanho];
        if (s is CamadaForma) Mudar(delegate { ((CamadaForma)s).Espessura = t; });
        else if (s is CamadaTraco) Mudar(delegate { CamadaTraco r = (CamadaTraco)s; r.Espessura = r.Marca ? Math.Max(10, t * 3) : t; });
    }

    void AtualizarTamanho() { rotuloTamanho.Text = Tamanhos[indiceTamanho] + " px"; }

    // ---- Vista ----
    RectangleF ImagemNaTela { get { return new RectangleF(ox, oy, quadro.Largura * zoom, quadro.Altura * zoom); } }
    float PassoBorrao { get { return Compositor.PassoDoBorrao(quadro.Largura, quadro.Altura); } }
    float FolgaMouse { get { return 6 / zoom; } }

    PointF NaImagem(Point p) { return new PointF((p.X - ox) / zoom, (p.Y - oy) / zoom); }
    PointF NaTela(PointF p) { return new PointF(p.X * zoom + ox, p.Y * zoom + oy); }

    RectangleF NaTela(RectangleF r)
    {
        return new RectangleF(r.X * zoom + ox, r.Y * zoom + oy, r.Width * zoom, r.Height * zoom);
    }

    public void Ajustar()
    {
        if (tela.ClientSize.Width <= 0 || tela.ClientSize.Height <= 0) return;
        const int margem = 16;
        float z = Math.Min((tela.ClientSize.Width - margem * 2f) / quadro.Largura, (tela.ClientSize.Height - margem * 2f) / quadro.Altura);
        zoom = Math.Max(0.02f, Math.Min(1f, z));   // imagem pequena fica no tamanho real, sem borrar
        ox = (float)Math.Round((tela.ClientSize.Width - quadro.Largura * zoom) / 2);
        oy = (float)Math.Round((tela.ClientSize.Height - quadro.Altura * zoom) / 2);
        ajustada = true;
        DepoisDeMudarVista();
    }

    void DepoisDeMudarVista()
    {
        AtualizarBotoes();
        AjustarCaixaTexto();
        PosicionarBarra();
        tela.Invalidate();
    }

    void Roda(object s, MouseEventArgs e) { Rolar(e.Delta, ModifierKeys, e.Location); }

    // Como no Canva: Ctrl aproxima e afasta, Shift anda para os lados, sozinha
    // anda para cima e para baixo. Objetos e texto sendo escrito acompanham.
    public void Rolar(int delta, Keys mods, Point p)
    {
        if (Ocupado || delta == 0) return;

        if ((mods & Keys.Control) != 0)
        {
            float novo = Math.Max(0.05f, Math.Min(16f, zoom * (delta > 0 ? 1.25f : 0.8f)));
            // Quase 100%: encaixa, para os pixels nao ficarem interpolados
            if (Math.Abs(novo - 1f) < 0.08f) novo = 1f;
            PointF ponto = NaImagem(p);
            zoom = novo;
            ox = (float)Math.Round(p.X - ponto.X * zoom);
            oy = (float)Math.Round(p.Y - ponto.Y * zoom);
        }
        else
        {
            float passo = delta / 2f;   // 60 pixels por dente da roda
            if ((mods & Keys.Shift) != 0) ox = Deslizar(ox, quadro.Largura * zoom, tela.ClientSize.Width, passo);
            else                          oy = Deslizar(oy, quadro.Altura * zoom, tela.ClientSize.Height, passo);
        }
        ajustada = false;
        DepoisDeMudarVista();
    }

    // Imagem que cabe nao anda; a que nao cabe para na beirada, sem sumir da tela
    static float Deslizar(float posicao, float tamanho, float espaco, float passo)
    {
        const float folga = 16;
        if (tamanho + folga * 2 <= espaco) return posicao;
        return Math.Max(espaco - tamanho - folga, Math.Min(folga, posicao + passo));
    }

    void InvalidarImagem(Rectangle r)
    {
        if (r.IsEmpty) return;
        RectangleF t = NaTela(r);
        t.Inflate(3, 3);
        tela.Invalidate(Rectangle.Ceiling(t));
    }

    // Inclui as alcas e a borda de selecao
    void InvalidarObjeto(Camada c)
    {
        if (c == null) return;
        RectangleF t = NaTela(c.Caixa);
        t.Inflate(16, 16);
        tela.Invalidate(Rectangle.Round(t));
    }

    void InvalidarPincel(Point p)
    {
        if (!UsaTamanho) return;
        int r = (int)Math.Ceiling(RaioPincel() * zoom) + 4;
        tela.Invalidate(new Rectangle(p.X - r, p.Y - r, r * 2, r * 2));
    }

    float RaioPincel()
    {
        int t = Tamanhos[indiceTamanho];
        if (ferramenta == Ferramenta.Marca) t = Math.Max(10, t * 3);
        return t / 2f;
    }

    // ---- Desenho na tela ----
    void Pintar(object s, PaintEventArgs e)
    {
        Size tam = tela.ClientSize;
        if (tam.Width < 1 || tam.Height < 1) return;
        if (buffer == null || buffer.Width != tam.Width || buffer.Height != tam.Height)
        {
            if (buffer != null) buffer.Dispose();
            buffer = new Bitmap(tam.Width, tam.Height, PixelFormat.Format32bppPArgb);
        }

        // O borrao le o que esta embaixo dele: a area dele inteira precisa ser redesenhada
        Rectangle todo = new Rectangle(Point.Empty, tam);
        Rectangle clip = Rectangle.Intersect(e.ClipRectangle, todo);
        for (int i = 0; i <= camadas.Count; i++)
        {
            Camada c = i < camadas.Count ? camadas[i] : desenho;
            if (!(c is CamadaBorrao)) continue;
            Rectangle t = Rectangle.Round(NaTela(c.Moldura));
            t.Inflate(3, 3);
            if (t.IntersectsWith(clip)) clip = Rectangle.Union(clip, t);
        }
        clip.Intersect(todo);
        if (clip.Width < 1 || clip.Height < 1) return;

        RectangleF area = ImagemNaTela;
        using (Graphics g = Graphics.FromImage(buffer))
        {
            g.SetClip(clip);
            g.Clear(tela.BackColor);
            RectangleF visivel = RectangleF.Intersect(area, clip);
            if (visivel.Width > 0 && visivel.Height > 0) g.FillRectangle(xadrez, visivel);

            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.InterpolationMode = zoom >= 1 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear;
            g.DrawImage(quadro.Imagem, area, new RectangleF(0, 0, quadro.Largura, quadro.Altura), GraphicsUnit.Pixel);
            g.PixelOffsetMode = PixelOffsetMode.Default;

            // O que passa da beirada nao aparece, igual no arquivo final
            g.SetClip(area, CombineMode.Intersect);
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            Compositor.Desenhar(buffer, g, camadas, desenho, editando, zoom, ox, oy, PassoBorrao);
        }

        Graphics tg = e.Graphics;
        tg.CompositingMode = CompositingMode.SourceCopy;
        tg.DrawImage(buffer, clip, clip, GraphicsUnit.Pixel);
        tg.CompositingMode = CompositingMode.SourceOver;

        PintarSelecao(tg);
        if (recortando) PintarRecorte(tg, area);

        if (UsaTamanho && !espaco && selecionada == null && caixaTexto == null && mouse.X >= 0 && !arrastando && gesto == Gesto.Nenhum)
        {
            float raio = RaioPincel() * zoom;
            tg.SmoothingMode = SmoothingMode.AntiAlias;
            tg.DrawEllipse(Pens.Black, mouse.X - raio - 1, mouse.Y - raio - 1, raio * 2 + 2, raio * 2 + 2);
            tg.DrawEllipse(Pens.White, mouse.X - raio, mouse.Y - raio, raio * 2, raio * 2);
            tg.SmoothingMode = SmoothingMode.Default;
        }
    }

    void PintarSelecao(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (sobMouse != null && sobMouse != selecionada && gesto == Gesto.Nenhum)
        {
            RectangleF r = NaTela(sobMouse.Moldura);
            using (Pen p = new Pen(Color.FromArgb(200, Tema.Destaque), 1)) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
        }

        if (selecionada != null && editando == null)
        {
            bool seta = selecionada is CamadaForma && ((CamadaForma)selecionada).Tipo == Ferramenta.Seta;
            if (!seta)
            {
                RectangleF r = NaTela(selecionada.Moldura);
                using (Pen p = new Pen(Tema.Destaque, 1.5f)) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
            }
            using (Pen borda = new Pen(Color.FromArgb(90, 90, 100), 1))
                foreach (int i in selecionada.Alcas)
                {
                    PointF a = NaTela(selecionada.Alca(i));
                    if (i == 1 || i == 5 || i == 3 || i == 7)
                    {
                        // Laterais: pilula, como no Canva
                        RectangleF q = i == 1 || i == 5 ? new RectangleF(a.X - 9, a.Y - 3.5f, 18, 7) : new RectangleF(a.X - 3.5f, a.Y - 9, 7, 18);
                        using (GraphicsPath gp = Geo.Arredondado(q, 3.5f))
                        {
                            g.FillPath(Brushes.White, gp);
                            g.DrawPath(borda, gp);
                        }
                    }
                    else
                    {
                        g.FillEllipse(Brushes.White, a.X - 6, a.Y - 6, 12, 12);
                        g.DrawEllipse(borda, a.X - 6, a.Y - 6, 12, 12);
                    }
                }
        }
        g.SmoothingMode = SmoothingMode.Default;
    }

    void PintarRecorte(Graphics g, RectangleF area)
    {
        RectangleF r = NaTela(Quadro.Retangulo(cantoRecorte, fimRecorte));
        using (Region fora = new Region(area))
        using (Brush escuro = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
        using (Pen p = new Pen(Color.White, 1))
        {
            fora.Exclude(r);
            g.FillRegion(escuro, fora);
            p.DashStyle = DashStyle.Dash;
            g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
        }
    }

    // ---- Objetos ----
    static List<Camada> CopiaDe(List<Camada> l)
    {
        List<Camada> r = new List<Camada>(l.Count);
        foreach (Camada c in l) r.Add(c.Copia());
        return r;
    }

    // O selecionado ganha mesmo embaixo de outro, para nao perder o que ja se pegou
    Camada ObjetoEm(PointF p, bool soTexto)
    {
        float f = FolgaMouse;
        if (selecionada != null && (!soTexto || selecionada is CamadaTexto) && selecionada.Acerta(p, f)) return selecionada;
        for (int i = camadas.Count - 1; i >= 0; i--)
        {
            Camada c = camadas[i];
            if (soTexto && !(c is CamadaTexto)) continue;
            if (c.Acerta(p, f)) return c;
        }
        return null;
    }

    int AlcaEm(Point p)
    {
        if (selecionada == null || editando != null) return -1;
        foreach (int i in selecionada.Alcas)
        {
            PointF a = NaTela(selecionada.Alca(i));
            if (Math.Abs(p.X - a.X) <= 8 && Math.Abs(p.Y - a.Y) <= 8) return i;
        }
        return -1;
    }

    static Cursor CursorDaAlca(int a)
    {
        switch (a)
        {
            case 0: case 4: return Cursors.SizeNWSE;
            case 2: case 6: return Cursors.SizeNESW;
            case 1: case 5: return Cursors.SizeNS;
            case 3: case 7: return Cursors.SizeWE;
            default:        return Cursors.Cross;
        }
    }

    internal void Selecionar(Camada c)
    {
        InvalidarObjeto(selecionada);
        selecionada = c;
        InvalidarObjeto(c);
        MontarBarra();
        if (editando == null)
        {
            apagaAviso.Stop();
            MostrarDica();
        }
    }

    void Registrar(Acao a)
    {
        a.Versao = versao;
        desfazer.Add(a);
        refazer.Clear();
        quadro.EsquecerRefazer();
        versao = ++contador;
        if (desfazer.Count > 300) desfazer.RemoveAt(0);
        AtualizarBotoes();
    }

    // Muda o objeto selecionado guardando o passo para o Ctrl+Z
    void Mudar(MethodInvoker m)
    {
        Camada s = selecionada;
        if (s == null) return;
        InvalidarObjeto(s);
        if (editando != null)
        {
            m();
            textoMudou = true;
            AjustarCaixaTexto();
        }
        else
        {
            List<Camada> antes = CopiaDe(camadas);
            m();
            Registrar(new Acao { Camadas = antes });
        }
        CamadaTexto t = s as CamadaTexto;
        if (t != null) modeloTexto = (CamadaTexto)t.Copia();
        InvalidarObjeto(s);
        MontarBarra();
    }

    internal void Excluir()
    {
        if (selecionada == null) return;
        List<Camada> antes = CopiaDe(camadas);
        InvalidarObjeto(selecionada);
        camadas.Remove(selecionada);
        Registrar(new Acao { Camadas = antes });
        Selecionar(null);
    }

    internal void Duplicar()
    {
        if (selecionada == null) return;
        List<Camada> antes = CopiaDe(camadas);
        Camada c = selecionada.Copia();
        float d = 24 / zoom;
        c.Mover(d, d);
        camadas.Add(c);
        Registrar(new Acao { Camadas = antes });
        Selecionar(c);
    }

    void Reordenar(int passo)
    {
        if (selecionada == null) return;
        int i = camadas.IndexOf(selecionada), j = i + passo;
        if (i < 0 || j < 0 || j >= camadas.Count) return;
        List<Camada> antes = CopiaDe(camadas);
        camadas[i] = camadas[j];
        camadas[j] = selecionada;
        Registrar(new Acao { Camadas = antes });
        InvalidarObjeto(camadas[i]);
        InvalidarObjeto(selecionada);
    }

    void Empurrar(float dx, float dy)
    {
        if (selecionada == null) return;
        Camada s = selecionada;
        Mudar(delegate { s.Mover(dx, dy); });
    }

    // ---- Barra de opcoes do objeto selecionado ----
    void MontarBarra()
    {
        barra.SuspendLayout();
        while (barra.Controls.Count > 0)
        {
            Control velho = barra.Controls[0];
            barra.Controls.RemoveAt(0);
            velho.Dispose();
        }
        Camada sel = selecionada;
        if (sel == null)
        {
            barra.Visible = false;
            barra.ResumeLayout();
            return;
        }
        xBarra = 6;

        CamadaTexto  t  = sel as CamadaTexto;
        CamadaImagem im = sel as CamadaImagem;
        CamadaForma  fo = sel as CamadaForma;
        CamadaTraco  tr = sel as CamadaTraco;

        if (t != null)
        {
            Label fonte = ItemBarra(t.Familia, 160, "Fonte da letra", null);
            fonte.AutoEllipsis = true;
            fonte.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) MenuFontes(fonte, t); };
            ItemBarra("\u2212", 28, "Letra menor", delegate { Mudar(delegate { t.Tamanho = TamanhoVizinho(t.Tamanho, -1); }); });
            RotuloBarra((int)Math.Round(t.Tamanho) + " px", 54);
            ItemBarra("+", 28, "Letra maior", delegate { Mudar(delegate { t.Tamanho = TamanhoVizinho(t.Tamanho, 1); }); });
            EspacoBarra();
            Alternar("N", 30, "Negrito (Ctrl+N)", LetraNegrito, (t.Estilo & FontStyle.Bold) != 0, delegate { Mudar(delegate { t.Estilo ^= FontStyle.Bold; }); });
            Alternar("I", 30, "It\u00e1lico (Ctrl+I)", LetraItalico, (t.Estilo & FontStyle.Italic) != 0, delegate { Mudar(delegate { t.Estilo ^= FontStyle.Italic; }); });
            Alternar("S", 30, "Sublinhado (Ctrl+U)", LetraSublinhado, (t.Estilo & FontStyle.Underline) != 0, delegate { Mudar(delegate { t.Estilo ^= FontStyle.Underline; }); });
            EspacoBarra();
            Alternar("Esq.", 44, "Alinhar \u00e0 esquerda", null, t.Alinhamento == StringAlignment.Near, delegate { Mudar(delegate { t.Alinhamento = StringAlignment.Near; }); });
            Alternar("Centro", 58, "Centralizar", null, t.Alinhamento == StringAlignment.Center, delegate { Mudar(delegate { t.Alinhamento = StringAlignment.Center; }); });
            Alternar("Dir.", 44, "Alinhar \u00e0 direita", null, t.Alinhamento == StringAlignment.Far, delegate { Mudar(delegate { t.Alinhamento = StringAlignment.Far; }); });
            EspacoBarra();
            BotaoDeCor("Cor", 66, "Cor da letra", t.Cor, null, delegate(Color c)
            {
                cor = c;
                foreach (Label l in botoesCor) l.Invalidate();
                Mudar(delegate { t.Cor = c; });
            });
            BotaoDeCor("Fundo", 82, "Fundo atr\u00e1s do texto", t.Fundo, "Sem fundo", delegate(Color c) { Mudar(delegate { t.Fundo = c; }); });
            BotaoDeCor("Contorno", 104, "Borda em volta das letras", t.Contorno, "Sem contorno", delegate(Color c) { Mudar(delegate { t.Contorno = c; }); });
            if (editando == null) ItemBarra("Editar", 62, "Editar o texto (Enter ou dois cliques)", delegate { EditarTexto(t, false); });
        }
        else if (im != null)
        {
            RotuloBarra("Opacidade", 76);
            ItemBarra("\u2212", 28, "Mais transparente", delegate { Mudar(delegate { im.Opacidade = Math.Max(0.1f, (float)Math.Round(im.Opacidade - 0.1f, 1)); }); });
            RotuloBarra((int)Math.Round(im.Opacidade * 100) + "%", 48);
            ItemBarra("+", 28, "Menos transparente", delegate { Mudar(delegate { im.Opacidade = Math.Min(1f, (float)Math.Round(im.Opacidade + 0.1f, 1)); }); });
            EspacoBarra();
            ItemBarra("Girar", 56, "Girar 90 graus", delegate { Mudar(delegate { imagens.Add(im.Girar()); }); });
            ItemBarra("Espelhar", 76, "Virar de lado", delegate { Mudar(delegate { imagens.Add(im.Espelhar()); }); });
            ItemBarra("Tamanho real", 104, "Um pixel da imagem para um pixel do fundo", delegate { Mudar(im.TamanhoReal); });
            if (im.Recortada) ItemBarra("Tirar recorte", 104, "Mostrar a imagem inteira de novo", delegate { Mudar(im.MostrarTudo); });
        }
        else if (fo != null || tr != null)
        {
            Color atual = fo != null ? fo.Cor : tr.Cor;
            BotaoDeCor("Cor", 66, "Cor", atual, null, delegate(Color c)
            {
                cor = c;
                foreach (Label l in botoesCor) l.Invalidate();
                Mudar(delegate { if (fo != null) fo.Cor = c; else tr.Cor = c; });
            });
            float esp = fo != null ? fo.Espessura : tr.Espessura;
            ItemBarra("\u2212", 28, "Mais fino", delegate { Mudar(delegate { MudarEspessura(sel, -1); }); });
            RotuloBarra((int)Math.Round(esp) + " px", 54);
            ItemBarra("+", 28, "Mais grosso", delegate { Mudar(delegate { MudarEspessura(sel, 1); }); });
            if (fo != null && fo.Tipo != Ferramenta.Seta)
                Alternar("Preencher", 84, "Pintar por dentro", null, fo.Preenchida, delegate { Mudar(delegate { fo.Preenchida = !fo.Preenchida; }); });
        }
        else RotuloBarra("Borr\u00e3o", 70);

        EspacoBarra();
        ItemBarra("Duplicar", 78, "Duplicar (Ctrl+D)", Duplicar);
        ItemBarra("Frente", 62, "Trazer uma camada para a frente (Page Up)", delegate { Reordenar(1); });
        ItemBarra("Tr\u00e1s", 52, "Mandar uma camada para tr\u00e1s (Page Down)", delegate { Reordenar(-1); });
        Label excluir = ItemBarra("Excluir", 68, "Tirar este objeto (Delete)", Excluir);
        excluir.ForeColor = Tema.Perigo;

        barra.Width = xBarra + 2;
        barra.ResumeLayout();
        barra.Visible = true;
        PosicionarBarra();
    }

    static void MudarEspessura(Camada c, int passo)
    {
        CamadaForma f = c as CamadaForma;
        CamadaTraco t = c as CamadaTraco;
        float atual = f != null ? f.Espessura : t.Espessura;
        float novo = atual;
        if (passo > 0) { foreach (int x in Tamanhos) if (x > atual + 0.01f) { novo = x; break; } if (novo == atual) novo = atual * 1.25f; }
        else { for (int i = Tamanhos.Length - 1; i >= 0; i--) if (Tamanhos[i] < atual - 0.01f) { novo = Tamanhos[i]; break; } }
        novo = Math.Max(1, Math.Min(300, novo));
        if (f != null) f.Espessura = novo; else t.Espessura = novo;
    }

    static float TamanhoVizinho(float atual, int passo)
    {
        if (passo > 0) { foreach (int x in TamanhosDeLetra) if (x > atual + 0.5f) return x; return Math.Min(800, atual * 1.2f); }
        for (int i = TamanhosDeLetra.Length - 1; i >= 0; i--) if (TamanhosDeLetra[i] < atual - 0.5f) return TamanhosDeLetra[i];
        return Math.Max(6, atual * 0.8f);
    }

    // A acao roda depois do clique: ela pode refazer a barra, e o botao clicado some
    Label ItemBarra(string texto, int largura, string dica, MethodInvoker acao)
    {
        Label l = Botao(texto, largura, dica);
        l.Height = 30;
        l.Location = new Point(xBarra, 5);
        if (acao != null)
            l.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) BeginInvoke(acao); };
        barra.Controls.Add(l);
        xBarra += largura + 4;
        return l;
    }

    Label Alternar(string texto, int largura, string dica, Font fonte, bool ligado, MethodInvoker acao)
    {
        Label l = ItemBarra(texto, largura, dica, acao);
        if (fonte != null) l.Font = fonte;
        if (ligado) l.BackColor = Tema.Selecao;
        return l;
    }

    void RotuloBarra(string texto, int largura)
    {
        Label l = NovoRotulo(texto, Tema.Normal, Tema.Texto, HorizontalAlignment.Center);
        l.Location = new Point(xBarra, 5);
        l.Size = new Size(largura, 30);
        barra.Controls.Add(l);
        xBarra += largura + 4;
    }

    void EspacoBarra() { xBarra += 8; }

    void BotaoDeCor(string texto, int largura, string dica, Color atual, string textoSem, Action<Color> escolher)
    {
        Label l = ItemBarra(texto, largura, dica, null);
        l.TextAlign = ContentAlignment.MiddleLeft;
        l.Padding = new Padding(6, 0, 0, 0);
        l.Paint += delegate(object s, PaintEventArgs e)
        {
            Rectangle q = new Rectangle(l.Width - 24, (l.Height - 16) / 2, 16, 16);
            if (atual.IsEmpty)
            {
                using (Pen p = new Pen(Tema.Perigo, 2)) e.Graphics.DrawLine(p, q.Left + 2, q.Bottom - 2, q.Right - 2, q.Top + 2);
            }
            else using (SolidBrush b = new SolidBrush(atual)) e.Graphics.FillRectangle(b, q);
            using (Pen p = new Pen(Tema.Suave)) e.Graphics.DrawRectangle(p, q);
        };
        l.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) MenuDeCor(l, atual, textoSem, escolher); };
    }

    void PosicionarBarra()
    {
        if (!barra.Visible || selecionada == null) return;
        int w = tela.ClientSize.Width, h = tela.ClientSize.Height;
        int x = Math.Max(8, (w - barra.Width) / 2), y = 10;
        // Se a barra cobrir o objeto e couber embaixo, vai para baixo
        RectangleF s = NaTela(selecionada.Caixa);
        if (s.Top < y + barra.Height + 12 && s.Bottom < h - barra.Height - 24) y = h - barra.Height - 10;
        barra.Location = new Point(x, y);
    }

    static Bitmap Amostra(Color c)
    {
        Bitmap b = new Bitmap(16, 16);
        using (Graphics g = Graphics.FromImage(b))
        {
            using (SolidBrush p = new SolidBrush(c)) g.FillRectangle(p, 0, 0, 16, 16);
            g.DrawRectangle(Pens.Gray, 0, 0, 15, 15);
        }
        return b;
    }

    void MenuDeCor(Control ancora, Color atual, string textoSem, Action<Color> escolher)
    {
        ContextMenuStrip m = CoresMenu.NovoMenu();
        List<Bitmap> amostras = new List<Bitmap>();
        if (textoSem != null)
        {
            ToolStripMenuItem sem = new ToolStripMenuItem(textoSem);
            sem.Checked = atual.IsEmpty;
            sem.Click += delegate { escolher(Color.Empty); };
            m.Items.Add(sem);
            m.Items.Add(new ToolStripSeparator());
        }
        for (int i = 0; i < Cores.Length; i++)
        {
            Color c = Cores[i];
            Bitmap a = Amostra(c);
            amostras.Add(a);
            ToolStripMenuItem it = new ToolStripMenuItem(NomesDasCores[i], a);
            it.Checked = !atual.IsEmpty && atual.ToArgb() == c.ToArgb();
            it.Click += delegate { escolher(c); };
            m.Items.Add(it);
        }
        m.Items.Add(new ToolStripSeparator());
        ToolStripMenuItem outra = new ToolStripMenuItem("Outra cor...");
        outra.Click += delegate
        {
            using (ColorDialog d = new ColorDialog())
            {
                d.Color = atual.IsEmpty ? cor : atual;
                d.FullOpen = true;
                if (d.ShowDialog(this) == DialogResult.OK) escolher(d.Color);
            }
        };
        m.Items.Add(outra);
        m.Closed += delegate
        {
            BeginInvoke(new MethodInvoker(delegate
            {
                m.Dispose();
                foreach (Bitmap b in amostras) b.Dispose();
            }));
        };
        m.Show(ancora, new Point(0, ancora.Height));
    }

    static List<string> FontesInstaladas()
    {
        if (fontesInstaladas != null) return fontesInstaladas;
        List<string> r = new List<string>();
        try
        {
            using (System.Drawing.Text.InstalledFontCollection c = new System.Drawing.Text.InstalledFontCollection())
                foreach (FontFamily f in c.Families) r.Add(f.Name);
        }
        catch (Exception ex) { App.Log("Erro ao listar fontes: " + ex.Message); }
        r.Sort(StringComparer.CurrentCultureIgnoreCase);
        fontesInstaladas = r;
        return r;
    }

    void MenuFontes(Control ancora, CamadaTexto t)
    {
        ContextMenuStrip m = CoresMenu.NovoMenu();
        List<Font> fontes = new List<Font>();
        HashSet<string> tem = new HashSet<string>(FontesInstaladas(), StringComparer.OrdinalIgnoreCase);
        foreach (string nome in FontesBoas)
        {
            if (!tem.Contains(nome)) continue;
            ToolStripMenuItem it = new ToolStripMenuItem(nome);
            try
            {
                Font f = new Font(nome, 11f);
                fontes.Add(f);
                it.Font = f;
            }
            catch (ArgumentException) { }
            it.Checked = string.Equals(nome, t.Familia, StringComparison.OrdinalIgnoreCase);
            string esta = nome;
            it.Click += delegate { Mudar(delegate { t.Familia = esta; }); };
            m.Items.Add(it);
        }

        ToolStripMenuItem todas = new ToolStripMenuItem("Todas as fontes (" + FontesInstaladas().Count + ")");
        foreach (string nome in FontesInstaladas())
        {
            ToolStripMenuItem it = new ToolStripMenuItem(nome);
            it.Checked = string.Equals(nome, t.Familia, StringComparison.OrdinalIgnoreCase);
            string esta = nome;
            it.Click += delegate { Mudar(delegate { t.Familia = esta; }); };
            todas.DropDownItems.Add(it);
        }
        todas.DropDown.Renderer  = m.Renderer;
        todas.DropDown.BackColor = Tema.Painel;
        todas.DropDown.ForeColor = Tema.Texto;
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(todas);

        m.Closed += delegate
        {
            BeginInvoke(new MethodInvoker(delegate
            {
                m.Dispose();
                foreach (Font f in fontes) f.Dispose();
            }));
        };
        m.Show(ancora, new Point(0, ancora.Height));
    }

    // Botao direito em cima de um objeto
    void MenuDoObjeto(Point p)
    {
        Camada c = ObjetoEm(NaImagem(p), false);
        if (c == null) return;
        Selecionar(c);
        ContextMenuStrip m = CoresMenu.NovoMenu();
        CamadaTexto t = c as CamadaTexto;
        if (t != null)
        {
            ToolStripMenuItem editar = new ToolStripMenuItem("Editar texto (Enter)");
            editar.Click += delegate { EditarTexto(t, false); };
            m.Items.Add(editar);
        }
        ToolStripMenuItem dup = new ToolStripMenuItem("Duplicar (Ctrl+D)");
        dup.Click += delegate { Duplicar(); };
        ToolStripMenuItem frente = new ToolStripMenuItem("Trazer para a frente (Page Up)");
        frente.Click += delegate { Reordenar(1); };
        ToolStripMenuItem tras = new ToolStripMenuItem("Mandar para tr\u00e1s (Page Down)");
        tras.Click += delegate { Reordenar(-1); };
        ToolStripMenuItem excluir = new ToolStripMenuItem("Excluir (Delete)");
        excluir.Click += delegate { Excluir(); };
        m.Items.AddRange(new ToolStripItem[] { dup, frente, tras, new ToolStripSeparator(), excluir });
        m.Closed += delegate { BeginInvoke(new MethodInvoker(m.Dispose)); };
        m.Show(tela, p);
    }

    // ---- Mouse ----
    void MouseApertou(object s, MouseEventArgs e)
    {
        tela.Focus();
        if (caixaTexto != null)
        {
            // Clicar fora do texto que esta sendo escrito so confirma ele
            FecharTexto(true);
            if (e.Button == MouseButtons.Left) return;
        }

        if (e.Button == MouseButtons.Middle || (e.Button == MouseButtons.Left && espaco))
        {
            ComecarArraste(e.Location);
            return;
        }
        if (e.Button == MouseButtons.Right) { if (!Ocupado) MenuDoObjeto(e.Location); return; }
        if (e.Button != MouseButtons.Left || Ocupado) return;

        PointF p = NaImagem(e.Location);

        // As alcas do selecionado funcionam com qualquer ferramenta
        int a = AlcaEm(e.Location);
        if (a >= 0) { ComecarGesto(Gesto.Puxar, a, p); return; }

        if (ferramenta == Ferramenta.Mover || ferramenta == Ferramenta.Texto)
        {
            Camada c = ObjetoEm(p, ferramenta == Ferramenta.Texto);
            if (c != null)
            {
                if (c != selecionada) Selecionar(c);
                if (e.Clicks >= 2 && c is CamadaTexto) { EditarTexto((CamadaTexto)c, false); return; }
                ComecarGesto(Gesto.Mover, -1, p);
                return;
            }
            Selecionar(null);
            if (ferramenta == Ferramenta.Mover) ComecarArraste(e.Location);
            else EditarTexto(NovoTexto(p), true);
            return;
        }

        // Com as outras ferramentas, o que esta selecionado continua mexivel
        if (selecionada != null && selecionada.Acerta(p, FolgaMouse)) { ComecarGesto(Gesto.Mover, -1, p); return; }
        Selecionar(null);

        if (ferramenta == Ferramenta.Recortar)
        {
            recortando = true;
            cantoRecorte = fimRecorte = Limitado(p);
            return;
        }

        if (ferramenta == Ferramenta.Borracha)
        {
            versaoQuadro = quadro.Versao;
            quadro.ComecarTraco(ferramenta, cor, Tamanhos[indiceTamanho], p);
            desenhando = true;
            tela.Invalidate();
            return;
        }

        desenho = NovoDesenho(ferramenta, p);
        InvalidarObjeto(desenho);
    }

    void ComecarArraste(Point p)
    {
        arrastando = true;
        arrasteMouse = p;
        arrasteVista = new PointF(ox, oy);
        tela.Cursor = Cursors.Hand;
    }

    void ComecarGesto(Gesto g, int alca, PointF p)
    {
        gesto = g;
        alcaGesto = alca;
        inicioGesto = ultimoGesto = p;
        copiaGesto = selecionada.Copia();
        antesGesto = CopiaDe(camadas);
        gestoMudou = false;
        if (alca >= 0) tela.Cursor = CursorDaAlca(alca);
        else tela.Cursor = Cursors.SizeAll;
    }

    Camada NovoDesenho(Ferramenta f, PointF p)
    {
        int t = Tamanhos[indiceTamanho];
        inicioDesenho = p;
        if (f == Ferramenta.Lapis || f == Ferramenta.Marca)
        {
            CamadaTraco c = new CamadaTraco();
            c.Cor = cor;
            c.Marca = f == Ferramenta.Marca;
            c.Espessura = c.Marca ? Math.Max(10, t * 3) : t;
            c.Pontos.Add(p);
            return c;
        }
        if (f == Ferramenta.Borrar || f == Ferramenta.BorrarArea)
        {
            CamadaBorrao b = new CamadaBorrao();
            b.Traco = f == Ferramenta.Borrar;
            b.Espessura = t;
            b.Pontos.Add(p);
            b.Area = new RectangleF(p, SizeF.Empty);
            return b;
        }
        CamadaForma fo = new CamadaForma();
        fo.Tipo = f;
        fo.A = fo.B = p;
        fo.Cor = cor;
        fo.Espessura = t;
        return fo;
    }

    void ContinuarDesenho(PointF p)
    {
        CamadaTraco tr = desenho as CamadaTraco;
        CamadaBorrao b = desenho as CamadaBorrao;
        CamadaForma f = desenho as CamadaForma;
        if (tr != null) { if (Geo.Distancia(tr.Pontos[tr.Pontos.Count - 1], p) * zoom >= 0.5f) tr.Pontos.Add(p); }
        else if (b != null && b.Traco) { if (Geo.Distancia(b.Pontos[b.Pontos.Count - 1], p) * zoom >= 0.5f) b.Pontos.Add(p); }
        else if (b != null) b.Area = Quadro.Retangulo(inicioDesenho, p);
        else if (f != null) f.B = p;
    }

    static bool Valido(Camada c)
    {
        CamadaForma f = c as CamadaForma;
        if (f != null) return f.Valida;
        CamadaBorrao b = c as CamadaBorrao;
        if (b != null) return b.Valida;
        return true;
    }

    void MouseMoveu(object s, MouseEventArgs e)
    {
        Point velho = mouse;
        mouse = e.Location;
        PointF p = NaImagem(e.Location);

        if (arrastando)
        {
            ox = arrasteVista.X + e.X - arrasteMouse.X;
            oy = arrasteVista.Y + e.Y - arrasteMouse.Y;
            ajustada = false;
            AjustarCaixaTexto();
            tela.Invalidate();
            return;
        }

        if (gesto != Gesto.Nenhum)
        {
            // Um tremido no clique nao conta como arrastar
            if (!gestoMudou && Geo.Distancia(p, inicioGesto) * zoom < 3) return;
            InvalidarObjeto(selecionada);
            if (gesto == Gesto.Mover) selecionada.Mover(p.X - ultimoGesto.X, p.Y - ultimoGesto.Y);
            else selecionada.Puxar(copiaGesto, alcaGesto, p, (ModifierKeys & Keys.Shift) != 0);
            ultimoGesto = p;
            gestoMudou = true;
            InvalidarObjeto(selecionada);
            return;
        }

        if (desenhando) InvalidarImagem(quadro.MoverTraco(p));
        else if (desenho != null)
        {
            InvalidarObjeto(desenho);
            ContinuarDesenho(p);
            InvalidarObjeto(desenho);
        }
        else if (recortando)
        {
            fimRecorte = Limitado(p);
            tela.Invalidate();
        }
        else AtualizarSob(e.Location);

        InvalidarPincel(velho);
        InvalidarPincel(mouse);
    }

    // Contorno fino no que esta embaixo do mouse e o cursor certo para cada lugar
    void AtualizarSob(Point tp)
    {
        PointF p = NaImagem(tp);
        Camada novo = null;
        if (editando == null)
        {
            if (ferramenta == Ferramenta.Mover) novo = ObjetoEm(p, false);
            else if (ferramenta == Ferramenta.Texto) novo = ObjetoEm(p, true);
        }
        if (novo != sobMouse)
        {
            InvalidarObjeto(sobMouse);
            sobMouse = novo;
            InvalidarObjeto(novo);
        }
        int a = AlcaEm(tp);
        Cursor c;
        if (espaco) c = Cursors.Hand;
        else if (a >= 0) c = CursorDaAlca(a);
        else if (novo != null || (selecionada != null && selecionada.Acerta(p, FolgaMouse))) c = Cursors.SizeAll;
        else c = CursorDaFerramenta();
        if (tela.Cursor != c) tela.Cursor = c;
    }

    void MouseSoltou(object s, MouseEventArgs e)
    {
        if (arrastando)
        {
            arrastando = false;
            tela.Cursor = CursorDaFerramenta();
            PosicionarBarra();
            tela.Invalidate();
            return;
        }

        if (gesto != Gesto.Nenhum)
        {
            gesto = Gesto.Nenhum;
            if (gestoMudou) Registrar(new Acao { Camadas = antesGesto });
            antesGesto = null;
            copiaGesto = null;
            if (gestoMudou)
            {
                CamadaTexto t = selecionada as CamadaTexto;
                if (t != null) modeloTexto = (CamadaTexto)t.Copia();
                MontarBarra();   // o tamanho da letra pode ter mudado
            }
            AtualizarSob(e.Location);
            tela.Invalidate();
            return;
        }

        if (desenhando)
        {
            desenhando = false;
            quadro.TerminarTraco();
            if (quadro.Versao != versaoQuadro) Registrar(new Acao { Pixels = true });
            tela.Invalidate();
        }
        else if (desenho != null)
        {
            Camada d = desenho;
            desenho = null;
            if (Valido(d))
            {
                List<Camada> antes = CopiaDe(camadas);
                camadas.Add(d);
                Registrar(new Acao { Camadas = antes });
            }
            InvalidarObjeto(d);
        }
        else if (recortando)
        {
            recortando = false;
            Rectangle r = Rectangle.Intersect(Rectangle.Round(Quadro.Retangulo(cantoRecorte, fimRecorte)), new Rectangle(0, 0, quadro.Largura, quadro.Altura));
            List<Camada> antes = CopiaDe(camadas);
            if (quadro.Recortar(r))
            {
                // Os objetos ficam onde estavam em cima da imagem
                foreach (Camada c in camadas) c.Mover(-r.X, -r.Y);
                Registrar(new Acao { Pixels = true, Camadas = antes });
                Ajustar();
            }
            tela.Invalidate();
        }
    }

    PointF Limitado(PointF p)
    {
        return new PointF(Math.Max(0, Math.Min(quadro.Largura, p.X)), Math.Max(0, Math.Min(quadro.Altura, p.Y)));
    }

    // ---- Imagem por cima ----
    public void ColocarImagem(Bitmap img)
    {
        FecharTexto(true);
        imagens.Add(img);
        float w = img.Width, h = img.Height;
        // Maior que a imagem de fundo: entra reduzida, para as alcas ficarem a vista
        float esc = Math.Min(1f, Math.Min(quadro.Largura * 0.6f / w, quadro.Altura * 0.6f / h));
        w *= esc; h *= esc;
        CamadaImagem c = new CamadaImagem(img, new RectangleF((quadro.Largura - w) / 2, (quadro.Altura - h) / 2, w, h));
        List<Camada> antes = CopiaDe(camadas);
        camadas.Add(c);
        Registrar(new Acao { Camadas = antes });
        TrocarFerramenta(Ferramenta.Mover);   // para dar para pegar ela de novo depois
        Selecionar(c);
    }

    void MenuImagem()
    {
        ContextMenuStrip m = CoresMenu.NovoMenu();
        ToolStripMenuItem arquivo = new ToolStripMenuItem("Escolher arquivo...");
        arquivo.Click += delegate { ImagemDeArquivo(); };
        ToolStripMenuItem colar = new ToolStripMenuItem("Colar da \u00e1rea de transfer\u00eancia (Ctrl+V)");
        colar.Click += delegate { Colar(); };
        colar.Enabled = Clipboard.ContainsImage();
        m.Items.Add(arquivo);
        m.Items.Add(colar);

        bool primeira = true;
        foreach (Item it in Historico.Itens)
        {
            if (!it.Imagem) continue;
            if (primeira) { m.Items.Add(new ToolStripSeparator()); primeira = false; }
            ToolStripMenuItem i = new ToolStripMenuItem(Tema.Hora(it.Hora) + Tema.Ponto + it.Info);
            i.Image = it.Mini;
            i.ImageScaling = ToolStripItemImageScaling.None;
            string caminho = it.Caminho;
            i.Click += delegate { ImagemDe(caminho); };
            m.Items.Add(i);
        }
        m.Closed += delegate { BeginInvoke(new MethodInvoker(m.Dispose)); };
        m.Show(botaoImagem, new Point(0, botaoImagem.Height));
    }

    void ImagemDe(string caminho)
    {
        try { ColocarImagem(Historico.LerImagem(caminho)); }
        catch (Exception ex)
        {
            App.Log("Erro ao abrir imagem no editor: " + ex.Message);
            Avisar("N\u00e3o consegui abrir essa imagem.", true);
        }
    }

    void ImagemDeArquivo()
    {
        using (OpenFileDialog d = new OpenFileDialog())
        {
            d.Title = "Escolher imagem";
            d.Filter = "Imagens|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp|Todos os arquivos|*.*";
            if (d.ShowDialog(this) == DialogResult.OK) ImagemDe(d.FileName);
        }
    }

    void Colar()
    {
        try
        {
            if (!Clipboard.ContainsImage()) { Avisar("N\u00e3o tem imagem na \u00e1rea de transfer\u00eancia.", true); return; }
            Image img = Clipboard.GetImage();
            if (img != null) ColocarImagem(img as Bitmap ?? new Bitmap(img));
        }
        catch (Exception ex)
        {
            App.Log("Erro ao colar no editor: " + ex.Message);
            Avisar("N\u00e3o consegui colar.", true);
        }
    }

    // ---- Texto ----
    CamadaTexto NovoTexto(PointF p)
    {
        CamadaTexto t;
        if (modeloTexto != null) t = (CamadaTexto)modeloTexto.Copia();
        else
        {
            t = new CamadaTexto();
            t.Tamanho = Math.Max(24, (float)Math.Round(Math.Min(quadro.Largura, quadro.Altura) / 22f));
        }
        t.Texto = "";
        t.Cor = cor;
        t.Pos = new PointF(p.X - t.Folga, p.Y - t.Folga - t.Tamanho * 0.6f);
        return t;
    }

    internal void EditarTexto(CamadaTexto t, bool nova)
    {
        if (caixaTexto != null) FecharTexto(true);
        antesTexto = CopiaDe(camadas);
        if (nova) camadas.Add(t);
        textoNovo = nova;
        textoMudou = false;
        editando = t;

        caixaTexto = new TextBox();
        caixaTexto.Multiline = true;
        caixaTexto.AcceptsReturn = false;
        caixaTexto.WordWrap = false;
        caixaTexto.BorderStyle = BorderStyle.None;
        caixaTexto.Text = t.Texto;
        caixaTexto.TextChanged += delegate
        {
            if (editando == null || caixaTexto == null) return;
            editando.Texto = caixaTexto.Text;
            textoMudou = true;
            AjustarCaixaTexto();
            PosicionarBarra();
        };
        tela.Controls.Add(caixaTexto);
        AjustarCaixaTexto();
        Selecionar(t);
        caixaTexto.Focus();
        caixaTexto.SelectionStart = caixaTexto.Text.Length;
        rotuloDica.ForeColor = Tema.Suave;
        rotuloDica.Text = "Escreva o texto. Enter confirma, Shift+Enter pula linha, Esc cancela.";
        InvalidarObjeto(t);
    }

    // A caixa de digitar fica em cima do texto, com a mesma letra e o mesmo zoom
    void AjustarCaixaTexto()
    {
        if (caixaTexto == null || editando == null) return;
        CamadaTexto t = editando;
        Font nova = t.FonteNaTela(zoom);
        caixaTexto.Font = nova;
        if (fonteCaixa != null) fonteCaixa.Dispose();
        fonteCaixa = nova;
        caixaTexto.ForeColor = t.Cor;
        caixaTexto.BackColor = !t.Fundo.IsEmpty ? Color.FromArgb(255, t.Fundo) :
                               t.Cor.GetBrightness() > 0.5f ? Color.FromArgb(30, 30, 37) : Color.FromArgb(235, 235, 240);
        caixaTexto.TextAlign = t.Alinhamento == StringAlignment.Center ? HorizontalAlignment.Center :
                               t.Alinhamento == StringAlignment.Far ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        string medir = caixaTexto.Text.Length == 0 ? "Texto" : caixaTexto.Text;
        if (medir.EndsWith("\n")) medir += " ";
        Size m = TextRenderer.MeasureText(medir + " ", nova);
        caixaTexto.Size = new Size(m.Width + 12, m.Height + 6);
        PointF onde = NaTela(new PointF(t.Pos.X + t.Folga, t.Pos.Y + t.Folga));
        caixaTexto.Location = new Point((int)Math.Round(onde.X) - 3, (int)Math.Round(onde.Y));
    }

    internal void FecharTexto(bool gravar)
    {
        if (caixaTexto == null) return;
        TextBox c = caixaTexto;
        CamadaTexto t = editando;
        string texto = c.Text;
        caixaTexto = null;
        editando = null;
        tela.Controls.Remove(c);
        c.Dispose();
        if (fonteCaixa != null) { fonteCaixa.Dispose(); fonteCaixa = null; }

        if (!gravar)
        {
            camadas = antesTexto;   // Esc: volta como estava, inclusive cor e letra
            selecionada = null;
            Selecionar(null);
        }
        else if (texto.Trim().Length == 0)
        {
            camadas.Remove(t);
            if (!textoNovo) Registrar(new Acao { Camadas = antesTexto });
            Selecionar(null);
        }
        else
        {
            t.Texto = texto;
            if (textoNovo || textoMudou) Registrar(new Acao { Camadas = antesTexto });
            modeloTexto = (CamadaTexto)t.Copia();
            Selecionar(t);
        }
        antesTexto = null;
        tela.Focus();
        AtualizarBotoes();
        tela.Invalidate();
    }

    // ---- Acoes ----
    public void Desfazer()
    {
        if (caixaTexto != null) { FecharTexto(false); return; }
        if (Ocupado || desfazer.Count == 0) return;
        Acao a = desfazer[desfazer.Count - 1];
        desfazer.RemoveAt(desfazer.Count - 1);
        // Passo de pixels antigo demais: o quadro ja esqueceu, entao para aqui
        if (a.Pixels && !quadro.Desfazer()) { desfazer.Clear(); AtualizarBotoes(); return; }
        Trocar(a);
        refazer.Add(a);
        DepoisDeTrocar();
    }

    public void Refazer()
    {
        if (caixaTexto != null || Ocupado || refazer.Count == 0) return;
        Acao a = refazer[refazer.Count - 1];
        refazer.RemoveAt(refazer.Count - 1);
        if (a.Pixels && !quadro.Refazer()) { refazer.Clear(); AtualizarBotoes(); return; }
        Trocar(a);
        desfazer.Add(a);
        DepoisDeTrocar();
    }

    void Trocar(Acao a)
    {
        if (a.Camadas != null)
        {
            List<Camada> atual = camadas;
            camadas = a.Camadas;
            a.Camadas = atual;
        }
        int v = versao;
        versao = a.Versao;
        a.Versao = v;
        sobMouse = null;
        Selecionar(null);
    }

    // Desfazer um recorte muda o tamanho da imagem
    void DepoisDeTrocar()
    {
        if (ajustada) Ajustar();
        AtualizarBotoes();
        tela.Invalidate();
    }

    // A imagem final: fundo com os objetos por cima
    internal Bitmap Composta()
    {
        Bitmap b = new Bitmap(quadro.Largura, quadro.Altura, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(b))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(quadro.Imagem, new Rectangle(0, 0, b.Width, b.Height));
            g.CompositingMode = CompositingMode.SourceOver;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            Compositor.Desenhar(b, g, camadas, null, null, 1, 0, 0, PassoBorrao);
        }
        return b;
    }

    public void Copiar()
    {
        FecharTexto(true);
        bool ok;
        using (Bitmap final = Composta()) ok = App.CopiarEdicao(final, Alterado);
        if (ok)
        {
            versaoSalva = versao;
            quadro.MarcarSalvo();
            Avisar("\u2713  Copiada. Cole onde quiser com Ctrl+V.", false);
        }
        else Avisar("N\u00e3o consegui copiar. Tente de novo.", true);
    }

    void SalvarComo()
    {
        FecharTexto(true);
        using (SaveFileDialog d = new SaveFileDialog())
        {
            d.Title = "Salvar imagem como";
            d.Filter = "Imagem PNG (*.png)|*.png|Imagem JPG (*.jpg)|*.jpg|Bitmap (*.bmp)|*.bmp";
            d.FileName = "imagem-" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".png";
            d.DefaultExt = "png";
            d.AddExtension = true;
            d.OverwritePrompt = true;
            d.RestoreDirectory = true;
            if (Directory.Exists(Config.PastaPrints)) d.InitialDirectory = Config.PastaPrints;
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                using (Bitmap final = Composta()) Historico.Gravar(final, d.FileName);
                versaoSalva = versao;
                quadro.MarcarSalvo();
                Avisar("\u2713  Salvo em " + d.FileName, false);
            }
            catch (Exception ex)
            {
                App.Log("Erro ao salvar edicao: " + ex.Message);
                Avisar("N\u00e3o consegui salvar: " + ex.Message, true);
            }
        }
    }

    // ---- Teclado ----
    protected override bool ProcessCmdKey(ref Message msg, Keys k)
    {
        if (caixaTexto != null)
        {
            CamadaTexto t = editando;
            switch (k)
            {
                case Keys.Escape: FecharTexto(false); return true;
                case Keys.Enter:  FecharTexto(true); return true;
                case Keys.Shift | Keys.Enter: caixaTexto.SelectedText = "\r\n"; return true;
                case Keys.Control | Keys.N:
                case Keys.Control | Keys.B: Mudar(delegate { t.Estilo ^= FontStyle.Bold; }); return true;
                case Keys.Control | Keys.I: Mudar(delegate { t.Estilo ^= FontStyle.Italic; }); return true;
                case Keys.Control | Keys.U: Mudar(delegate { t.Estilo ^= FontStyle.Underline; }); return true;
            }
            return base.ProcessCmdKey(ref msg, k);
        }

        switch (k)
        {
            case Keys.Control | Keys.Z:              Desfazer(); return true;
            case Keys.Control | Keys.Y:
            case Keys.Control | Keys.Shift | Keys.Z: Refazer(); return true;
            case Keys.Control | Keys.C:              Copiar(); return true;
            case Keys.Control | Keys.S:              SalvarComo(); return true;
            case Keys.Control | Keys.V:              Colar(); return true;
            case Keys.Control | Keys.D:              Duplicar(); return true;
            case Keys.Control | Keys.D0:
            case Keys.Control | Keys.NumPad0:        Ajustar(); return true;
            case Keys.OemOpenBrackets:               MudarTamanho(-1); return true;
            case Keys.OemCloseBrackets:              MudarTamanho(1); return true;
            case Keys.PageUp:                        Reordenar(1); return true;
            case Keys.PageDown:                      Reordenar(-1); return true;
            case Keys.Delete:
            case Keys.Back:                          Excluir(); return true;
            case Keys.Enter:
                if (selecionada is CamadaTexto) EditarTexto((CamadaTexto)selecionada, false);
                return true;
            case Keys.Escape:
                if (desenhando) { desenhando = false; quadro.CancelarTraco(); tela.Invalidate(); }
                else if (desenho != null) { InvalidarObjeto(desenho); desenho = null; }
                else if (recortando) { recortando = false; tela.Invalidate(); }
                else if (gesto != Gesto.Nenhum) { }
                else if (selecionada != null) Selecionar(null);
                else Close();
                return true;
        }

        if (selecionada != null && !Ocupado)
        {
            float passo = (k & Keys.Shift) != 0 ? 10 : 1;
            switch (k & ~Keys.Shift)
            {
                case Keys.Left:  Empurrar(-passo, 0); return true;
                case Keys.Right: Empurrar(passo, 0); return true;
                case Keys.Up:    Empurrar(0, -passo); return true;
                case Keys.Down:  Empurrar(0, passo); return true;
            }
        }

        switch (k)
        {
            case Keys.V: TrocarFerramenta(Ferramenta.Mover); return true;
            case Keys.L: TrocarFerramenta(Ferramenta.Lapis); return true;
            case Keys.M: TrocarFerramenta(Ferramenta.Marca); return true;
            case Keys.E: TrocarFerramenta(Ferramenta.Borracha); return true;
            case Keys.B: TrocarFerramenta(Ferramenta.Borrar); return true;
            case Keys.A: TrocarFerramenta(Ferramenta.BorrarArea); return true;
            case Keys.S: TrocarFerramenta(Ferramenta.Seta); return true;
            case Keys.R: TrocarFerramenta(Ferramenta.Retangulo); return true;
            case Keys.O: TrocarFerramenta(Ferramenta.Elipse); return true;
            case Keys.T: TrocarFerramenta(Ferramenta.Texto); return true;
            case Keys.C: TrocarFerramenta(Ferramenta.Recortar); return true;
            case Keys.I: MenuImagem(); return true;
        }
        return base.ProcessCmdKey(ref msg, k);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Space && !espaco && caixaTexto == null)
        {
            espaco = true;
            tela.Cursor = Cursors.Hand;
            InvalidarPincel(mouse);
            e.Handled = true;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.KeyCode == Keys.Space && espaco)
        {
            espaco = false;
            tela.Cursor = CursorDaFerramenta();
            InvalidarPincel(mouse);
        }
    }

    // ---- Abrir e fechar ----
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Ajustar();
        tela.Focus();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (saindo || e.CloseReason != CloseReason.UserClosing) return;

        FecharTexto(true);
        if (Alterado && MessageBox.Show(this,
                "Fechar sem copiar nem salvar as altera\u00e7\u00f5es?",
                "Editor de imagem", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            e.Cancel = true;
            return;
        }
        saindo = true;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        App.Aparar();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            quadro.Dispose();
            foreach (Bitmap b in imagens) b.Dispose();
            imagens.Clear();
            if (buffer != null) { buffer.Dispose(); buffer = null; }
            if (fonteCaixa != null) { fonteCaixa.Dispose(); fonteCaixa = null; }
            xadrez.Dispose();
            dicas.Dispose();
            apagaAviso.Dispose();
            icone.Dispose();
        }
        base.Dispose(disposing);
    }
}

// ---------------------------------------------------------------------
// 9. PROGRAMA: icone na bandeja, atalhos e colar
// ---------------------------------------------------------------------
class App : ApplicationContext
{
    const string ChaveIniciar = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string NomeIniciar  = "TrajadoTools";
    const string NomeAntigo   = "ClipHistorico";
    static readonly string TextoBandeja = Config.Nome;

    readonly Nucleo nucleo;
    readonly NotifyIcon bandeja;
    readonly Icon icone;
    readonly Timer repetir;
    readonly Timer limpeza;
    static App instancia;
    Janela janela;
    IntPtr anterior;
    uint ultimaSeq;
    TelaRecorte recorte;
    int tentativas;
    bool pausado;
    readonly SynchronizationContext contexto;

    public App()
    {
        // Devolve o resultado das gravacoes para a thread da janela
        contexto = new WindowsFormsSynchronizationContext();

        Config.Carregar();
        Historico.Carregar();

        nucleo = new Nucleo();
        nucleo.CopiaDetectada += delegate { LerAreaDeTransferencia(); };
        nucleo.AcaoPedida     += Executar;
        ultimaSeq = Nativo.GetClipboardSequenceNumber();

        // Se outro programa estiver usando a area de transferencia, tenta de novo
        repetir = new Timer();
        repetir.Interval = 150;
        repetir.Tick += delegate { repetir.Stop(); LerAreaDeTransferencia(); };

        // Acorda so quando o proximo item vence, em vez de ficar verificando
        instancia = this;
        limpeza = new Timer();
        limpeza.Tick += delegate { LimparVencidos(); };
        AgendarLimpeza();

        icone = Tema.CriarIcone(SystemInformation.SmallIconSize.Width);   // perto do relogio: o tamanho pequeno
        bandeja = new NotifyIcon();
        bandeja.Icon = icone;
        bandeja.Text = TextoBandeja;
        bandeja.ContextMenuStrip = CriarMenu();
        bandeja.MouseClick += delegate(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) Alternar(Janela.PgHistorico);
        };
        bandeja.Visible = true;

        if (!nucleo.GanchoOk)
            bandeja.ShowBalloonTip(5000, TextoBandeja,
                "N\u00e3o foi poss\u00edvel ativar os atalhos de teclado. Clique no \u00edcone para abrir.", ToolTipIcon.Warning);

        // Replay instantaneo: comeca a gravar em fundo, se estiver ligado
        ConfigClipe.Carregar();
        Gravacao.Recuperar();
        Replay.Preparar(contexto);
        MigrarIniciar();

        // Otimizacao (v2.4): modo jogo (vigia do BlueStacks), menu do botao
        // direito, pedidos que chegam dele e limpeza automatica da RAM
        ModoJogo.Iniciar();
        ModoJogo.Mudou += ModoJogoMudou;
        MenuDireito.Aplicar(Config.MenuDireito);
        CanalAcoes.Ouvir(delegate(string acao) { contexto.Post(delegate { ExecutarAcao(acao); }, null); });
        autoRam = new Timer();
        autoRam.Interval = 15000;
        autoRam.Tick += delegate { VigiarRam(); };
        autoRam.Start();
        if (AcaoInicial != null) { string a = AcaoInicial; AcaoInicial = null; contexto.Post(delegate { ExecutarAcao(a); }, null); }

        // Player de musica (v2.5): so carrega a fila e as favoritas; nada toca sozinho
        Musica.Iniciar(contexto);
        Musica.Mudou += MusicaMudou;
        Musica.Comecou += delegate(Faixa f)
        {
            if (!avisarFaixa) return;
            avisarFaixa = false;
            Aviso.Mostrar("♪ " + f.Titulo, f.Info, Tema.Destaque);
        };

        Aparar();
    }

    // ---- Player de musica (Ctrl + Alt + M) ----
    bool avisarFaixa;   // tecla de midia com a janela fechada: mostra o nome da proxima

    void AlternarMusica()
    {
        JanelaMusica j = JanelaMusica.Atual;
        if (j == null) { AbrirMusica(); return; }
        if (j.WindowState == FormWindowState.Minimized) j.WindowState = FormWindowState.Normal;
        else if (Nativo.GetForegroundWindow() == j.Handle) { j.Close(); return; }
        j.Activate();
        Nativo.SetForegroundWindow(j.Handle);
    }

    void AbrirMusica()
    {
        if (JanelaMusica.Atual != null) { AlternarMusica(); return; }
        if (janela != null) janela.Fechar();
        JanelaMusica j = new JanelaMusica();
        j.Show();
        j.Activate();
        Nativo.SetForegroundWindow(j.Handle);
        YtDlp.VerificarAtualizacao(delegate(string v) { App.Log("yt-dlp atualizado para " + v); });
    }

    bool JanelaMusicaNaFrente
    {
        get
        {
            JanelaMusica j = JanelaMusica.Atual;
            return j != null && j.WindowState != FormWindowState.Minimized && Nativo.GetForegroundWindow() == j.Handle;
        }
    }

    void TeclaDeMidia(int vk)
    {
        bool avisar = !JanelaMusicaNaFrente;
        switch (vk)
        {
            case 0xB3:   // tocar / pausar
                Musica.PausarOuContinuar();
                if (avisar && Musica.Atual != null)
                {
                    if (Musica.Aberta) Aviso.Mostrar(Musica.Tocando ? "♪ " + Musica.Atual.Titulo : "Música pausada", Musica.Tocando ? Musica.Atual.Info : Musica.Atual.Titulo, Tema.Destaque);
                    else avisarFaixa = true;
                }
                break;
            case 0xB0: avisarFaixa = avisar; Musica.Proxima(); break;
            case 0xB1: avisarFaixa = avisar; Musica.Anterior(); if (Musica.Aberta) avisarFaixa = false; break;
            case 0xB2: if (Musica.Tocando) Musica.PausarOuContinuar(); break;
        }
    }

    // Cada clique do botao que gira: 2%, igual ao Windows. O arquivo com o
    // volume so e gravado quando o botao para de girar (girar rapido manda
    // dezenas de cliques por segundo).
    System.Windows.Forms.Timer salvarVolume;
    int volumeAntesDoMudo = 70;

    // Apertar o botao do volume (pedido do dono, 20/12/2026):
    //   um clique     -> pausa / continua
    //   dois cliques  -> proxima musica
    //   segurar       -> musica muda / volta o som
    // O clique so vira "um clique" depois de 300 ms sem o segundo; segurar e
    // passar de 500 ms apertado. Repeticao do "apertou" enquanto segura e ignorada.
    const int MsSegurar = 500, MsDoisCliques = 300;
    System.Windows.Forms.Timer timerSegurar, timerClique;
    bool botaoApertado, botaoSegurou;
    int cliquesDoBotao;

    void BotaoDoVolume(bool desce)
    {
        if (timerSegurar == null)
        {
            timerSegurar = new System.Windows.Forms.Timer();
            timerSegurar.Interval = MsSegurar;
            timerSegurar.Tick += delegate
            {
                timerSegurar.Stop();
                if (!botaoApertado) return;
                botaoSegurou = true;
                cliquesDoBotao = 0;
                timerClique.Stop();
                GirouVolume(0);
            };
            timerClique = new System.Windows.Forms.Timer();
            timerClique.Interval = MsDoisCliques;
            timerClique.Tick += delegate
            {
                timerClique.Stop();
                int n = cliquesDoBotao;
                cliquesDoBotao = 0;
                if (n == 1) TeclaDeMidia(0xB3);   // tocar / pausar, com o aviso de sempre
            };
        }

        if (desce)
        {
            if (botaoApertado) return;   // repeticao de quem esta segurando
            botaoApertado = true;
            botaoSegurou = false;
            timerClique.Stop();          // o segundo clique pode virar "segurar"
            timerSegurar.Stop();
            timerSegurar.Start();
            return;
        }

        bool estavaApertado = botaoApertado;
        botaoApertado = false;
        timerSegurar.Stop();
        if (!estavaApertado || botaoSegurou) return;

        cliquesDoBotao++;
        if (cliquesDoBotao >= 2)
        {
            cliquesDoBotao = 0;
            TeclaDeMidia(0xB0);   // proxima
            return;
        }
        timerClique.Stop();
        timerClique.Start();
    }

    // passo 0 = apertou o botao: musica muda, e apertar de novo volta ao volume de antes
    void GirouVolume(int passo)
    {
        if (passo == 0)
        {
            if (Musica.Volume > 0) { volumeAntesDoMudo = Musica.Volume; Musica.DefinirVolume(0); }
            else Musica.DefinirVolume(Math.Max(10, volumeAntesDoMudo));
        }
        else Musica.DefinirVolume(Musica.Volume + passo);
        JanelaMusica j = JanelaMusica.Atual;
        if (j != null && !j.IsDisposed) j.SincronizarVolume();
        if (!JanelaMusicaNaFrente)
            Aviso.Atualizar("♪ Volume da música", Musica.Volume == 0 ? "mudo" : Musica.Volume + "%", Tema.Destaque);

        if (salvarVolume == null)
        {
            salvarVolume = new System.Windows.Forms.Timer();
            salvarVolume.Interval = 1500;
            salvarVolume.Tick += delegate { salvarVolume.Stop(); Musica.SalvarEstado(); };
        }
        salvarVolume.Stop();
        salvarVolume.Start();
    }

    // O nome da musica aparece ao passar o mouse no icone perto do relogio
    void MusicaMudou()
    {
        Faixa f = Musica.Atual;
        string t = TextoBandeja;
        if (f != null && (Musica.Tocando || Musica.Carregando)) t = "♪ " + f.Titulo + (f.Artista.Length > 0 ? " • " + f.Artista : "");
        if (pausado) t = TextoBandeja + " (pausado)";
        if (t.Length > 63) t = t.Substring(0, 62) + "…";
        try { bandeja.Text = t; } catch { }
        DiscordPresenca.Atualizar(f, Musica.Tocando, Musica.Posicao, Musica.Duracao);
    }

    // ---- Otimizacao (janela propria no Win + X desde a v2.4.2) ----
    Janela janelaOtim;

    void AlternarOtimizacao()
    {
        if (janelaOtim != null) { janelaOtim.Fechar(); return; }
        AbrirOtimizacao();
    }

    void AbrirOtimizacao()
    {
        if (janelaOtim != null) { janelaOtim.Activate(); return; }
        if (janela != null) janela.Fechar();
        janelaOtim = new Janela(nucleo, Janela.PgOtimizacao, true);
        janelaOtim.FormClosed += delegate { janelaOtim = null; Aparar(); };
        janelaOtim.Show();
        janelaOtim.Activate();
        Nativo.SetForegroundWindow(janelaOtim.Handle);
    }

    public static string AcaoInicial;   // --acao com o programa ainda fechado
    Timer autoRam;
    DateTime ultimaRamAuto = DateTime.MinValue;
    ToolStripMenuItem itemModoJogo;

    // Acima do limite escolhido, esvazia a memoria dos outros programas (no
    // maximo a cada 2 minutos, para nao ficar brigando com o Windows)
    void VigiarRam()
    {
        if (Config.AutoRam <= 0 || (DateTime.Now - ultimaRamAuto).TotalMinutes < 2) return;
        ulong usado, total;
        if (Otimizacao.Memoria(out usado, out total) < Config.AutoRam) return;
        ultimaRamAuto = DateTime.Now;
        ThreadPool.QueueUserWorkItem(delegate { Otimizacao.LiberarRam(); });
    }

    void AtualizarMenuJogo()
    {
        if (itemModoJogo != null) itemModoJogo.Checked = ModoJogo.Ligado;
    }

    // O aviso e o som saem no ModoJogoMudou: valem para o atalho, a aba, o
    // botao direito e o automatico do BlueStacks
    public static void AlternarModoJogo()
    {
        if (ModoJogo.Ligado) ModoJogo.Desligar();
        else ModoJogo.Ligar(false);
    }

    // Mensagem na tela a cada vez que o modo jogo liga ou desliga (pedido do
    // dono, 01/12/2026). O aviso fica por cima do jogo em tela cheia e nao sai
    // nos clipes. O som de dois toques saiu em 04/12/2026: incomodava.
    void ModoJogoMudou()
    {
        AtualizarMenuJogo();
        if (ModoJogo.Ligado)
            Aviso.Mostrar(ModoJogo.LigadoSozinho ? "Modo jogo ligado (BlueStacks aberto)" : "Modo jogo ligado", ModoJogo.UltimoResumo, Tema.Sucesso);
        else
            Aviso.Mostrar("Modo jogo desligado", "Energia, prioridade e relógio do Windows voltaram ao normal", Tema.Suave);
    }

    // Pedido do menu do botao direito (ou do proprio programa)
    public void ExecutarAcao(string acao)
    {
        switch (acao)
        {
            case "abrir": AbrirOtimizacao(); return;
            case "janela": Abrir(Janela.PgHistorico); return;   // atalho da area de trabalho
            case "jogo": AlternarModoJogo(); return;
            case "musica": AbrirMusica(); return;
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            string titulo = null, texto = null;
            Color cor = Tema.Sucesso;
            try
            {
                switch (acao)
                {
                    case "limpar":
                        {
                            long total = 0;
                            foreach (Otimizacao.Categoria c in Otimizacao.Categorias())
                                if (c.MarcadaPadrao && !c.Admin && !c.Lixeira) total += Otimizacao.Limpar(c);
                            titulo = "Temporários limpos"; texto = Otimizacao.Tamanho(total) + " liberados";
                            break;
                        }
                    case "ram":
                        titulo = "RAM liberada"; texto = Otimizacao.LiberarRam() + " MB devolvidos ao Windows";
                        break;
                    case "cache":
                        {
                            int r = Otimizacao.ComoAdmin("cache-ram");
                            if (r == -1223) return;
                            titulo = r >= 0 ? "Cache da RAM limpo" : "Não deu para limpar o cache";
                            texto = r >= 0 ? "A memória em espera foi esvaziada" : "Precisa da permissão de administrador";
                            if (r < 0) cor = Tema.Perigo;
                            break;
                        }
                    case "lixeira":
                        {
                            Otimizacao.Categoria lix = Otimizacao.Categorias().Find(x => x.Lixeira);
                            titulo = "Lixeira esvaziada"; texto = Otimizacao.Tamanho(Otimizacao.Limpar(lix)) + " liberados";
                            break;
                        }
                    case "explorer":
                        Otimizacao.ReiniciarExplorer();
                        titulo = "Explorer reiniciado"; texto = "Barra de tarefas e área de trabalho recarregadas";
                        break;
                }
            }
            catch (Exception ex) { Log("Erro na ação " + acao + ": " + ex.Message); titulo = "Não deu"; texto = ex.Message; cor = Tema.Perigo; }
            if (titulo != null) contexto.Post(delegate { Aviso.Mostrar(titulo, texto, cor); }, null);
        });
    }

    ContextMenuStrip CriarMenu()
    {
        ContextMenuStrip menu = CoresMenu.NovoMenu();

        ToolStripMenuItem abrir = new ToolStripMenuItem("Abrir hist\u00f3rico");
        abrir.Font = Tema.Negrito;
        abrir.Click += delegate { Abrir(Janela.PgHistorico); };

        ToolStripMenuItem salvos = new ToolStripMenuItem("Textos salvos");
        salvos.Click += delegate { Abrir(Janela.PgSalvos); };

        ToolStripMenuItem emotes = new ToolStripMenuItem("Emotes");
        emotes.Click += delegate { Abrir(Janela.PgEmotes); };

        ToolStripMenuItem config = new ToolStripMenuItem("Configura\u00e7\u00f5es");
        config.Click += delegate { Abrir(Janela.PgConfig); };

        ToolStripMenuItem otimizar = new ToolStripMenuItem("Otimização");
        otimizar.Click += delegate { AbrirOtimizacao(); };
        itemModoJogo = new ToolStripMenuItem("Modo jogo");
        itemModoJogo.Click += delegate { AlternarModoJogo(); };
        ToolStripMenuItem recortar = new ToolStripMenuItem("Recortar parte da tela");
        recortar.Click += delegate { RecortarTela(); };
        ToolStripMenuItem desenhar = new ToolStripMenuItem("Desenhar na tela");
        desenhar.Click += delegate { Desenho.Alternar(); };
        ToolStripMenuItem musica = new ToolStripMenuItem("Música");
        musica.Click += delegate { AbrirMusica(); };
        ToolStripMenuItem musicaPausar = new ToolStripMenuItem("Pausar música");
        musicaPausar.Click += delegate { Musica.PausarOuContinuar(); };
        ToolStripMenuItem musicaProxima = new ToolStripMenuItem("Próxima música");
        musicaProxima.Click += delegate { Musica.Proxima(); };
        ToolStripMenuItem musicaDiscord = new ToolStripMenuItem("Mostrar a música no Discord");
        musicaDiscord.Click += delegate
        {
            Config.DiscordAtividade = !Config.DiscordAtividade;
            Config.Salvar();
            DiscordPresenca.MudouConfig();
        };

        ToolStripMenuItem pausar = new ToolStripMenuItem("Pausar captura");
        pausar.CheckOnClick = true;
        pausar.CheckedChanged += delegate
        {
            pausado = pausar.Checked;
            if (!pausado) ultimaSeq = Nativo.GetClipboardSequenceNumber();
            bandeja.Text = pausado ? TextoBandeja + " (pausado)" : TextoBandeja;
        };

        ToolStripMenuItem pasta = new ToolStripMenuItem("Abrir pasta de prints");
        pasta.Click += delegate { AbrirPasta(Config.PastaPrints); };

        ToolStripMenuItem galeria = new ToolStripMenuItem("Galeria de prints e clipes");
        galeria.Click += delegate { AlternarGaleria(); };

        ToolStripMenuItem salvarClipe = new ToolStripMenuItem("Salvar clipe agora");
        salvarClipe.Click += delegate { Replay.SalvarClipe(); };

        ToolStripMenuItem replay = new ToolStripMenuItem("Replay instantâneo");
        replay.Click += delegate { Replay.DefinirLigado(!ConfigClipe.Ligado); };

        ToolStripMenuItem gravar = new ToolStripMenuItem("Iniciar gravação");
        gravar.Click += delegate { Gravacao.Alternar(); };
        menu.Opening += delegate
        {
            replay.Checked = ConfigClipe.Ligado;
            gravar.Text = Gravacao.Ativa ? "Parar gravação (" + Gravacao.Tempo + ")" : "Iniciar gravação";
            bool temMusica = Musica.Atual != null && TeclasMidia.Usado;
            musicaPausar.Visible = musicaProxima.Visible = temMusica;
            musicaPausar.Text = Musica.Tocando || Musica.Carregando ? "Pausar música" : "Continuar música";
            musicaDiscord.Checked = Config.DiscordAtividade;
            musicaDiscord.Visible = DiscordPresenca.AppId.Length > 0;
        };

        ToolStripMenuItem limpar = new ToolStripMenuItem("Limpar hist\u00f3rico");
        limpar.Click += delegate
        {
            DialogResult r = MessageBox.Show("Apagar todo o hist\u00f3rico deste computador?\n(Os textos salvos continuam.)",
                TextoBandeja, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;
            Historico.LimparTudo();
            if (janela != null) janela.Recarregar();
            Aparar();
        };

        ToolStripMenuItem sair = new ToolStripMenuItem("Sair");
        sair.Click += delegate { ExitThread(); };

        menu.Items.AddRange(new ToolStripItem[] {
            abrir, salvos, emotes, recortar, desenhar, config, new ToolStripSeparator(),
            otimizar, itemModoJogo, new ToolStripSeparator(),
            musica, musicaPausar, musicaProxima, musicaDiscord, new ToolStripSeparator(),
            galeria, salvarClipe, gravar, replay, new ToolStripSeparator(),
            pausar, pasta, new ToolStripSeparator(), limpar, sair });
        return menu;
    }

    // ---- Atalhos ----
    void Executar(int acao)
    {
        switch (acao)
        {
            case Config.AbrirHistorico: Alternar(Janela.PgHistorico); break;
            case Config.AbrirEmotes:    Alternar(Janela.PgEmotes); break;
            case Config.PrintJanela:    TirarPrint(false); break;
            case Config.PrintTela:      TirarPrint(true); break;
            case Config.RecortarTela:   RecortarTela(); break;
            case Config.AbrirGaleria:   AlternarGaleria(); break;
            case Config.SalvarClipe:    Replay.SalvarClipe(); break;
            case Config.AlternarReplay: Replay.DefinirLigado(!ConfigClipe.Ligado); break;
            case Config.Gravar:         Gravacao.Alternar(); break;
            case Config.DesenharNaTela: Desenho.Alternar(); break;
            case Config.ModoJogo:       AlternarModoJogo(); break;
            case Config.AbrirOtimizacao: AlternarOtimizacao(); break;
            case Config.AbrirMusica:    AlternarMusica(); break;
            default:
                if (acao >= 1000 + 0xB0 && acao <= 1000 + 0xB3) TeclaDeMidia(acao - 1000);
                else if (acao == 1000 + 0xAE || acao == 1000 + 0xAF) GirouVolume(acao - 1000 == 0xAF ? 2 : -2);
                else if (acao == 1000 + 0xAD) BotaoDoVolume(true);
                else if (acao == 2000 + 0xAD) BotaoDoVolume(false);
                break;
        }
    }

    // ---- Galeria (Alt + Z) ----
    public static void AbrirGaleria()
    {
        if (instancia != null && Galeria.Atual == null) instancia.AlternarGaleria();
    }

    void AlternarGaleria()
    {
        if (Galeria.Atual != null) { Galeria.Atual.Close(); return; }
        if (janela != null) janela.Fechar();
        try { new Galeria(nucleo).Mostrar(); }
        catch (Exception ex) { Log("Erro ao abrir a galeria: " + ex); }
    }

    // ---- Area de transferencia ----
    void LerAreaDeTransferencia()
    {
        if (pausado) return;
        uint seq = Nativo.GetClipboardSequenceNumber();
        if (seq == ultimaSeq) return;

        try
        {
            if (Clipboard.ContainsText())
            {
                Historico.AdicionarTexto(Clipboard.GetText());
            }
            else if (Clipboard.ContainsImage())
            {
                Image img = Clipboard.GetImage();
                if (img != null) GuardarImagem(img, null);
            }
            ultimaSeq = seq;
            tentativas = 0;
            if (janela != null) janela.Recarregar();
        }
        catch (Exception ex)
        {
            if (++tentativas < 5) { repetir.Start(); return; }
            Log("Falha ao ler a area de transferencia: " + ex.Message);
            ultimaSeq = seq;
            tentativas = 0;
        }
    }

    // ---- Prazo do historico ----
    void LimparVencidos()
    {
        if (Historico.Expirar(DateTime.Now) > 0)
        {
            if (janela != null) janela.Recarregar();
            Aparar();
        }
        AgendarLimpeza();
    }

    void AgendarLimpeza()
    {
        limpeza.Stop();
        if (Config.PrazoHoras <= 0) return;
        DateTime? vence = Historico.ProximoVencimento();
        double ms = vence.HasValue ? (vence.Value - DateTime.Now).TotalMilliseconds + 1000 : 3600000;
        limpeza.Interval = (int)Math.Max(60000, Math.Min(3600000, ms));
        limpeza.Start();
    }

    public static void PrazoMudou()
    {
        if (instancia != null) instancia.LimparVencidos();
    }

    // ---- Print ----
    void TirarPrint(bool telaInteira)
    {
        try
        {
            Entregar(Captura.Tirar(telaInteira), Captura.CaminhoNovo());
        }
        catch (Exception ex) { Log("Erro ao tirar print: " + ex.Message); }
    }

    // A imagem passa a pertencer a este metodo
    void Entregar(Bitmap bmp, string arquivoPrint)
    {
        try
        {
            Clipboard.SetDataObject(bmp, true, 10, 100);
            // Ja vai direto para o historico: nao precisa ler de volta
            ultimaSeq = Nativo.GetClipboardSequenceNumber();
        }
        catch (Exception ex) { Log("Erro ao copiar o print: " + ex.Message); }

        if (Config.SomAoCapturar) Som.Tocar();
        GuardarImagem(bmp, arquivoPrint);
    }

    // Vai para a area de transferencia e para o historico. O foco volta para
    // onde estava, para o jogo nao ficar minimizado depois do recorte.
    void RecortarTela()
    {
        if (recorte != null) return;   // ja esta aberto
        try
        {
            IntPtr antes = Nativo.GetForegroundWindow();
            Rectangle area;
            Bitmap foto = Captura.TirarTudo(out area);
            recorte = new TelaRecorte(foto, area);
            recorte.FormClosed += delegate
            {
                Bitmap feito = recorte.Resultado;
                TelaRecorte fechada = recorte;
                recorte = null;
                contexto.Post(delegate { fechada.Dispose(); Aparar(); }, null);
                if (antes != IntPtr.Zero) Nativo.SetForegroundWindow(antes);
                if (feito != null) Entregar(feito, null);
            };
            recorte.Mostrar();
        }
        catch (Exception ex)
        {
            recorte = null;
            Log("Erro ao abrir o recorte: " + ex.ToString());
        }
    }

    // Grava a imagem fora da thread da janela: um PNG grande leva centenas de
    // milissegundos. A imagem passa a pertencer a este metodo. Com arquivoPrint,
    // grava tambem na pasta de prints. A thread nao e de fundo de proposito:
    // sair do programa logo depois de um print nao pode perder o arquivo.
    void GuardarImagem(Image img, string arquivoPrint)
    {
        string destino = pausado ? null : Historico.NovoCaminho(".png");
        Thread t = new Thread(delegate()
        {
            Item novo = null;
            try
            {
                string feito = null;
                if (arquivoPrint != null)
                {
                    img.Save(arquivoPrint, ImageFormat.Png);
                    feito = arquivoPrint;
                }
                if (destino != null)
                {
                    Directory.CreateDirectory(Config.Pasta);
                    if (feito != null) File.Copy(feito, destino, true);
                    else img.Save(destino, ImageFormat.Png);
                    novo = Item.DeImagem(destino, img);
                }
            }
            catch (Exception ex) { Log("Erro ao gravar imagem: " + ex.Message); }
            finally { img.Dispose(); }

            if (novo == null) { Aparar(); return; }
            try
            {
                contexto.Post(delegate
                {
                    Historico.Inserir(novo);
                    if (janela != null) janela.Recarregar();
                }, null);
            }
            catch { }
            Aparar();
        }, 512 * 1024);
        t.Priority = ThreadPriority.BelowNormal;
        t.Start();
    }

    // ---- Editor de imagem ----
    // Cada editor e uma janela independente; a imagem passa a ser dele
    public static void Editar(Bitmap img)
    {
        try
        {
            EditorImagem e = new EditorImagem(img);
            e.Show();
            e.Activate();
            Nativo.SetForegroundWindow(e.Handle);
        }
        catch (Exception ex) { Log("Erro ao abrir o editor: " + ex.ToString()); }
    }

    // Se mudou, entra no historico como imagem nova: a original continua la.
    public static bool CopiarEdicao(Bitmap img, bool alterada)
    {
        try
        {
            PorImagem(img);
            if (alterada && instancia != null) instancia.GuardarImagem(new Bitmap(img), null);
            return true;
        }
        catch (Exception ex)
        {
            Log("Erro ao copiar a edicao: " + ex.Message);
            return false;
        }
    }

    // ---- Janela ----
    void Alternar(int pagina)
    {
        if (janela != null && janela.Pagina == pagina) janela.Fechar();
        else Abrir(pagina);
    }

    void Abrir(int pagina)
    {
        if (janela != null)
        {
            janela.MostrarPagina(pagina);
            janela.Activate();
            return;
        }
        anterior = Nativo.GetForegroundWindow();
        Historico.Expirar(DateTime.Now);
        janela = new Janela(nucleo, pagina);
        janela.FormClosed += delegate { JanelaFechou(); };
        janela.Show();
        janela.Activate();
        Nativo.SetForegroundWindow(janela.Handle);
    }

    void JanelaFechou()
    {
        object resultado = janela.Resultado;
        janela = null;   // a janela se libera sozinha ao fechar
        if (resultado != null) Usar(resultado);
        Aparar();
    }

    // Coloca o item escolhido na area de transferencia
    void Usar(object resultado)
    {
        EnvioSalvo envio = resultado as EnvioSalvo;
        if (envio != null) { UsarSalvo(envio); return; }

        Item item = resultado as Item;
        try
        {
            if (item == null)
            {
                Clipboard.SetDataObject((string)resultado, true, 10, 100);
            }
            else if (item.Imagem)
            {
                using (Bitmap img = Historico.LerImagem(item.Caminho))
                    Clipboard.SetDataObject(img, true, 10, 100);
            }
            else
            {
                Clipboard.SetDataObject(item.Texto, true, 10, 100);
            }
        }
        catch (Exception ex)
        {
            Log("Erro ao copiar: " + ex.Message);
            return;
        }

        ultimaSeq = Nativo.GetClipboardSequenceNumber();   // nao registra de novo no historico
        if (item != null) Historico.ParaOTopo(item);

        if (anterior != IntPtr.Zero) Nativo.SetForegroundWindow(anterior);
        if (Config.ColarAuto)
        {
            System.Threading.Thread.Sleep(120);
            SendKeys.SendWait("^v");
        }
    }

    // Imagem e texto nao viajam juntos no Ctrl+V: quem cola fica com um so.
    // Entao cola a imagem e, com a previa do WhatsApp aberta, cola o texto na
    // legenda. Nunca aperta Enter: quem confere e envia e a pessoa.
    void UsarSalvo(EnvioSalvo e)
    {
        try
        {
            using (Bitmap img = Historico.LerImagem(e.Salvo.Foto.Caminho)) PorImagem(img);
        }
        catch (Exception ex)
        {
            Log("Erro ao copiar imagem do salvo: " + ex.Message);
            return;
        }

        if (anterior != IntPtr.Zero) Nativo.SetForegroundWindow(anterior);
        if (!e.ComTexto && !Config.ColarAuto) return;
        System.Threading.Thread.Sleep(120);
        SendKeys.SendWait("^v");
        if (e.ComTexto) ColarLegenda(e.Salvo.Texto, anterior, EsperaLegenda, null);
    }

    const int EsperaLegenda = 1200;   // tempo da previa da imagem abrir

    // Se a pessoa mudou de janela enquanto esperava, o texto fica so copiado:
    // nao vai parar em outra conversa ou programa.
    public static void ColarLegenda(string texto, IntPtr janelaAlvo, int ms, Action fim)
    {
        Timer t = new Timer();
        t.Interval = ms;
        t.Tick += delegate
        {
            t.Stop();
            t.Dispose();
            try
            {
                Clipboard.SetDataObject(texto, true, 10, 100);
                if (instancia != null) instancia.ultimaSeq = Nativo.GetClipboardSequenceNumber();
                if (Nativo.GetForegroundWindow() == janelaAlvo) SendKeys.SendWait("^v");
            }
            catch (Exception ex) { Log("Erro ao colar a legenda: " + ex.Message); }
            if (fim != null) fim();
        };
        t.Start();
    }

    // Vai como bitmap sobre branco, que todo programa cola, e tambem como PNG,
    // para quem aceita transparencia. Nao entra de novo no historico.
    public static void PorImagem(Image img)
    {
        using (Bitmap plano = Historico.SemTransparencia(img))
        using (MemoryStream png = new MemoryStream())
        {
            img.Save(png, ImageFormat.Png);
            DataObject d = new DataObject();
            d.SetImage(plano);
            d.SetData("PNG", false, png);
            Clipboard.SetDataObject(d, true, 10, 100);
        }
        if (instancia != null) instancia.ultimaSeq = Nativo.GetClipboardSequenceNumber();
    }

    // ---- Iniciar com o Windows ----
    public static bool IniciaComWindows()
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ChaveIniciar))
                return k != null && k.GetValue(NomeIniciar) != null;
        }
        catch { return false; }
    }

    // Troca a entrada antiga (ClipHistorico) pela nova e aponta para o .exe
    // atual, que mudou de nome e de pasta
    static void MigrarIniciar()
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ChaveIniciar, true))
            {
                if (k == null) return;
                bool ligado = k.GetValue(NomeAntigo) != null || k.GetValue(NomeIniciar) != null;
                k.DeleteValue(NomeAntigo, false);
                if (ligado) k.SetValue(NomeIniciar, "\"" + Application.ExecutablePath + "\"");
            }
        }
        catch (Exception ex) { Log("Erro ao atualizar a inicializacao: " + ex.Message); }
    }

    public static void DefinirIniciar(bool ligar)
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(ChaveIniciar))
            {
                if (ligar) k.SetValue(NomeIniciar, "\"" + Application.ExecutablePath + "\"");
                else k.DeleteValue(NomeIniciar, false);
            }
        }
        catch (Exception ex) { Log("Erro ao configurar inicializacao: " + ex.Message); }
    }

    // ---- Utilidades ----

    public static void AbrirPasta(string pasta)
    {
        try
        {
            Directory.CreateDirectory(pasta);
            Process.Start("explorer.exe", "\"" + pasta + "\"");
        }
        catch (Exception ex) { Log("Erro ao abrir pasta: " + ex.Message); }
    }

    // Devolve ao Windows a memoria que nao esta em uso. Espera 1,5 s de calma
    // e roda fora da janela: varios pedidos seguidos viram uma limpeza so.
    static System.Threading.Timer aparador;

    public static void Aparar()
    {
        if (aparador == null)
            aparador = new System.Threading.Timer(delegate
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                try { Nativo.EmptyWorkingSet(Nativo.GetCurrentProcess()); } catch { }
            }, null, Timeout.Infinite, Timeout.Infinite);
        aparador.Change(1500, Timeout.Infinite);
    }

    public static void Log(string mensagem)
    {
        try
        {
            Directory.CreateDirectory(Config.PastaDados);
            string arq = Path.Combine(Config.PastaDados, "erros.log");
            if (File.Exists(arq) && new FileInfo(arq).Length > 64 * 1024) File.Delete(arq);
            File.AppendAllText(arq, "[" + DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss") + "] " + mensagem + "\r\n");
        }
        catch { }
    }

    protected override void ExitThreadCore()
    {
        if (janela != null) janela.Close();
        if (Galeria.Atual != null) Galeria.Atual.Close();
        Replay.Parar();
        Gravacao.ParaSair();
        ModoJogo.Mudou -= ModoJogoMudou;   // saindo: sem aviso nem som
        ModoJogo.Desligar();   // devolve o plano de energia de antes
        if (janelaOtim != null) janelaOtim.Close();
        if (JanelaMusica.Atual != null) JanelaMusica.Atual.Close();
        Musica.Mudou -= MusicaMudou;
        Musica.Encerrar();   // lembra a musica e o ponto onde parou
        if (autoRam != null) autoRam.Dispose();
        repetir.Dispose();
        limpeza.Dispose();
        bandeja.Visible = false;
        bandeja.Dispose();
        nucleo.Dispose();
        icone.Dispose();
        base.ExitThreadCore();
    }
}


// ---------------------------------------------------------------------
// 9b. CLIPES (REPLAY INSTANTANEO) E GALERIA
//
// Como o replay da NVIDIA: o ffmpeg grava a tela o tempo todo em pedacos de
// 1 segundo, num anel de arquivos que se sobrescrevem (ocupa so a duracao
// escolhida e uma folga). Salvar emenda os ultimos pedacos byte a byte (o
// formato .ts aceita isso) e copia para .mp4 sem recodificar: leva menos de
// 1 segundo e nao pesa no jogo.
//
// A tela e capturada e codificada na placa de video (ddagrab + NVENC), sem
// passar pelo processador. So reduzir a resolucao traz a imagem para o
// processador: o redimensionamento na placa (scale_d3d11) falha com a imagem
// do ddagrab no ffmpeg 9.
//
// O ffmpeg nao grava o som do PC no Windows. O som e lido aqui (WASAPI,
// loopback e microfone) e entregue por pipes, preso ao relogio do Windows
// para nao sair do compasso do video.
// ---------------------------------------------------------------------
static class ConfigClipe
{
    public static bool   Ligado        = true;
    public static int    Segundos      = 30;
    public static int    Altura        = 0;        // 0 = a do monitor; senao, o lado menor do video
    public static int    Fps           = 60;
    public static int    Mbps          = 50;
    public static string Codec         = "h264";
    public static string Monitor       = "";       // "" = principal; senao o nome do Windows (\\.\DISPLAY2)
    public static bool   SomPc         = true;
    public static bool   Microfone     = false;
    public static bool   MostrarCursor = true;
    public static string Pasta         = PastaPadrao;

    public static string PastaPadrao
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "CLIPES"); }
    }

    public static readonly string Local = Config.PastaDoApp(Environment.SpecialFolder.LocalApplicationData);
    public static readonly string PastaAnel       = Path.Combine(Local, "replay");
    public static readonly string PastaMiniaturas = Path.Combine(Local, "miniaturas");

    public static readonly int[] Duracoes = { 15, 30, 60, 120, 180, 300, 600 };
    public static readonly int[] Alturas  = { 0, 1440, 1080, 720, 480 };
    public static readonly int[] Quadros  = { 30, 60, 120, 144 };
    public static readonly string[] Codecs      = { "h264", "hevc", "av1" };
    public static readonly string[] NomesCodecs = { "H.264", "HEVC (H.265)", "AV1" };
    public const int MbpsMin = 5, MbpsMax = 130;

    // Predefinicoes de qualidade: resolucao, quadros e Mbps
    public static readonly string[] NomesQualidade = { "Baixa", "Média", "Alta", "Personalizada" };
    static readonly int[,] qualidades = { { 720, 30, 10 }, { 1080, 60, 20 }, { 0, 60, 50 } };

    public static int Qualidade()
    {
        for (int i = 0; i < 3; i++)
            if (qualidades[i, 0] == Altura && qualidades[i, 1] == Fps && qualidades[i, 2] == Mbps) return i;
        return 3;
    }

    public static void UsarQualidade(int i)
    {
        if (i < 0 || i > 2) return;
        Altura = qualidades[i, 0];
        Fps    = qualidades[i, 1];
        Mbps   = qualidades[i, 2];
    }

    public static string NomeDuracao(int s) { return s < 60 ? s + " s" : (s / 60) + " min"; }
    public static string NomeAltura(int a)  { return a == 0 ? "Nativa" : a + "p"; }

    // Espaco maximo que o anel ocupa no disco, em MB
    public static int EspacoAnel() { return (Segundos + Replay.Folga) * Mbps * 3 / 2 / 8; }

    static string Arquivo { get { return Path.Combine(Config.PastaDados, "clipes.ini"); } }

    public static void Carregar()
    {
        try
        {
            if (!File.Exists(Arquivo)) return;
            foreach (string linha in File.ReadAllLines(Arquivo))
            {
                int igual = linha.IndexOf('=');
                if (igual <= 0) continue;
                string c = linha.Substring(0, igual).Trim(), v = linha.Substring(igual + 1).Trim();
                int n;
                bool num = int.TryParse(v, out n);
                switch (c)
                {
                    case "Ligado":    Ligado = v == "1"; break;
                    case "Segundos":  if (num && n >= 5 && n <= 1200) Segundos = n; break;
                    case "Altura":    if (num && n >= 0) Altura = n; break;
                    case "Fps":       if (num && n >= 10 && n <= 240) Fps = n; break;
                    case "Mbps":      if (num) Mbps = Math.Max(MbpsMin, Math.Min(MbpsMax, n)); break;
                    case "Codec":     if (Array.IndexOf(Codecs, v) >= 0) Codec = v; break;
                    case "Monitor":   Monitor = v; break;
                    case "SomPc":     SomPc = v == "1"; break;
                    case "Microfone": Microfone = v == "1"; break;
                    case "Cursor":    MostrarCursor = v == "1"; break;
                    case "Pasta":     if (v.Length > 0) Pasta = v; break;
                }
            }
        }
        catch (Exception ex) { App.Log("Erro ao ler clipes.ini: " + ex.Message); }
    }

    public static void Salvar()
    {
        try
        {
            Directory.CreateDirectory(Config.PastaDados);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Ligado=" + (Ligado ? "1" : "0"));
            sb.AppendLine("Segundos=" + Segundos);
            sb.AppendLine("Altura=" + Altura);
            sb.AppendLine("Fps=" + Fps);
            sb.AppendLine("Mbps=" + Mbps);
            sb.AppendLine("Codec=" + Codec);
            sb.AppendLine("Monitor=" + Monitor);
            sb.AppendLine("SomPc=" + (SomPc ? "1" : "0"));
            sb.AppendLine("Microfone=" + (Microfone ? "1" : "0"));
            sb.AppendLine("Cursor=" + (MostrarCursor ? "1" : "0"));
            sb.AppendLine("Pasta=" + Pasta);
            File.WriteAllText(Arquivo, sb.ToString());
        }
        catch (Exception ex) { App.Log("Erro ao salvar clipes.ini: " + ex.Message); }
    }
}

// Onde esta o ffmpeg, rodar e baixar
static class Ffmpeg
{
    public static readonly string PastaPropria = Path.Combine(ConfigClipe.Local, "ffmpeg");
    const string Endereco = "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip";
    static string achado;

    public static string Caminho
    {
        get
        {
            if (achado != null && File.Exists(achado)) return achado;
            achado = Procurar();
            return achado;
        }
    }

    static string Procurar()
    {
        List<string> c = new List<string>();
        string app = Path.GetDirectoryName(Application.ExecutablePath);
        c.Add(Path.Combine(app, "ffmpeg.exe"));
        c.Add(Path.Combine(app, "ffmpeg", "ffmpeg.exe"));
        c.Add(Path.Combine(PastaPropria, "ffmpeg.exe"));
        c.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "ferramentas", "ffmpeg", "bin", "ffmpeg.exe"));
        foreach (string p in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            if (p.Trim().Length > 0)
                try { c.Add(Path.Combine(p.Trim().Trim('"'), "ffmpeg.exe")); } catch { }
        foreach (string f in c)
            if (File.Exists(f)) return f;
        return null;
    }

    public static string Aspas(string s) { return "\"" + s + "\""; }

    public static ProcessStartInfo Info(string args, string pasta)
    {
        ProcessStartInfo i = new ProcessStartInfo(Caminho, args);
        i.UseShellExecute = false;
        i.CreateNoWindow = true;
        i.RedirectStandardError = true;
        i.StandardErrorEncoding = Encoding.UTF8;
        if (pasta != null) i.WorkingDirectory = pasta;
        return i;
    }

    // Para gravacoes longas: o ffmpeg conta os quadros a cada segundo na
    // saida padrao ("-progress pipe:1"). Se a conta parar, a captura travou
    // sem o ffmpeg fechar: aconteceu com o BlueStacks mudando o modo da tela.
    public const string ArgsProgresso = "-progress pipe:1 -stats_period 1 ";

    public static void Vigiar(Process p, Vigia v)
    {
        p.StartInfo.RedirectStandardOutput = true;
        p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
        {
            long n;
            if (e.Data != null && e.Data.StartsWith("frame=") && long.TryParse(e.Data.Substring(6), out n)) v.Quadro(n);
        };
    }

    // Roda e espera. Devolve o codigo de saida (-1 = passou do tempo, -2 = sem ffmpeg).
    public static int Rodar(string args, string pasta, int msMax, out string saida)
    {
        saida = "";
        if (Caminho == null) return -2;
        using (Process p = new Process())
        {
            StringBuilder sb = new StringBuilder();
            p.StartInfo = Info(args, pasta);
            p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
            {
                if (e.Data != null) lock (sb) if (sb.Length < 20000) sb.AppendLine(e.Data);
            };
            p.Start();
            Trabalho.Prender(p);
            p.BeginErrorReadLine();
            bool terminou = p.WaitForExit(msMax);
            if (!terminou) { try { p.Kill(); } catch { } }
            p.WaitForExit(3000);
            lock (sb) saida = sb.ToString();
            return terminou ? p.ExitCode : -1;
        }
    }

    // Como o Rodar, mas conta o progresso (segundos ja escritos, pelo
    // "-progress pipe:1") e pode ser cancelado no meio. -3 = cancelado.
    public static int RodarComProgresso(string args, int msMax, Action<double> progresso, Func<bool> cancelar, out string saida)
    {
        saida = "";
        if (Caminho == null) return -2;
        using (Process p = new Process())
        {
            StringBuilder sb = new StringBuilder();
            p.StartInfo = Info("-progress pipe:1 -nostats " + args, null);
            p.StartInfo.RedirectStandardOutput = true;
            p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
            {
                if (e.Data != null) lock (sb) if (sb.Length < 20000) sb.AppendLine(e.Data);
            };
            p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
            {
                if (e.Data == null || progresso == null || !e.Data.StartsWith("out_time_us=")) return;
                long us;
                if (long.TryParse(e.Data.Substring(12), out us) && us >= 0)
                    try { progresso(us / 1000000.0); } catch { }
            };
            p.Start();
            Trabalho.Prender(p);
            p.BeginErrorReadLine();
            p.BeginOutputReadLine();
            Stopwatch relogio = Stopwatch.StartNew();
            bool cancelou = false, terminou = false;
            while (!(terminou = p.WaitForExit(200)))
            {
                if (cancelar != null && cancelar()) { cancelou = true; break; }
                if (relogio.ElapsedMilliseconds > msMax) break;
            }
            if (!terminou) { try { p.Kill(); } catch { } }
            p.WaitForExit(3000);
            lock (sb) saida = sb.ToString();
            if (cancelou) return -3;
            return terminou ? p.ExitCode : -1;
        }
    }

    // Ultima linha util do que o ffmpeg escreveu, sem o "[ddagrab @ 0x...]"
    public static string Resumo(string saida)
    {
        if (string.IsNullOrEmpty(saida)) return null;
        string[] linhas = saida.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = linhas.Length - 1; i >= 0; i--)
        {
            string l = linhas[i].Trim();
            while (l.StartsWith("[") && l.IndexOf(']') > 0) l = l.Substring(l.IndexOf(']') + 1).Trim();
            if (l.Length == 0 || l.StartsWith("Exiting") || l.StartsWith("Conversion failed")) continue;
            return l.Length > 140 ? l.Substring(0, 140) + "..." : l;
        }
        return null;
    }

    // Baixa o pacote oficial (gyan.dev) e tira dele so o ffmpeg.exe.
    // Os avisos chegam numa thread de fundo; fim(null) = deu certo.
    public static void Baixar(Action<int> progresso, Action<string> fim)
    {
        Thread t = new Thread(delegate()
        {
            string zip = Path.Combine(Path.GetTempPath(), "ClipHistorico-ffmpeg.zip");
            try
            {
                System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072;   // TLS 1.2
                System.Net.HttpWebRequest r = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(Endereco);
                r.UserAgent = "ClipHistorico";
                using (System.Net.WebResponse resp = r.GetResponse())
                using (Stream s = resp.GetResponseStream())
                using (FileStream f = File.Create(zip))
                {
                    long total = resp.ContentLength, lido = 0;
                    byte[] buf = new byte[81920];
                    int n, ultimo = -1;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        f.Write(buf, 0, n);
                        lido += n;
                        int pct = total > 0 ? (int)(lido * 100 / total) : 0;
                        if (pct != ultimo) { ultimo = pct; progresso(pct); }
                    }
                }

                Directory.CreateDirectory(PastaPropria);
                string destino = Path.Combine(PastaPropria, "ffmpeg.exe");
                bool achou = false;
                using (FileStream fz = File.OpenRead(zip))
                using (ZipArchive z = new ZipArchive(fz, ZipArchiveMode.Read))
                    foreach (ZipArchiveEntry e in z.Entries)
                    {
                        if (!e.FullName.EndsWith("/bin/ffmpeg.exe", StringComparison.OrdinalIgnoreCase)) continue;
                        using (Stream es = e.Open())
                        using (FileStream fo = File.Create(destino + ".novo"))
                            es.CopyTo(fo);
                        achou = true;
                        break;
                    }
                if (!achou) throw new Exception("o ffmpeg.exe não veio no pacote");
                if (File.Exists(destino)) File.Delete(destino);
                File.Move(destino + ".novo", destino);
                achado = null;
                fim(null);
            }
            catch (Exception ex)
            {
                App.Log("Erro ao baixar o ffmpeg: " + ex.Message);
                fim(ex.Message);
            }
            finally { try { File.Delete(zip); } catch { } }
        });
        t.IsBackground = true;
        t.Start();
    }
}

// Ultima vez que a captura andou (thread-safe)
class Vigia
{
    static readonly Stopwatch relogio = Stopwatch.StartNew();
    long quadros = -1, quando = relogio.ElapsedMilliseconds;

    public void Quadro(long n)
    {
        if (n != Interlocked.Read(ref quadros))
        {
            Interlocked.Exchange(ref quadros, n);
            Interlocked.Exchange(ref quando, relogio.ElapsedMilliseconds);
        }
    }

    // ms desde o ultimo quadro novo (conta desde a criacao, para dar tempo de iniciar)
    public long Parado { get { return relogio.ElapsedMilliseconds - Interlocked.Read(ref quando); } }
    public long Quadros { get { return Interlocked.Read(ref quadros); } }

    // O Windows tirou a tela do ddagrab (erro 887a0026, DXGI_ERROR_ACCESS_LOST).
    // Acontece quando um jogo em tela cheia ganha ou perde o foco: o BlueStacks
    // com Vulkan faz isso a cada Alt+Tab. O ffmpeg nao fecha (segue gravando so
    // o som), entao a linha de erro e o aviso mais rapido que existe.
    public volatile bool TelaPerdida;

    public static bool PerdeuATela(string linha)
    {
        return linha != null && (linha.Contains("AcquireNextFrame failed") || linha.Contains("Error during demuxing"));
    }
}

// Se o programa fechar ou cair, o Windows fecha o ffmpeg junto
static class Trabalho
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr seguranca, string nome);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int classe, ref Limites info, int tamanho);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr processo);

    [StructLayout(LayoutKind.Sequential)]
    struct Limites
    {
        public long TempoProcesso, TempoTrabalho;
        public uint Flags;
        public UIntPtr MemMin, MemMax;
        public uint MaxProcessos;
        public UIntPtr Afinidade;
        public uint Prioridade, Agendamento;
        public ulong Io1, Io2, Io3, Io4, Io5, Io6;
        public UIntPtr MemProcesso, MemTrabalho, PicoProcesso, PicoTrabalho;
    }

    static IntPtr job;

    public static void Prender(Process p)
    {
        try
        {
            if (job == IntPtr.Zero)
            {
                IntPtr j = CreateJobObject(IntPtr.Zero, null);
                Limites l = new Limites();
                l.Flags = 0x2000;   // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
                SetInformationJobObject(j, 9, ref l, Marshal.SizeOf(typeof(Limites)));
                job = j;
            }
            AssignProcessToJobObject(job, p.Handle);
        }
        catch { }
    }
}

// Numero do monitor para o ddagrab: a ordem do DXGI nao e a do Windows
static class Dxgi
{
    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid iid, out IntPtr fabrica);
    delegate int Enumerar(IntPtr eu, uint indice, out IntPtr saida);
    delegate int Descrever(IntPtr eu, IntPtr desc);

    static T Metodo<T>(IntPtr obj, int posicao) where T : class
    {
        IntPtr tabela = Marshal.ReadIntPtr(obj);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(tabela, posicao * IntPtr.Size), typeof(T));
    }

    // -1 = nao achou
    public static int IndiceDoMonitor(string nome)
    {
        try
        {
            Guid g = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
            IntPtr f;
            if (CreateDXGIFactory1(ref g, out f) != 0) return -1;
            try
            {
                IntPtr a;
                if (Metodo<Enumerar>(f, 7)(f, 0, out a) != 0) return -1;   // EnumAdapters
                try
                {
                    for (uint i = 0; i < 16; i++)
                    {
                        IntPtr o;
                        if (Metodo<Enumerar>(a, 7)(a, i, out o) != 0) break;   // EnumOutputs
                        IntPtr d = Marshal.AllocHGlobal(128);
                        try
                        {
                            if (Metodo<Descrever>(o, 7)(o, d) == 0 &&                 // GetDesc
                                string.Equals(Marshal.PtrToStringUni(d), nome, StringComparison.OrdinalIgnoreCase))
                                return (int)i;
                        }
                        finally { Marshal.FreeHGlobal(d); Marshal.Release(o); }
                    }
                }
                finally { Marshal.Release(a); }
            }
            finally { Marshal.Release(f); }
        }
        catch (Exception ex) { App.Log("Erro ao listar monitores: " + ex.Message); }
        return -1;
    }
}

// ---- Som do PC e microfone (WASAPI) ----
[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class EnumeradorDeSomCom { }

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IEnumeradorDeSom
{
    [PreserveSig] int EnumAudioEndpoints(int fluxo, int estados, out IntPtr lista);
    [PreserveSig] int GetDefaultAudioEndpoint(int fluxo, int papel, out IAparelhoDeSom aparelho);
}

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAparelhoDeSom
{
    [PreserveSig] int Activate(ref Guid iid, int contexto, IntPtr parametros, [MarshalAs(UnmanagedType.IUnknown)] out object objeto);
}

[ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IClienteDeSom
{
    [PreserveSig] int Initialize(int modo, int flags, long duracao, long periodo, IntPtr formato, IntPtr sessao);
    [PreserveSig] int GetBufferSize(out uint quadros);
    [PreserveSig] int GetStreamLatency(out long latencia);
    [PreserveSig] int GetCurrentPadding(out uint quadros);
    [PreserveSig] int IsFormatSupported(int modo, IntPtr formato, out IntPtr parecido);
    [PreserveSig] int GetMixFormat(out IntPtr formato);
    [PreserveSig] int GetDevicePeriod(out long padrao, out long minimo);
    [PreserveSig] int Start();
    [PreserveSig] int Stop();
    [PreserveSig] int Reset();
    [PreserveSig] int SetEventHandle(IntPtr evento);
    [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object servico);
}

[ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface ICapturaDeSom
{
    [PreserveSig] int GetBuffer(out IntPtr dados, out uint quadros, out uint flags, out long posicao, out long qpc);
    [PreserveSig] int ReleaseBuffer(uint quadros);
    [PreserveSig] int GetNextPacketSize(out uint quadros);
}

// Le o som e entrega ao ffmpeg por um pipe. O som do PC so chega quando algo
// toca: no silencio, completa com zeros pelo relogio do Windows, senao o
// audio encolheria e sairia do compasso do video. Se o aparelho adiantar,
// descarta o excesso; se atrasar, completa.
class SomCaptura : IDisposable
{
    public readonly bool Microfone;
    public readonly string NomePipe;
    public int Taxa, Canais, BytesPorQuadro;
    public string Formato;   // f32le, s16le... (null = nao abriu)
    public string Erro;

    readonly ManualResetEvent pronto = new ManualResetEvent(false);
    readonly System.IO.Pipes.NamedPipeServerStream pipe;
    readonly Thread thread;
    volatile bool parar;

    public SomCaptura(bool microfone, string nomePipe)
    {
        Microfone = microfone;
        NomePipe = nomePipe;
        pipe = new System.IO.Pipes.NamedPipeServerStream(nomePipe, System.IO.Pipes.PipeDirection.Out, 1,
            System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous, 0, 1 << 16);
        thread = new Thread(Laco, 256 * 1024);
        thread.IsBackground = true;
        thread.Priority = ThreadPriority.Highest;
        thread.Start();
    }

    // false = sem som (o replay segue, mudo)
    public bool Esperar(int ms) { return pronto.WaitOne(ms) && Formato != null; }

    public string Entrada
    {
        get
        {
            return "-thread_queue_size 4096 -f " + Formato + " -ar " + Taxa + " -ac " + Canais +
                   " -i \\\\.\\pipe\\" + NomePipe;
        }
    }

    void Laco()
    {
        IClienteDeSom cliente = null;
        ICapturaDeSom cap = null;
        try
        {
            try
            {
                IEnumeradorDeSom en = (IEnumeradorDeSom)new EnumeradorDeSomCom();
                IAparelhoDeSom ap;
                int hr = en.GetDefaultAudioEndpoint(Microfone ? 1 : 0, 0, out ap);
                if (hr != 0 || ap == null) throw new Exception("nenhum aparelho de som (0x" + hr.ToString("X") + ")");
                Guid iid = typeof(IClienteDeSom).GUID;
                object o;
                Marshal.ThrowExceptionForHR(ap.Activate(ref iid, 23, IntPtr.Zero, out o));
                cliente = (IClienteDeSom)o;

                IntPtr fmt;
                Marshal.ThrowExceptionForHR(cliente.GetMixFormat(out fmt));
                try
                {
                    int tag = Marshal.ReadInt16(fmt, 0) & 0xFFFF;
                    Canais = Marshal.ReadInt16(fmt, 2);
                    Taxa = Marshal.ReadInt32(fmt, 4);
                    BytesPorQuadro = Marshal.ReadInt16(fmt, 12);
                    int bits = Marshal.ReadInt16(fmt, 14);
                    bool real = tag == 3;
                    if (tag == 0xFFFE)
                    {
                        byte[] g = new byte[16];
                        Marshal.Copy(new IntPtr(fmt.ToInt64() + 24), g, 0, 16);
                        real = new Guid(g) == new Guid("00000003-0000-0010-8000-00aa00389b71");
                    }
                    Formato = real ? (bits == 64 ? "f64le" : "f32le") : bits == 16 ? "s16le" : bits == 24 ? "s24le" : "s32le";
                    // 1 s de folga no aparelho; loopback = o que sai nas caixas de som
                    Marshal.ThrowExceptionForHR(cliente.Initialize(0, Microfone ? 0 : 0x00020000, 10000000, 0, fmt, IntPtr.Zero));
                }
                finally { Marshal.FreeCoTaskMem(fmt); }

                iid = typeof(ICapturaDeSom).GUID;
                Marshal.ThrowExceptionForHR(cliente.GetService(ref iid, out o));
                cap = (ICapturaDeSom)o;
            }
            catch (Exception ex)
            {
                Erro = ex.Message;
                Formato = null;
                return;
            }
            finally { pronto.Set(); }

            // Espera o ffmpeg abrir o pipe
            IAsyncResult r = pipe.BeginWaitForConnection(null, null);
            while (!r.AsyncWaitHandle.WaitOne(200))
                if (parar) return;
            pipe.EndWaitForConnection(r);

            byte[] buf = new byte[Taxa * BytesPorQuadro / 2];
            byte[] zeros = new byte[Taxa * BytesPorQuadro / 10];   // 100 ms
            long folga = Taxa * 30 / 1000;                          // 30 ms
            cliente.Start();
            Stopwatch relogio = Stopwatch.StartNew();
            long escritos = 0, ultimoPacote = 0;

            while (!parar)
            {
                Thread.Sleep(5);
                uint tam;
                while (!parar && cap.GetNextPacketSize(out tam) == 0 && tam > 0)
                {
                    IntPtr dados;
                    uint q, flags;
                    long pos, qpc;
                    if (cap.GetBuffer(out dados, out q, out flags, out pos, out qpc) != 0) break;
                    int bytes = (int)q * BytesPorQuadro;
                    if (bytes > buf.Length) buf = new byte[bytes];
                    if ((flags & 2) != 0) Array.Clear(buf, 0, bytes);   // AUDCLNT_BUFFERFLAGS_SILENT
                    else Marshal.Copy(dados, buf, 0, bytes);
                    cap.ReleaseBuffer(q);

                    long esperado = relogio.ElapsedTicks * Taxa / Stopwatch.Frequency;
                    long pular = Math.Max(0, Math.Min(q, escritos + q - esperado - 2 * folga));
                    if (q - pular > 0)
                    {
                        pipe.Write(buf, (int)pular * BytesPorQuadro, (int)(q - pular) * BytesPorQuadro);
                        escritos += q - pular;
                    }
                    ultimoPacote = relogio.ElapsedMilliseconds;
                }

                long falta = relogio.ElapsedTicks * Taxa / Stopwatch.Frequency - escritos;
                if (falta > folga && (relogio.ElapsedMilliseconds - ultimoPacote > 40 || falta > 4 * folga))
                {
                    while (falta > 0 && !parar)
                    {
                        int qz = (int)Math.Min(falta, zeros.Length / BytesPorQuadro);
                        pipe.Write(zeros, 0, qz * BytesPorQuadro);
                        escritos += qz;
                        falta -= qz;
                    }
                }
            }
        }
        catch (IOException) { }                 // o ffmpeg fechou
        catch (ObjectDisposedException) { }     // parou no meio de uma escrita
        catch (OperationCanceledException) { }
        catch (Exception ex) { App.Log("Erro na captura de som: " + ex.Message); }
        finally
        {
            try { if (cliente != null) cliente.Stop(); } catch { }
            try { if (cap != null) Marshal.ReleaseComObject(cap); } catch { }
            try { if (cliente != null) Marshal.ReleaseComObject(cliente); } catch { }
        }
    }

    public void Dispose()
    {
        parar = true;
        try { pipe.Dispose(); } catch { }
        thread.Join(1500);
        pronto.Close();
    }
}

// O replay em si: liga, desliga, se recupera sozinho e salva clipes
static class Replay
{
    public const int Folga = 8;   // pedacos a mais no anel: salvar nunca le um pedaco sendo sobrescrito

    public class Opcoes
    {
        public int Fps, Altura, Mbps, Segundos, Monitor;
        public bool MostrarCursor;
        public string Codec, Codificador;
    }

    public static event Action Mudou;   // sempre na thread da janela
    public static bool Gravando, Iniciando, Salvando;
    public static string Problema;      // ultima falha
    public static string Codificador;   // em uso (h264_nvenc...)
    public static int SegundosAtuais;
    public static int ProgressoDownload = -1;

    static SynchronizationContext ui;
    static Timer espera, reconfigurar, vigiar;
    static Vigia vigia;
    static DateTime ultimoTravou;
    public const int TravadoMs = 2500;   // sem quadro novo por esse tempo = captura travada (o ffmpeg conta a cada 1 s)

    // O anel sobrevive aos reinicios: cada ffmpeg (sessao) grava pedacos com o
    // proprio nome e o relogio continua de onde o anterior parou
    // (-output_ts_offset). Assim o clipe emenda as sessoes com um salto de
    // menos de 1 s no lugar da queda, em vez de perder tudo o que tinha.
    // So comeca do zero quando o formato do video muda (monitor, resolucao...).
    static readonly Stopwatch relogioAnel = new Stopwatch();
    static readonly object travaAnel = new object();
    static string assinaturaAnel;
    static int sessaoAtual = -1;
    static DateTime ultimaLimpeza;
    static Process proc, morrendo;
    static SomCaptura somPc, somMic;
    static int geracao, falhas, anel;
    static DateTime inicio;
    static string descricao = "";
    static bool testando;
    static readonly Dictionary<string, bool> testados = new Dictionary<string, bool>();
    static readonly List<string> linhas = new List<string>();

    public static void Preparar(SynchronizationContext c)
    {
        ui = c;
        espera = new Timer();
        espera.Tick += delegate { espera.Stop(); Iniciar(); };
        reconfigurar = new Timer();
        reconfigurar.Interval = 900;
        reconfigurar.Tick += delegate
        {
            reconfigurar.Stop();
            if (ConfigClipe.Ligado) { falhas = 0; Iniciar(); }
        };
        vigiar = new Timer();
        vigiar.Interval = 1000;
        vigiar.Tick += delegate
        {
            if (Gravando && vigia != null && (vigia.TelaPerdida || vigia.Parado > TravadoMs)) Travou();
            Gravacao.Vigiar();
            if ((DateTime.Now - ultimaLimpeza).TotalSeconds >= 5)
            {
                ultimaLimpeza = DateTime.Now;
                int seg = SegundosAtuais;
                ThreadPool.QueueUserWorkItem(delegate { LimparAnel(ConfigClipe.PastaAnel, seg, false); });
            }
        };
        vigiar.Start();
        if (ConfigClipe.Ligado) Iniciar();
    }

    // A captura parou sem o ffmpeg fechar: reinicia na hora. O anel continua.
    static bool Travou()
    {
        string saida;
        lock (linhas) saida = string.Join("\n", linhas.ToArray());
        bool perdida = vigia != null && vigia.TelaPerdida;
        // Caiu logo depois de abrir: o Windows ainda esta trocando o modo da
        // tela (leva ~1-2 s no BlueStacks). Tenta de novo a cada 0,15 s, que
        // cada tentativa perdida e video congelado; depois de 40, espera 1 s.
        bool rapida = (DateTime.Now - inicio).TotalSeconds < 3;
        tentativasRapidas = rapida ? tentativasRapidas + 1 : 0;
        if (tentativasRapidas <= 1)
            App.Log("Replay " + (perdida ? "perdeu a tela" : "travou") + " (" + (vigia == null ? -1 : vigia.Quadros) + " quadros): " + saida);
        else if (tentativasRapidas % 20 == 0)
            App.Log("Replay: " + tentativasRapidas + " tentativas seguidas de voltar a capturar");
        Parar();
        // Perder a tela e normal (Alt+Tab num jogo em tela cheia): volta calado
        if (!perdida)
        {
            Problema = "a captura da tela travou e foi reiniciada";
            if ((DateTime.Now - ultimoTravou).TotalSeconds > 60)
                Aviso.Mostrar("Replay reiniciado", "A captura da tela travou (um jogo mudou o modo da tela?)", Tema.Suave);
            ultimoTravou = DateTime.Now;
        }
        if (espera != null) { espera.Interval = !rapida ? 30 : tentativasRapidas <= 40 ? 150 : 1000; espera.Start(); }
        Avisar();
        return true;
    }

    static int tentativasRapidas;

#if TESTE
    // Faz de conta que o ffmpeg escreveu o erro do ddagrab (887a0026)
    public static void SimularPerdaDaTela()
    {
        Vigia v = vigia;
        if (v == null) return;
        v.TelaPerdida = true;
        NaJanela(delegate { if (Gravando && vigia == v) Travou(); });
    }
#endif

    static void Avisar() { if (Mudou != null) Mudou(); }
    public static void Notificar() { Avisar(); }   // a gravacao tambem avisa a galeria

    public static void NaJanela(SendOrPostCallback f)
    {
        try { if (ui != null) ui.Post(f, null); } catch { }
    }

    // Configuracao atual, lida na thread da janela
    public static Opcoes OpcoesAtuais()
    {
        Opcoes o = new Opcoes();
        o.Fps = ConfigClipe.Fps;
        o.Altura = ConfigClipe.Altura;
        o.Mbps = ConfigClipe.Mbps;
        o.Segundos = ConfigClipe.Segundos;
        o.MostrarCursor = ConfigClipe.MostrarCursor;
        o.Codec = ConfigClipe.Codec;
        return o;
    }

    // null = sem som (o video segue, mudo)
    public static SomCaptura AbrirSom(bool microfone, string nome)
    {
        SomCaptura s = new SomCaptura(microfone, nome);
        if (s.Esperar(3000)) return s;
        App.Log((microfone ? "Microfone" : "Som do PC") + " indisponível: " + s.Erro);
        s.Dispose();
        return null;
    }

    public static string StatusLongo
    {
        get
        {
            if (!ConfigClipe.Ligado) return "desligado";
            if (Gravando) return "gravando os últimos " + ConfigClipe.NomeDuracao(SegundosAtuais) + Tema.Ponto + descricao;
            if (Iniciando) return "iniciando...";
            return Problema != null ? "parou: " + Problema : "parado";
        }
    }

    public static void DefinirLigado(bool ligar)
    {
        if (ConfigClipe.Ligado == ligar) return;
        ConfigClipe.Ligado = ligar;
        ConfigClipe.Salvar();
        if (ligar)
        {
            falhas = 0;
            Problema = null;
            Iniciar();
            Aviso.Mostrar("Replay instantâneo ligado",
                Config.Atalhos[Config.SalvarClipe] + " salva os últimos " + ConfigClipe.NomeDuracao(ConfigClipe.Segundos), Tema.Sucesso);
        }
        else
        {
            Parar();
            Aviso.Mostrar("Replay instantâneo desligado", "Nada está sendo gravado", Tema.Suave);
        }
        Avisar();
    }

    // Configuracao mudou: reinicia depois de uma pausa (varios cliques = um reinicio)
    public static void Reconfigurar()
    {
        if (!ConfigClipe.Ligado || reconfigurar == null) return;
        reconfigurar.Stop();
        reconfigurar.Start();
    }

    public static void Parar()
    {
        geracao++;
        if (espera != null) espera.Stop();
        if (proc != null)
        {
            try { if (!proc.HasExited) proc.Kill(); } catch { }
            morrendo = proc;
            proc = null;
        }
        vigia = null;
        Soltar(ref somPc);
        Soltar(ref somMic);
        Gravando = false;
        Iniciando = false;
        Avisar();
    }

    static void Soltar(ref SomCaptura s)
    {
        if (s != null) { s.Dispose(); s = null; }
    }

    public static Screen MonitorEscolhido()
    {
        foreach (Screen s in Screen.AllScreens)
            if (s.DeviceName == ConfigClipe.Monitor) return s;
        return Screen.PrimaryScreen;
    }

    static void Iniciar()
    {
        if (!ConfigClipe.Ligado) return;
        Parar();
        int g = geracao;
        Iniciando = true;
        Problema = null;
        Avisar();

        // A configuracao e lida aqui, na thread da janela
        Opcoes o = OpcoesAtuais();
        Screen tela = MonitorEscolhido();
        bool pc = ConfigClipe.SomPc, mic = ConfigClipe.Microfone;
        Process velho = morrendo;
        morrendo = null;
        int sessaoVelha = sessaoAtual, anelVelho = anel;

        Thread t = new Thread(delegate() { Preparo(g, o, tela, pc, mic, velho, sessaoVelha, anelVelho); });
        t.IsBackground = true;
        t.Start();
    }

    static void Preparo(int g, Opcoes o, Screen tela, bool comPc, bool comMic, Process velho, int sessaoVelha, int anelVelho)
    {
        SomCaptura pc = null, mic = null;
        try
        {
            bool fechou = true;
            if (velho != null) { try { fechou = velho.WaitForExit(3000); velho.Dispose(); } catch { } }
            if (fechou) lock (travaAnel) FecharSessao(ConfigClipe.PastaAnel, sessaoVelha, anelVelho);
            if (Ffmpeg.Caminho == null) { Falhou(g, "falta o ffmpeg, que grava a tela (baixe em Configurações)", false, true); return; }

            o.Monitor = Math.Max(0, Dxgi.IndiceDoMonitor(tela.DeviceName));
            o.Codificador = Escolher(o.Codec, o.Monitor);
            if (o.Codificador == null)
            {
                Falhou(g, "a placa de vídeo não aceitou " + NomeCodec(o.Codec) + "; escolha outro formato", false, false);
                return;
            }

            Directory.CreateDirectory(ConfigClipe.PastaAnel);

            int pid = Process.GetCurrentProcess().Id;
            if (comPc) pc = AbrirSom(false, "TrajadoTools-pc-" + pid + "-" + g);
            if (comMic) mic = AbrirSom(true, "TrajadoTools-mic-" + pid + "-" + g);

            // Mesmo formato de video e de som = a sessao nova emenda na anterior
            string assinatura = tela.Bounds.Width + "x" + tela.Bounds.Height + "|" + o.Monitor + "|" + o.Altura + "|" + o.Fps + "|" +
                                o.Codificador + "|" + (pc != null) + "|" + (mic != null);
            double deslocamento;
            lock (travaAnel)
            {
                if (assinatura != assinaturaAnel)
                {
                    foreach (string f in Directory.GetFiles(ConfigClipe.PastaAnel))
                        try { File.Delete(f); } catch { }
                    assinaturaAnel = assinatura;
                    relogioAnel.Restart();
                }
                else LimparAnel(ConfigClipe.PastaAnel, o.Segundos, true);
                deslocamento = relogioAnel.Elapsed.TotalSeconds;
            }

            string args = Ffmpeg.ArgsProgresso + MontarArgs(o, pc == null ? null : pc.Entrada, mic == null ? null : mic.Entrada, g, deslocamento);
            lock (linhas) linhas.Clear();
            Process p = new Process();
            p.StartInfo = Ffmpeg.Info(args, ConfigClipe.PastaAnel);
            Vigia v = new Vigia();
            Ffmpeg.Vigiar(p, v);
            p.EnableRaisingEvents = true;
            p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
            {
                if (string.IsNullOrEmpty(e.Data)) return;
                lock (linhas) { linhas.Add(e.Data); if (linhas.Count > 12) linhas.RemoveAt(0); }
                if (!v.TelaPerdida && Vigia.PerdeuATela(e.Data))
                {
                    v.TelaPerdida = true;
                    NaJanela(delegate { if (Gravando && vigia == v) Travou(); });
                }
            };
            p.Exited += delegate { NaJanela(delegate { Terminou(g, p); }); };
            p.Start();
            Trabalho.Prender(p);
            try { p.PriorityClass = ProcessPriorityClass.AboveNormal; } catch { }
            p.BeginErrorReadLine();
            p.BeginOutputReadLine();

            Rectangle b = tela.Bounds;
            string desc = (o.Altura == 0 ? b.Width + " × " + b.Height : o.Altura + "p") + Tema.Ponto + o.Fps + " FPS" +
                          Tema.Ponto + o.Mbps + " Mbps" + Tema.Ponto + NomeCodificador(o.Codificador) +
                          (pc == null && mic == null ? Tema.Ponto + "sem som" : "");
            SomCaptura pcF = pc, micF = mic;
            pc = null;
            mic = null;
            NaJanela(delegate
            {
                if (g != geracao)
                {
                    try { if (!p.HasExited) p.Kill(); } catch { }
                    if (pcF != null) pcF.Dispose();
                    if (micF != null) micF.Dispose();
                    return;
                }
                proc = p;
                vigia = v;
                somPc = pcF;
                somMic = micF;
                Codificador = o.Codificador;
                SegundosAtuais = o.Segundos;
                anel = o.Segundos + Folga;
                sessaoAtual = g;
                descricao = desc;
                Iniciando = false;
                if (p.HasExited) { Terminou(g, p); return; }
                Gravando = true;
                inicio = DateTime.Now;
                Avisar();
                if (v.TelaPerdida) Travou();   // perdeu a tela antes de chegar aqui
            });
        }
        catch (Exception ex)
        {
            if (pc != null) pc.Dispose();
            if (mic != null) mic.Dispose();
            App.Log("Erro ao iniciar o replay: " + ex);
            Falhou(g, ex.Message, true, false);
        }
    }

    static void Terminou(int g, Process p)
    {
        if (g != geracao || proc != p) return;
        // Sem som, o video e a unica entrada e o ffmpeg fecha ao perder a tela: volta na hora
        if (vigia != null && vigia.TelaPerdida) { Travou(); return; }
        string saida;
        lock (linhas) saida = string.Join("\n", linhas.ToArray());
        int codigo = 0;
        try { codigo = p.ExitCode; } catch { }
        string motivo = Ffmpeg.Resumo(saida) ?? "o ffmpeg fechou (código " + codigo + ")";
        App.Log("Replay parou (" + codigo + "): " + saida);
        bool durou = Gravando && (DateTime.Now - inicio).TotalSeconds > 90;
        Parar();
        Caiu(motivo, true, false, durou);
    }

    static void Falhou(int g, string motivo, bool tentarDeNovo, bool calado)
    {
        NaJanela(delegate
        {
            if (g != geracao) return;
            Iniciando = false;
            Caiu(motivo, tentarDeNovo, calado, false);
        });
    }

    // Tenta de novo em 4, 8, 16 e depois a cada 30 s; avisa na tela uma vez
    static void Caiu(string motivo, bool tentarDeNovo, bool calado, bool durou)
    {
        Gravando = false;
        Iniciando = false;
        if (durou) falhas = 0;
        falhas++;
        Problema = motivo;
        if (!calado && (falhas == 3 || (!tentarDeNovo && falhas == 1)))
            Aviso.Mostrar("O replay instantâneo parou", motivo, Tema.Perigo);
        if (tentarDeNovo && ConfigClipe.Ligado && espera != null)
        {
            espera.Interval = Math.Min(30, 2 << Math.Min(falhas, 4)) * 1000;
            espera.Start();
        }
        Avisar();
    }

    // ---- Codificadores ----
    static string[] Candidatos(string codec)
    {
        if (codec == "hevc") return new[] { "hevc_nvenc", "hevc_amf", "hevc_qsv" };
        if (codec == "av1")  return new[] { "av1_nvenc", "av1_amf", "av1_qsv" };
        return new[] { "h264_nvenc", "h264_amf", "h264_qsv", "libx264" };
    }

    public static string NomeCodec(string codec)
    {
        int i = Array.IndexOf(ConfigClipe.Codecs, codec);
        return i >= 0 ? ConfigClipe.NomesCodecs[i] : codec;
    }

    public static string NomeCodificador(string enc)
    {
        if (enc == null) return "";
        if (enc.EndsWith("_nvenc")) return "NVIDIA NVENC (placa de vídeo)";
        if (enc.EndsWith("_amf"))   return "AMD (placa de vídeo)";
        if (enc.EndsWith("_qsv"))   return "Intel Quick Sync";
        return "processador (x264)";
    }

    public static string Escolher(string codec, int monitor)
    {
        foreach (string c in Candidatos(codec))
            if (Testar(c, monitor)) return c;
        return null;
    }

    static bool Testar(string enc, int monitor)
    {
        lock (testados) { bool r; if (testados.TryGetValue(enc, out r)) return r; }
        Opcoes o = new Opcoes();
        o.Fps = 30; o.Mbps = 5; o.Monitor = monitor; o.Codificador = enc;
        string vf = Filtro(o);
        string args = "-hide_banner -loglevel error -nostdin -f lavfi -i ddagrab=output_idx=" + monitor +
                      ":framerate=30 -frames:v 5 " + (vf != null ? "-vf \"" + vf + "\" " : "") + ArgsCodificador(o) + "-f null -";
        string saida;
        int cod = Ffmpeg.Rodar(args, null, 20000, out saida);
        bool ok = cod == 0;
        if (!ok) App.Log("Codificador " + enc + " indisponível (" + cod + "): " + Ffmpeg.Resumo(saida));
        if (cod != -1 && cod != -2) lock (testados) testados[enc] = ok;   // tempo esgotado nao conta
        return ok;
    }

    // true = funciona, false = nao funciona, null = ainda nao testado
    public static bool? Disponivel(string codec)
    {
        bool falta = false;
        lock (testados)
            foreach (string c in Candidatos(codec))
            {
                bool r;
                if (!testados.TryGetValue(c, out r)) falta = true;
                else if (r) return true;
            }
        return falta ? (bool?)null : false;
    }

    // Descobre em fundo quais formatos a placa aceita (para a tela de configuracoes)
    public static void TestarCodecs()
    {
        if (testando || Ffmpeg.Caminho == null) return;
        testando = true;
        Screen tela = MonitorEscolhido();
        Thread t = new Thread(delegate()
        {
            int m = Math.Max(0, Dxgi.IndiceDoMonitor(tela.DeviceName));
            foreach (string c in ConfigClipe.Codecs) Escolher(c, m);
            NaJanela(delegate { testando = false; Avisar(); });
        });
        t.IsBackground = true;
        t.Start();
    }

    // ---- Linha de comando ----
    public static string Filtro(Opcoes o)
    {
        bool naPlaca = o.Codificador.EndsWith("_nvenc") || o.Codificador.EndsWith("_amf");
        if (naPlaca && o.Altura == 0) return null;   // tudo na placa, sem copiar a imagem
        string f = "hwdownload,format=bgra";
        if (o.Altura > 0)
            f += ",scale=w='if(gt(iw,ih),-2,min(" + o.Altura + ",iw))':h='if(gt(iw,ih),min(" + o.Altura + ",ih),-2)':flags=bilinear";
        return f + (o.Codificador == "libx264" ? ",format=yuv420p" : ",format=nv12");
    }

    public static string ArgsCodificador(Opcoes o)
    {
        int k = o.Mbps * 1000;
        string taxa = "-b:v " + k + "k -maxrate " + (k * 3 / 2) + "k -bufsize " + (k * 2) + "k ";
        string e = o.Codificador, g = "-g " + o.Fps + " ";
        if (e.EndsWith("_nvenc")) return "-c:v " + e + " -preset p4 -tune hq -rc vbr " + taxa + "-spatial-aq 1 -forced-idr 1 " + g;
        if (e.EndsWith("_amf"))   return "-c:v " + e + " -quality balanced -rc vbr_peak " + taxa + g;
        return "-c:v " + e + " -preset veryfast " + taxa + g;
    }

    // Captura e codificacao; o replay e a gravacao so mudam a saida.
    // comTeclado = o ffmpeg le o "q" para terminar o arquivo direito.
    public static string ArgsCaptura(Opcoes o, string entradaPc, string entradaMic, bool comTeclado)
    {
        StringBuilder a = new StringBuilder("-hide_banner -loglevel error " + (comTeclado ? "" : "-nostdin ") + "-y ");
        a.Append("-f lavfi -i ddagrab=output_idx=").Append(o.Monitor).Append(":framerate=").Append(o.Fps)
         .Append(":draw_mouse=").Append(o.MostrarCursor ? 1 : 0).Append(' ');
        if (entradaPc != null) a.Append(entradaPc).Append(' ');
        if (entradaMic != null) a.Append(entradaMic).Append(' ');
        string vf = Filtro(o);
        if (vf != null) a.Append("-vf \"").Append(vf).Append("\" ");
        a.Append("-map 0:v ");
        if (entradaPc != null && entradaMic != null)
            a.Append("-filter_complex \"[1:a][2:a]amix=inputs=2:duration=longest:normalize=0[som]\" -map \"[som]\" ");
        else if (entradaPc != null || entradaMic != null)
            a.Append("-map 1:a ");
        a.Append(ArgsCodificador(o));
        if (entradaPc != null || entradaMic != null) a.Append("-c:a aac -b:a 192k -ac 2 -ar 48000 ");
        return a.ToString();
    }

    // Nomes dos arquivos de uma sessao do anel: s00007_0012.ts e lista_s00007.csv
    public static string NomeSessao(int sessao) { return "s" + sessao.ToString("00000"); }
    public static string ListaDaSessao(int sessao) { return "lista_" + NomeSessao(sessao) + ".csv"; }

    public static string MontarArgs(Opcoes o, string entradaPc, string entradaMic, int sessao, double deslocamento)
    {
        StringBuilder a = new StringBuilder(ArgsCaptura(o, entradaPc, entradaMic, false));
        a.Append("-force_key_frames \"expr:gte(t,n_forced*1)\" ");
        // O relogio desta sessao continua de onde o anel estava: emendar com as anteriores nao volta no tempo
        if (deslocamento > 0)
            a.Append("-output_ts_offset ").Append(deslocamento.ToString("0.000", CultureInfo.InvariantCulture)).Append(' ');
        int n = o.Segundos + Folga;
        a.Append("-f segment -segment_time 1 -segment_wrap ").Append(n)
         .Append(" -segment_list ").Append(ListaDaSessao(sessao)).Append(" -segment_list_type csv -segment_list_size ").Append(n)
         .Append(" -segment_format mpegts -max_muxing_queue_size 4096 ").Append(NomeSessao(sessao)).Append("_%04d.ts");
        return a.ToString();
    }

    // Sessoes que tem lista no anel, da mais velha para a mais nova
    static List<int> Sessoes(string pasta)
    {
        List<int> r = new List<int>();
        try
        {
            foreach (string f in Directory.GetFiles(pasta, "lista_s*.csv"))
            {
                string n = Path.GetFileNameWithoutExtension(f);
                int s;
                if (int.TryParse(n.Substring(7), out s)) r.Add(s);
            }
        }
        catch { }
        r.Sort();
        return r;
    }

    static string LerLista(string arquivo)
    {
        string texto = null;
        for (int t = 0; t < 5 && string.IsNullOrEmpty(texto); t++)
        {
            try
            {
                using (FileStream f = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader r = new StreamReader(f))
                    texto = r.ReadToEnd();
            }
            catch (FileNotFoundException) { return null; }
            catch { }
            if (string.IsNullOrEmpty(texto)) Thread.Sleep(40);
        }
        return texto;
    }

    // Os ultimos pedacos prontos, em ordem (passando por todas as sessoes que
    // ainda estao no anel), mais o que esta sendo gravado agora
    public static List<string> EscolherPedacos(string pasta, int segundos, int tamanhoAnel)
    {
        List<string> nomes = new List<string>();
        List<int> sessoes = Sessoes(pasta);
        string ultimoPronto = null;
        int ultimaSessao = sessoes.Count > 0 ? sessoes[sessoes.Count - 1] : -1;
        List<string> daUltima = new List<string>();
        // Mais velho que isso a limpeza pode apagar durante o salvamento (ela usa + 10 s)
        DateTime velho = DateTime.UtcNow.AddSeconds(-(segundos + Folga + 5));

        foreach (int s in sessoes)
        {
            string texto = LerLista(Path.Combine(pasta, ListaDaSessao(s)));
            if (string.IsNullOrEmpty(texto)) continue;
            string pre = NomeSessao(s) + "_";
            foreach (string l in texto.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int v = l.IndexOf(',');
                string n = (v > 0 ? l.Substring(0, v) : l).Trim();
                if (!n.StartsWith(pre) || !n.EndsWith(".ts")) continue;
                string c = Path.Combine(pasta, n);
                if (!File.Exists(c)) continue;
                if (s == ultimaSessao) daUltima.Add(n);
                try { if (File.GetLastWriteTimeUtc(c) < velho) continue; } catch { continue; }
                nomes.Add(n);
            }
        }
        if (nomes.Count > 0) ultimoPronto = nomes[nomes.Count - 1];
        if (nomes.Count > segundos) nomes.RemoveRange(0, nomes.Count - segundos);

        // O pedaco que a sessao mais nova esta gravando: o seguinte ao ultimo
        // pronto dela (ou o primeiro, se ela acabou de comecar), se for mais novo
        if (ultimaSessao >= 0)
        {
            int prox = 0;
            if (daUltima.Count > 0)
            {
                string u = daUltima[daUltima.Count - 1];
                int num;
                if (!int.TryParse(u.Substring(u.Length - 7, 4), out num)) return nomes;
                prox = (num + 1) % tamanhoAnel;
            }
            string nome = NomeSessao(ultimaSessao) + "_" + prox.ToString("0000") + ".ts";
            string cp = Path.Combine(pasta, nome);
            try
            {
                if (File.Exists(cp) && new FileInfo(cp).Length > 0 && !nomes.Contains(nome) &&
                    (ultimoPronto == null ||
                     File.GetLastWriteTimeUtc(cp) >= File.GetLastWriteTimeUtc(Path.Combine(pasta, ultimoPronto)).AddMilliseconds(-500)))
                    nomes.Add(nome);
            }
            catch { }
        }
        return nomes;
    }

    // A sessao acabou a forca (perdeu a tela, travou): o pedaco que ela estava
    // gravando tem o ultimo segundo antes da queda, que pode ser o fim da
    // jogada. Com o ffmpeg ja fechado, acerta o fim dele e o poe na lista.
    public static void FecharSessao(string pasta, int sessao, int tamanhoAnel)
    {
        if (sessao < 0 || tamanhoAnel <= 0) return;
        try
        {
            string lista = Path.Combine(pasta, ListaDaSessao(sessao));
            string texto = (File.Exists(lista) ? LerLista(lista) : null) ?? "";
            string ultimo = null;
            foreach (string l in texto.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int v = l.IndexOf(',');
                ultimo = (v > 0 ? l.Substring(0, v) : l).Trim();
            }
            int prox = 0, num;
            if (ultimo != null)
            {
                if (ultimo.Length < 11 || !int.TryParse(ultimo.Substring(ultimo.Length - 7, 4), out num)) return;
                prox = (num + 1) % tamanhoAnel;
            }
            string nome = NomeSessao(sessao) + "_" + prox.ToString("0000") + ".ts";
            string c = Path.Combine(pasta, nome);
            if (!File.Exists(c) || new FileInfo(c).Length < 188 * 20 || texto.Contains(nome + ",")) return;
            // Mais velho que o ultimo pronto = sobra da volta anterior do anel
            if (ultimo != null && File.Exists(Path.Combine(pasta, ultimo)) &&
                File.GetLastWriteTimeUtc(c) < File.GetLastWriteTimeUtc(Path.Combine(pasta, ultimo))) return;
            Gravacao.CortarQuadroIncompleto(c);
            File.AppendAllText(lista, (texto.Length > 0 && !texto.EndsWith("\n") ? "\n" : "") + nome + ",0,0\n");
        }
        catch (Exception ex) { App.Log("Erro ao fechar a sessao do replay: " + ex.Message); }
    }

    // O pedaco ja esta pronto (o ffmpeg o pos na lista da sessao dele)?
    public static bool Listado(string pasta, string pedaco)
    {
        int s;
        if (pedaco.Length < 7 || !int.TryParse(pedaco.Substring(1, 5), out s)) return false;
        string texto = LerLista(Path.Combine(pasta, ListaDaSessao(s)));
        if (string.IsNullOrEmpty(texto)) return false;
        foreach (string l in texto.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            if (l.StartsWith(pedaco + ",") || l.Trim() == pedaco) return true;
        return false;
    }

    // Tira do anel as sessoes velhas: pedacos mais antigos que a duracao do
    // clipe (com folga) nunca entram num clipe. A sessao que esta gravando
    // agora so perde o que o proprio ffmpeg ja deixou para tras.
    public static void LimparAnel(string pasta, int segundos, bool tambemAtual)
    {
        try
        {
            if (!Directory.Exists(pasta)) return;
            DateTime limite = DateTime.UtcNow.AddSeconds(-(segundos + Folga + 10));
            string atual = sessaoAtual >= 0 && !tambemAtual ? NomeSessao(sessaoAtual) + "_" : null;
            foreach (string f in Directory.GetFiles(pasta, "s*_*.ts"))
            {
                string n = Path.GetFileName(f);
                if (atual != null && n.StartsWith(atual)) continue;
                try { if (File.GetLastWriteTimeUtc(f) < limite) File.Delete(f); } catch { }
            }
            // Lista sem nenhum pedaco = sessao acabou
            foreach (int s in Sessoes(pasta))
            {
                if (s == sessaoAtual) continue;
                if (Directory.GetFiles(pasta, NomeSessao(s) + "_*.ts").Length == 0)
                    try { File.Delete(Path.Combine(pasta, ListaDaSessao(s))); } catch { }
            }
            // Sobras da versao antiga do anel
            foreach (string f in Directory.GetFiles(pasta, "seg*.ts")) try { File.Delete(f); } catch { }
            string velha = Path.Combine(pasta, "lista.csv");
            if (File.Exists(velha)) try { File.Delete(velha); } catch { }
        }
        catch { }
    }

    public static string CaminhoNovo(string prefixo = "clipe-", string ext = ".mp4")
    {
        Directory.CreateDirectory(ConfigClipe.Pasta);
        string b = prefixo + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
        string arq = Path.Combine(ConfigClipe.Pasta, b + ext);
        for (int n = 2; File.Exists(arq); n++) arq = Path.Combine(ConfigClipe.Pasta, b + "_" + n + ext);
        return arq;
    }

    public static string Tamanho(long bytes)
    {
        if (bytes < 1024 * 1024) return Math.Max(1, bytes / 1024) + " KB";
        double mb = bytes / (1024.0 * 1024.0);
        return mb < 1024 ? mb.ToString(mb < 10 ? "0.0" : "0") + " MB" : (mb / 1024).ToString("0.0") + " GB";
    }

    // ---- Salvar ----
    public static void SalvarClipe()
    {
        if (!ConfigClipe.Ligado)
        {
            Aviso.Mostrar("Replay instantâneo desligado",
                "Ligue com " + Config.Atalhos[Config.AlternarReplay] + " ou na galeria (" + Config.Atalhos[Config.AbrirGaleria] + ")", Tema.Perigo);
            return;
        }
        if (Salvando) return;

        // Travada sem o ffmpeg fechar: reinicia, e o que foi gravado antes continua no anel
        if (Gravando && vigia != null && (vigia.TelaPerdida || vigia.Parado > 2000)) Travou();

        // Reiniciando (acabou de perder a tela): salva o que o anel tem
        List<string> pedacos = SegundosAtuais > 0 ? EscolherPedacos(ConfigClipe.PastaAnel, SegundosAtuais, anel) : new List<string>();
        if (!Gravando && pedacos.Count == 0)
        {
            Aviso.Mostrar("O replay não está gravando", Iniciando ? "Ainda está iniciando, tente de novo" : StatusLongo, Tema.Perigo);
            return;
        }
        if (pedacos.Count == 0)
        {
            Aviso.Mostrar("Ainda não há o que salvar", "O replay acabou de começar", Tema.Suave);
            return;
        }
        Salvando = true;
        Avisar();

        string destino = CaminhoNovo();
        bool hevc = Codificador != null && Codificador.StartsWith("hevc");
        string ultimo = pedacos[pedacos.Count - 1];
        bool emAndamento = !Listado(ConfigClipe.PastaAnel, ultimo);
        bool daSessaoAtual = Gravando && ultimo.StartsWith(NomeSessao(sessaoAtual) + "_");

        // Nao e de fundo de proposito: sair logo depois nao perde o clipe
        Thread t = new Thread(delegate()
        {
            // O pedaco que estava sendo gravado termina no meio de um quadro (o
            // fim do clipe saia com blocos cinza): espera ele fechar (ate ~1 s) ou,
            // se a sessao dele ja acabou (perdeu a tela), fica de fora
            if (emAndamento)
            {
                bool fechou = false;
                for (int i = 0; daSessaoAtual && i < 30 && !fechou; i++)
                {
                    Thread.Sleep(50);
                    fechou = Listado(ConfigClipe.PastaAnel, ultimo);
                }
                if (!fechou && pedacos.Count > 1) pedacos.RemoveAt(pedacos.Count - 1);
            }
            int segundos = pedacos.Count;
            string args = "-hide_banner -loglevel error -nostdin -y -i \"concat:" + string.Join("|", pedacos.ToArray()) +
                          "\" -map 0 -c copy " + (hevc ? "-tag:v hvc1 " : "") + "-movflags +faststart " + Ffmpeg.Aspas(destino);
            string saida = "", duracao = null;
            int cod = -3;
            try { cod = Ffmpeg.Rodar(args, ConfigClipe.PastaAnel, 60000, out saida); }
            catch (Exception ex) { saida = ex.Message; }
            long tam = 0;
            try { if (File.Exists(destino)) tam = new FileInfo(destino).Length; } catch { }
            bool ok = cod == 0 && tam > 0;
            if (ok)
            {
                try { Bitmap b = Miniaturas.Ler(destino, true, out duracao); if (b != null) b.Dispose(); } catch { }
            }
            else
            {
                App.Log("Erro ao salvar clipe (" + cod + "): " + saida);
                try { if (File.Exists(destino)) File.Delete(destino); } catch { }
            }
            NaJanela(delegate
            {
                Salvando = false;
                if (ok)
                {
                    if (Config.SomAoCapturar) Som.Tocar();
                    Aviso.Mostrar("Clipe salvo", (duracao ?? ConfigClipe.NomeDuracao(segundos)) + Tema.Ponto + Tamanho(tam) +
                                  Tema.Ponto + Path.GetFileName(destino), Tema.Sucesso);
                    if (Galeria.Atual != null) Galeria.Atual.Recarregar();
                }
                else Aviso.Mostrar("Não deu para salvar o clipe", Ffmpeg.Resumo(saida) ?? "erro " + cod, Tema.Perigo);
                Avisar();
            });
        });
        t.Start();
    }

    // ---- Baixar o ffmpeg pela tela de configuracoes ----
    public static void BaixarFfmpeg()
    {
        if (ProgressoDownload >= 0) return;
        ProgressoDownload = 0;
        Avisar();
        Ffmpeg.Baixar(
            delegate(int pct) { NaJanela(delegate { ProgressoDownload = pct; Avisar(); }); },
            delegate(string erro)
            {
                NaJanela(delegate
                {
                    ProgressoDownload = -1;
                    if (erro == null)
                    {
                        Aviso.Mostrar("ffmpeg instalado", "O replay instantâneo já pode gravar", Tema.Sucesso);
                        falhas = 0;
                        if (ConfigClipe.Ligado) Iniciar();
                    }
                    else Aviso.Mostrar("Não deu para baixar o ffmpeg", erro, Tema.Perigo);
                    Avisar();
                });
            });
    }
}

// Miniaturas da galeria, guardadas em disco: abrir a galeria de novo e instantaneo
static class Miniaturas
{
    public const int Largura = 384, Altura = 216;
    static readonly Color FundoMini = Color.FromArgb(16, 16, 20);

    static string Chave(FileInfo f)
    {
        ulong h = 14695981039346656037UL;   // FNV-1a
        foreach (char c in f.FullName.ToLowerInvariant() + "|" + f.Length + "|" + f.LastWriteTimeUtc.Ticks)
        {
            h ^= c;
            h *= 1099511628211UL;
        }
        return h.ToString("x16");
    }

    // Roda fora da thread da janela. null = nao conseguiu.
    public static Bitmap Ler(string caminho, bool video, out string duracao)
    {
        duracao = null;
        FileInfo f = new FileInfo(caminho);
        if (!f.Exists) return null;
        string ch = Chave(f);
        string jpg = Path.Combine(ConfigClipe.PastaMiniaturas, ch + ".jpg");
        string txt = Path.Combine(ConfigClipe.PastaMiniaturas, ch + ".txt");
        if (video && File.Exists(txt)) try { duracao = File.ReadAllText(txt); } catch { }
        if (File.Exists(jpg)) try { return Abrir(jpg); } catch { }
        Directory.CreateDirectory(ConfigClipe.PastaMiniaturas);

        if (video)
        {
            string saida;
            Ffmpeg.Rodar("-hide_banner -nostdin -y -ss 0.5 -i " + Ffmpeg.Aspas(caminho) + " -frames:v 1 -vf \"scale=" + Largura + ":" + Altura +
                         ":force_original_aspect_ratio=decrease,pad=" + Largura + ":" + Altura + ":(ow-iw)/2:(oh-ih)/2:color=0x101014\" -q:v 3 " +
                         Ffmpeg.Aspas(jpg), null, 20000, out saida);
            string d = LerDuracao(saida);
            if (d != null) { duracao = d; try { File.WriteAllText(txt, d); } catch { } }
            if (File.Exists(jpg)) try { return Abrir(jpg); } catch { }
            return null;
        }

        using (Bitmap p = Historico.LerPrevia(caminho, Largura, Altura))
        {
            Bitmap b = new Bitmap(Largura, Altura, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.Clear(FundoMini);
                g.DrawImage(p, (Largura - p.Width) / 2, (Altura - p.Height) / 2, p.Width, p.Height);
            }
            try { SalvarJpg(b, jpg); } catch { }
            return b;
        }
    }

    static Bitmap Abrir(string jpg)
    {
        using (MemoryStream ms = new MemoryStream(File.ReadAllBytes(jpg)))
        using (Image img = Image.FromStream(ms))
        {
            Bitmap b = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(b)) g.DrawImage(img, 0, 0, img.Width, img.Height);
            return b;
        }
    }

    static void SalvarJpg(Bitmap b, string arq)
    {
        foreach (ImageCodecInfo c in ImageCodecInfo.GetImageEncoders())
            if (c.FormatID == ImageFormat.Jpeg.Guid)
                using (EncoderParameters p = new EncoderParameters(1))
                {
                    p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 85L);
                    b.Save(arq, c, p);
                    return;
                }
    }

    // "Duration: 00:00:30.03" -> "0:30"
    public static string LerDuracao(string saida)
    {
        if (saida == null) return null;
        int i = saida.IndexOf("Duration: ");
        if (i < 0 || saida.Length < i + 21) return null;
        TimeSpan t;
        if (!TimeSpan.TryParse(saida.Substring(i + 10, 11), CultureInfo.InvariantCulture, out t)) return null;
        int s = (int)Math.Round(t.TotalSeconds);
        return s >= 3600 ? (s / 3600) + ":" + (s / 60 % 60).ToString("00") + ":" + (s % 60).ToString("00")
                         : (s / 60) + ":" + (s % 60).ToString("00");
    }
}

// Gravacao normal (Alt + F9): grava ate parar. Vai em partes .ts (tocaveis
// mesmo se o PC desligar no meio) numa pasta da sessao e, ao parar, as partes
// viram um .mp4 so, sem recodificar. Se a captura cair (Alt+Tab num jogo em
// tela cheia), abre outra parte com o relogio continuando: o video final fica
// inteiro, com um salto de ~1 s no lugar da queda.
static class Gravacao
{
    public static bool Ativa, Iniciando, Parando;
    public static DateTime Inicio;
    public static readonly string PastaTemp = Path.Combine(ConfigClipe.Local, "gravando");

    static Process proc;
    static Vigia vigia;
    static SomCaptura pc, mic;
    static string sessao, codificador;   // sessao = pasta com as partes
    static int geracao, parte;
    static readonly Stopwatch relogio = new Stopwatch();
    static DateTime ultimoAvisoTravou;
    static Indicador indicador;
    static readonly List<string> linhas = new List<string>();

    public static string Tempo
    {
        get
        {
            TimeSpan t = DateTime.Now - Inicio;
            return t.TotalHours >= 1 ? (int)t.TotalHours + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00")
                                     : (int)t.TotalMinutes + ":" + t.Seconds.ToString("00");
        }
    }

    public static void Alternar()
    {
        if (Ativa) Parar();
        else if (!Iniciando && !Parando) Iniciar(false);
    }

    public static void Iniciar(bool continuacao)
    {
        if (Ativa || Iniciando || Parando) return;
        if (Ffmpeg.Caminho == null)
        {
            Aviso.Mostrar("Falta o ffmpeg", "Baixe nas configurações da galeria (" + Config.Atalhos[Config.AbrirGaleria] + ")", Tema.Perigo);
            return;
        }
        Iniciando = true;
        Replay.Notificar();
        Replay.Opcoes o = Replay.OpcoesAtuais();
        Screen tela = Replay.MonitorEscolhido();
        bool comPc = ConfigClipe.SomPc, comMic = ConfigClipe.Microfone;
        int g = ++geracao;
        if (!continuacao || sessao == null)
        {
            sessao = Path.Combine(PastaTemp, "gravacao-" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
            parte = 0;
            relogio.Restart();
        }
        string pasta = sessao;
        int numero = ++parte;
        double deslocamento = numero == 1 ? 0 : relogio.Elapsed.TotalSeconds;

        Thread t = new Thread(delegate()
        {
            SomCaptura a = null, m = null;
            try
            {
                o.Monitor = Math.Max(0, Dxgi.IndiceDoMonitor(tela.DeviceName));
                o.Codificador = Replay.Escolher(o.Codec, o.Monitor);
                if (o.Codificador == null) throw new Exception("a placa de vídeo não aceitou " + Replay.NomeCodec(o.Codec));
                Directory.CreateDirectory(pasta);
                string arq = Path.Combine(pasta, NomeParte(numero));
                int pid = Process.GetCurrentProcess().Id;
                if (comPc) a = Replay.AbrirSom(false, "TrajadoTools-gpc-" + pid + "-" + g);
                if (comMic) m = Replay.AbrirSom(true, "TrajadoTools-gmic-" + pid + "-" + g);

                string args = Ffmpeg.ArgsProgresso + Replay.ArgsCaptura(o, a == null ? null : a.Entrada, m == null ? null : m.Entrada, true) +
                              (deslocamento > 0 ? "-output_ts_offset " + deslocamento.ToString("0.000", CultureInfo.InvariantCulture) + " " : "") +
                              "-f mpegts " + Ffmpeg.Aspas(arq);
                lock (linhas) linhas.Clear();
                Process p = new Process();
                p.StartInfo = Ffmpeg.Info(args, pasta);
                p.StartInfo.RedirectStandardInput = true;
                Vigia v = new Vigia();
                Ffmpeg.Vigiar(p, v);
                p.EnableRaisingEvents = true;
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                {
                    if (string.IsNullOrEmpty(e.Data)) return;
                    lock (linhas) { linhas.Add(e.Data); if (linhas.Count > 12) linhas.RemoveAt(0); }
                    if (!v.TelaPerdida && Vigia.PerdeuATela(e.Data))
                    {
                        v.TelaPerdida = true;
                        Replay.NaJanela(delegate { if (vigia == v) Caiu(g, p, "a captura perdeu a tela"); });
                    }
                };
                p.Exited += delegate { Replay.NaJanela(delegate { Caiu(g, p, null); }); };
                p.Start();
                Trabalho.Prender(p);
                try { p.PriorityClass = ProcessPriorityClass.AboveNormal; } catch { }
                p.BeginErrorReadLine();
                p.BeginOutputReadLine();

                SomCaptura af = a, mf = m;
                a = null;
                m = null;
                Replay.NaJanela(delegate
                {
                    proc = p;
                    vigia = v;
                    pc = af;
                    mic = mf;
                    codificador = o.Codificador;
                    Iniciando = false;
                    Ativa = true;
                    if (!continuacao) Inicio = DateTime.Now;
                    if (p.HasExited) { Caiu(g, p, null); return; }
                    if (v.TelaPerdida) { Caiu(g, p, "a captura perdeu a tela"); return; }
                    if (indicador == null) { indicador = new Indicador(tela.Bounds); indicador.Show(); }
                    if (!continuacao)
                        Aviso.Mostrar("Gravação iniciada", Config.Atalhos[Config.Gravar] + " para parar", Tema.Perigo);
                    Replay.Notificar();
                });
            }
            catch (Exception ex)
            {
                if (a != null) a.Dispose();
                if (m != null) m.Dispose();
                App.Log("Erro ao iniciar a gravacao: " + ex);
                Replay.NaJanela(delegate
                {
                    Iniciando = false;
                    FecharIndicador();
                    Aviso.Mostrar("Não deu para gravar", ex.Message, Tema.Perigo);
                    // Se ja havia partes gravadas (continuacao), elas nao se perdem
                    if (continuacao) Encerrar(ex.Message, false, true);
                    Replay.Notificar();
                });
            }
        });
        t.IsBackground = true;
        t.Start();
    }

    public static string NomeParte(int n) { return "parte" + n.ToString("0000") + ".ts"; }

    // Chamado a cada segundo pelo replay
    public static void Vigiar()
    {
        if (indicador != null) indicador.Invalidate();
        if (Ativa) Replay.Notificar();   // tempo na galeria
        if (Ativa && vigia != null && (vigia.TelaPerdida || vigia.Parado > Replay.TravadoMs))
            Caiu(geracao, proc, vigia.TelaPerdida ? "a captura perdeu a tela" : "a captura da tela travou");
    }

    public static void Parar() { Encerrar(null, false); }

    // O ffmpeg fechou ou travou no meio. Travou = continua numa parte nova, no mesmo video.
    static void Caiu(int g, Process p, string travou)
    {
        if (g != geracao || proc != p || !Ativa) return;
        string saida;
        lock (linhas) saida = string.Join("\n", linhas.ToArray());
        App.Log("Gravacao interrompida (" + (travou ?? "ffmpeg fechou") + ", parte " + parte + "): " + saida);
        Encerrar(travou ?? Ffmpeg.Resumo(saida) ?? "o ffmpeg fechou", travou != null);
    }

    static void Encerrar(string motivo, bool continuar, bool jaParado = false)
    {
        if (!Ativa && !jaParado) return;
        geracao++;
        Ativa = false;
        Parando = true;
        Process p = proc;
        SomCaptura a = pc, m = mic;
        string pasta = sessao, enc = codificador;
        bool perdida = motivo == "a captura perdeu a tela";
        proc = null; vigia = null; pc = null; mic = null;
        if (!continuar) { FecharIndicador(); sessao = null; }
        Replay.Notificar();

        // Nao e de fundo: sair do programa no meio nao perde a gravacao
        Thread t = new Thread(delegate()
        {
            Terminar(p, a, m, continuar && !perdida);   // congelado nao le o "q"
            string destino = null, info = null;
            bool ok = continuar || Finalizar(pasta, enc, out destino, out info);
            Replay.NaJanela(delegate
            {
                Parando = false;
                if (continuar)
                {
                    // Perder a tela e normal (Alt+Tab num jogo em tela cheia): segue calado
                    if (!perdida && (DateTime.Now - ultimoAvisoTravou).TotalSeconds > 60)
                    {
                        ultimoAvisoTravou = DateTime.Now;
                        Aviso.Mostrar("A captura travou", "A gravação continua no mesmo vídeo", Tema.Suave);
                    }
                    Iniciar(true);
                }
                else if (ok)
                {
                    if (Config.SomAoCapturar) Som.Tocar();
                    Aviso.Mostrar(motivo == null ? "Gravação salva" : "Gravação interrompida: " + motivo, info, motivo == null ? Tema.Sucesso : Tema.Perigo);
                }
                else Aviso.Mostrar("Não deu para salvar a gravação", info, Tema.Perigo);
                if (Galeria.Atual != null) Galeria.Atual.Recarregar();
                Replay.Notificar();
            });
        });
        t.Start();
    }

    // "q" faz o ffmpeg fechar o arquivo direito
    static void Terminar(Process p, SomCaptura a, SomCaptura m, bool matar = false)
    {
        if (p != null)
        {
            if (matar) { try { if (!p.HasExited) p.Kill(); p.WaitForExit(3000); } catch { } }
            else
            {
                try { if (!p.HasExited) { p.StandardInput.Write("q"); p.StandardInput.Flush(); } } catch { }
                try { if (!p.WaitForExit(15000)) p.Kill(); } catch { }
            }
        }
        if (a != null) a.Dispose();
        if (m != null) m.Dispose();
    }

    // Partes da sessao, em ordem, sem as vazias
    public static List<string> Partes(string pasta)
    {
        List<string> r = new List<string>();
        if (pasta == null || !Directory.Exists(pasta)) return r;
        foreach (string f in Directory.GetFiles(pasta, "parte*.ts"))
        {
            try { if (new FileInfo(f).Length > 0) r.Add(Path.GetFileName(f)); } catch { }
        }
        r.Sort(StringComparer.OrdinalIgnoreCase);
        return r;
    }

    // Um ffmpeg fechado a forca deixa o ultimo quadro pela metade (blocos
    // cinza na emenda). Corta o .ts no comeco do ultimo quadro de video: o
    // arquivo e feito de pacotes de 188 bytes e o quadro comeca num pacote com
    // inicio de PES de video (00 00 01 E0..EF). Perder 1 quadro nao se ve.
    public static void CortarQuadroIncompleto(string arq)
    {
        try
        {
            using (FileStream f = new FileStream(arq, FileMode.Open, FileAccess.ReadWrite))
            {
                long n = f.Length / 188;
                byte[] b = new byte[188];
                long limite = Math.Max(1, n - 100000);   // ~19 MB para tras: um quadro nunca e maior
                for (long i = n - 1; i >= limite; i--)
                {
                    f.Position = i * 188;
                    if (f.Read(b, 0, 188) != 188 || b[0] != 0x47 || (b[1] & 0x40) == 0) continue;
                    int afc = (b[3] >> 4) & 3, p = 4;
                    if (afc == 2 || afc == 0) continue;   // sem dados
                    if (afc == 3) p += 1 + b[4];
                    if (p + 4 > 188) continue;
                    if (b[p] == 0 && b[p + 1] == 0 && b[p + 2] == 1 && b[p + 3] >= 0xE0 && b[p + 3] <= 0xEF)
                    {
                        f.SetLength(i * 188);
                        return;
                    }
                }
            }
        }
        catch (Exception ex) { App.Log("Erro ao acertar o fim da parte " + Path.GetFileName(arq) + ": " + ex.Message); }
    }

    // Partes -> um .mp4 na pasta dos clipes (o .ts aceita ser emendado byte a
    // byte, como no replay). Se nao der, vai um .ts emendado, que tambem toca.
    // todasCortadas = recuperando depois de o app cair (nenhuma parte fechou direito).
    static bool Finalizar(string pasta, string enc, out string destino, out string info, bool todasCortadas = false)
    {
        destino = null;
        info = "";
        try
        {
            List<string> partes = Partes(pasta);
            if (partes.Count == 0)
            {
                info = "nada foi gravado";
                try { if (pasta != null && Directory.Exists(pasta)) Directory.Delete(pasta, true); } catch { }
                return false;
            }
            // So a ultima parte fechou com o "q"; as outras cairam no meio
            for (int i = 0; i < partes.Count; i++)
                if (todasCortadas || i < partes.Count - 1) CortarQuadroIncompleto(Path.Combine(pasta, partes[i]));
            partes = Partes(pasta);
            string nome = Path.GetFileName(pasta);
            destino = Path.Combine(ConfigClipe.Pasta, nome + ".mp4");
            Directory.CreateDirectory(ConfigClipe.Pasta);
            for (int n = 2; File.Exists(destino); n++) destino = Path.Combine(ConfigClipe.Pasta, nome + "_" + n + ".mp4");
            bool hevc = enc != null && enc.StartsWith("hevc");
            string saida;
            int cod = Ffmpeg.Rodar("-hide_banner -loglevel error -nostdin -y -i \"concat:" + string.Join("|", partes.ToArray()) +
                                   "\" -map 0 -c copy " + (hevc ? "-tag:v hvc1 " : "") + "-movflags +faststart " + Ffmpeg.Aspas(destino),
                                   pasta, 600000, out saida);
            if (!(cod == 0 && File.Exists(destino) && new FileInfo(destino).Length > 0))
            {
                App.Log("Erro ao converter a gravacao (" + cod + "): " + saida);
                try { if (File.Exists(destino)) File.Delete(destino); } catch { }
                destino = Path.ChangeExtension(destino, ".ts");
                using (FileStream fo = File.Create(destino))
                    foreach (string pt in partes)
                        using (FileStream fi = File.OpenRead(Path.Combine(pasta, pt))) fi.CopyTo(fo);
            }
            Directory.Delete(pasta, true);
            string dur;
            try { Bitmap b = Miniaturas.Ler(destino, true, out dur); if (b != null) b.Dispose(); } catch { dur = null; }
            info = (dur != null ? dur + Tema.Ponto : "") + Replay.Tamanho(new FileInfo(destino).Length) + Tema.Ponto + Path.GetFileName(destino);
            return true;
        }
        catch (Exception ex)
        {
            App.Log("Erro ao finalizar a gravacao: " + ex);
            info = ex.Message;
            return false;
        }
    }

    // O app fechou ou caiu no meio de uma gravacao: as partes viram video na
    // pasta dos clipes (em fundo: uma gravacao longa leva alguns segundos)
    public static void Recuperar()
    {
        try
        {
            if (!Directory.Exists(PastaTemp)) return;
            // Gravacoes da versao 1.7 (um .mkv so)
            foreach (string f in Directory.GetFiles(PastaTemp, "*.mkv"))
            {
                if (new FileInfo(f).Length == 0) { File.Delete(f); continue; }
                Directory.CreateDirectory(ConfigClipe.Pasta);
                string d = Path.Combine(ConfigClipe.Pasta, Path.GetFileName(f));
                for (int n = 2; File.Exists(d); n++) d = Path.Combine(ConfigClipe.Pasta, Path.GetFileNameWithoutExtension(f) + "_" + n + ".mkv");
                File.Move(f, d);
            }
            string[] pastas = Directory.GetDirectories(PastaTemp, "gravacao-*");
            if (pastas.Length == 0) return;
            Thread t = new Thread(delegate()
            {
                foreach (string p in pastas)
                {
                    if (p == sessao) continue;   // gravando agora
                    string destino, info;
                    if (Finalizar(p, null, out destino, out info, true)) App.Log("Gravacao recuperada: " + info);
                }
                Replay.NaJanela(delegate { if (Galeria.Atual != null) Galeria.Atual.Recarregar(); });
            });
            t.Start();
        }
        catch (Exception ex) { App.Log("Erro ao recuperar gravacao: " + ex.Message); }
    }

    // Saindo do programa: fecha a parte atual e deixa para o Recuperar da proxima vez
    public static void ParaSair()
    {
        FecharIndicador();
        if (!Ativa) return;
        Ativa = false;
        geracao++;
        Terminar(proc, pc, mic);
        proc = null; pc = null; mic = null;
        sessao = null;
    }

    static void FecharIndicador()
    {
        if (indicador != null) { indicador.Close(); indicador = null; }
    }
}

// ---------------------------------------------------------------------
// EDITOR DE CLIPE: cortar e ajustar o som de um video da galeria
// ---------------------------------------------------------------------
// Salvar copia o video sem recodificar: e instantaneo e nao perde
// qualidade. Para isso o inicio do corte encaixa num quadro-chave (os
// clipes e gravacoes tem um a cada 1 s); os quadros-chave vem do indice do
// proprio .mp4, sem precisar de ffprobe. So o som e recodificado, e so se
// o volume mudar. Arquivo que nao e .mp4 (gravacao recuperada) e recodificado.
static class CorteClipe
{
    public class Info
    {
        public double Duracao;                               // segundos
        public List<double> Chaves = new List<double>();     // inicio de cada quadro-chave, em ordem
        public double Quadro = 1 / 60.0;                     // duracao de um quadro
    }

    // null = nao e um .mp4 que da para ler
    public static Info Ler(string arquivo)
    {
        try
        {
            using (FileStream f = File.OpenRead(arquivo))
            using (BinaryReader r = new BinaryReader(f))
            {
                long moov = Achar(r, 0, f.Length, "moov");
                if (moov < 0) return null;
                long fimMoov = moov + Tamanho(r, moov);
                double duracaoTotal = 0;
                uint escalaFilme = 0;
                long mvhd = Achar(r, moov + 8, fimMoov, "mvhd");
                if (mvhd >= 0)
                {
                    f.Position = mvhd + 8;
                    int versao = r.ReadByte(); f.Position += 3;
                    f.Position += versao == 1 ? 16 : 8;
                    escalaFilme = U32(r);
                    double dur = versao == 1 ? U64(r) : U32(r);
                    if (escalaFilme > 0) duracaoTotal = dur / escalaFilme;
                }
                Info video = null;
                for (long p = moov + 8; p < fimMoov; )
                {
                    long t = Tamanho(r, p);
                    if (t < 8) break;
                    if (Tipo(r, p) == "trak")
                    {
                        Info i = LerTrilha(r, p, p + t, escalaFilme);
                        if (i != null && video == null) video = i;
                    }
                    p += t;
                }
                if (video == null) return null;
                if (duracaoTotal > 0) video.Duracao = Math.Max(video.Duracao, duracaoTotal);
                if (video.Chaves.Count == 0) video.Chaves.Add(0);
                return video;
            }
        }
        catch { return null; }
    }

    static Info LerTrilha(BinaryReader r, long ini, long fim, uint escalaFilme)
    {
        long mdia = Achar(r, ini + 8, fim, "mdia");
        if (mdia < 0) return null;
        long fimMdia = mdia + Tamanho(r, mdia);
        long hdlr = Achar(r, mdia + 8, fimMdia, "hdlr");
        if (hdlr < 0) return null;
        r.BaseStream.Position = hdlr + 16;
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "vide") return null;

        long mdhd = Achar(r, mdia + 8, fimMdia, "mdhd");
        r.BaseStream.Position = mdhd + 8;
        int v = r.ReadByte(); r.BaseStream.Position += 3;
        r.BaseStream.Position += v == 1 ? 16 : 8;
        uint escala = U32(r);
        double duracao = v == 1 ? U64(r) : U32(r);
        if (escala == 0) return null;

        // Lista de edicao: o trecho vazio no comeco atrasa o video (nos clipes,
        // ~0,021 s, porque o som comeca antes) e o tempo de midia adianta (o
        // ffmpeg o usa por causa dos quadros B). Sem isso o corte cai 1 s antes.
        long tempoMidia = 0;
        double atraso = 0;
        long edts = Achar(r, ini + 8, fim, "edts");
        if (edts >= 0)
        {
            long elst = Achar(r, edts + 8, edts + Tamanho(r, edts), "elst");
            if (elst >= 0)
            {
                r.BaseStream.Position = elst + 8;
                int ve = r.ReadByte(); r.BaseStream.Position += 3;
                uint n = U32(r);
                for (uint k = 0; k < n; k++)
                {
                    long dur = ve == 1 ? (long)U64(r) : U32(r);
                    long mt = ve == 1 ? (long)U64(r) : (int)U32(r);
                    r.BaseStream.Position += 4;
                    if (mt >= 0) { tempoMidia = mt; break; }
                    if (escalaFilme > 0) atraso += dur / (double)escalaFilme;   // -1 = trecho vazio
                }
            }
        }

        long minf = Achar(r, mdia + 8, fimMdia, "minf");
        long stbl = minf < 0 ? -1 : Achar(r, minf + 8, minf + Tamanho(r, minf), "stbl");
        if (stbl < 0) return null;
        long fimStbl = stbl + Tamanho(r, stbl);

        // stts: duracao de cada amostra -> tempo de decodificacao (dts)
        List<long> dts = new List<long>();
        long stts = Achar(r, stbl + 8, fimStbl, "stts");
        if (stts < 0) return null;
        r.BaseStream.Position = stts + 12;
        uint entradas = U32(r);
        long relogio = 0, delta = 0;
        for (uint k = 0; k < entradas; k++)
        {
            uint qtd = U32(r); delta = U32(r);
            for (uint q = 0; q < qtd; q++) { dts.Add(relogio); relogio += delta; }
        }

        // ctts: quanto cada amostra aparece depois de ser decodificada
        long[] desloc = null;
        long ctts = Achar(r, stbl + 8, fimStbl, "ctts");
        if (ctts >= 0)
        {
            r.BaseStream.Position = ctts + 8;
            int vc = r.ReadByte(); r.BaseStream.Position += 3;
            uint n = U32(r);
            desloc = new long[dts.Count];
            int idx = 0;
            for (uint k = 0; k < n && idx < desloc.Length; k++)
            {
                uint qtd = U32(r);
                uint bruto = U32(r);
                long d = vc == 1 ? (long)(int)bruto : (long)bruto;   // versao 1 tem sinal
                for (uint q = 0; q < qtd && idx < desloc.Length; q++) desloc[idx++] = d;
            }
        }

        Info info = new Info();
        info.Duracao = duracao / escala;
        if (delta > 0) info.Quadro = delta / (double)escala;
        long stss = Achar(r, stbl + 8, fimStbl, "stss");
        if (stss < 0)
        {
            info.Chaves.Add(0);   // sem tabela = todo quadro e chave: corta em qualquer ponto
            info.Quadro = 0;
            return info;
        }
        r.BaseStream.Position = stss + 12;
        uint nChaves = U32(r);
        for (uint k = 0; k < nChaves; k++)
        {
            int amostra = (int)U32(r) - 1;
            if (amostra < 0 || amostra >= dts.Count) continue;
            long pts = dts[amostra] + (desloc != null ? desloc[amostra] : 0) - tempoMidia;
            info.Chaves.Add(Math.Max(0, atraso + pts / (double)escala));
        }
        info.Chaves.Sort();
        return info;
    }

    static long Achar(BinaryReader r, long ini, long fim, string tipo)
    {
        for (long p = ini; p + 8 <= fim; )
        {
            long t = Tamanho(r, p);
            if (t < 8) return -1;
            if (Tipo(r, p) == tipo) return p;
            p += t;
        }
        return -1;
    }

    static long Tamanho(BinaryReader r, long p)
    {
        r.BaseStream.Position = p;
        long t = U32(r);
        if (t == 1) { r.BaseStream.Position = p + 8; t = (long)U64(r); }
        else if (t == 0) t = r.BaseStream.Length - p;
        return t;
    }

    static string Tipo(BinaryReader r, long p)
    {
        r.BaseStream.Position = p + 4;
        return Encoding.ASCII.GetString(r.ReadBytes(4));
    }

    static uint U32(BinaryReader r) { byte[] b = r.ReadBytes(4); return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); }
    static ulong U64(BinaryReader r) { return ((ulong)U32(r) << 32) | U32(r); }

    // Quadro-chave mais perto de t (o inicio do corte so pode cair num deles)
    public static double ChaveMaisPerto(Info i, double t)
    {
        if (i == null || i.Quadro == 0 || i.Chaves.Count == 0) return t;
        double melhor = i.Chaves[0];
        foreach (double c in i.Chaves) if (Math.Abs(c - t) < Math.Abs(melhor - t)) melhor = c;
        return melhor;
    }

    static string Num(double v) { return v.ToString("0.000", CultureInfo.InvariantCulture); }

    // Linha de comando do ffmpeg para o corte. copiar = sem recodificar o video.
    public static string Argumentos(string entrada, string saida, double inicio, double fim, int volume, bool mudo, bool copiar)
    {
        StringBuilder a = new StringBuilder("-hide_banner -loglevel error -nostdin -y ");
        // Copiando, o ffmpeg comeca no quadro-chave anterior ao ponto pedido: 8 ms
        // a mais garantem que o arredondamento nao caia no quadro-chave de 1 s antes
        double ss = copiar ? inicio + 0.008 : inicio;
        a.Append("-ss ").Append(Num(ss)).Append(" -to ").Append(Num(fim)).Append(" -i ").Append(Ffmpeg.Aspas(entrada)).Append(' ');
        a.Append("-map 0:v:0 ");
        if (!mudo) a.Append("-map 0:a? ");
        a.Append(copiar ? "-c:v copy " : "-c:v libx264 -preset veryfast -crf 18 -pix_fmt yuv420p ");
        if (mudo) a.Append("-an ");
        else if (volume == 100 && copiar) a.Append("-c:a copy ");
        else
        {
            a.Append("-c:a aac -b:a 192k ");
            if (volume != 100) a.Append("-af volume=").Append((volume / 100.0).ToString("0.00", CultureInfo.InvariantCulture)).Append(' ');
        }
        a.Append("-avoid_negative_ts make_zero -movflags +faststart ").Append(Ffmpeg.Aspas(saida));
        return a.ToString();
    }

    public static string NomeNovo(string original)
    {
        string pasta = Path.GetDirectoryName(original), nome = Path.GetFileNameWithoutExtension(original);
        string d = Path.Combine(pasta, nome + "-corte.mp4");
        for (int n = 2; File.Exists(d); n++) d = Path.Combine(pasta, nome + "-corte" + n + ".mp4");
        return d;
    }

    // Faz o corte. Roda fora da thread da janela. null = deu certo; senao, o erro.
    public static string Exportar(string entrada, string saida, double inicio, double fim, int volume, bool mudo)
    {
        if (Ffmpeg.Caminho == null) return "falta o ffmpeg";
        bool copiar = Path.GetExtension(entrada).Equals(".mp4", StringComparison.OrdinalIgnoreCase) && Ler(entrada) != null;
        string saidaTxt;
        int cod = Ffmpeg.Rodar(Argumentos(entrada, saida, inicio, fim, volume, mudo, copiar), null, copiar ? 120000 : 1800000, out saidaTxt);
        bool ok = cod == 0 && File.Exists(saida) && new FileInfo(saida).Length > 0;
        if (ok) return null;
        App.Log("Erro ao cortar o clipe (" + cod + "): " + saidaTxt);
        try { if (File.Exists(saida)) File.Delete(saida); } catch { }
        return Ffmpeg.Resumo(saidaTxt) ?? "erro " + cod;
    }

    // VARIOS TRECHOS (v2.1): o video com pedacos do meio removidos. Um trecho
    // so = o corte de sempre, sem recodificar. Mais de um = recodifica, porque
    // a emenda precisa cair no quadro exato (sem recodificar, cada trecho teria
    // de comecar num quadro-chave e a remocao "comeria" ate 1 s a mais).
    //
    // v2.2 (27/11/2026): numa gravacao de 5 min 42 s a v2.1 levou 102 s, sem
    // progresso na tela, e o dono achou que tinha travado. O gargalo era o
    // NVENC no preset p5 (3x o tempo real), nao a decodificacao. Agora:
    // decodifica e codifica na placa (CUDA + NVENC p2) = 29 s no mesmo arquivo,
    // com a mesma qualidade medida (SSIM 0,9976 nos dois). progresso recebe
    // 0..1; cancelado() interrompe. Outro codificador so e tentado quando o
    // anterior recusa logo de cara (nunca depois de rodar minutos).
    public static string ExportarTrechos(string entrada, string saida, List<double[]> trechos, int volume, bool mudo,
                                         Action<double> progresso = null, Func<bool> cancelado = null)
    {
        if (trechos == null || trechos.Count == 0) return "não sobrou nada do vídeo";
        if (trechos.Count == 1) return Exportar(entrada, saida, trechos[0][0], trechos[0][1], volume, mudo);
        if (Ffmpeg.Caminho == null) return "falta o ffmpeg";
        bool comSom = !mudo && TemSom(entrada);
        double total = 0;
        foreach (double[] t in trechos) total += t[1] - t[0];
        string ultimoErro = null;
        foreach (string[] tentativa in TentativasDeEmenda())
        {
            string enc = tentativa[0];
            bool naPlaca = tentativa[1] == "cuda";
            string saidaTxt;
            Stopwatch relogio = Stopwatch.StartNew();
            int cod = Ffmpeg.RodarComProgresso(ArgumentosTrechos(entrada, saida, trechos, volume, comSom, enc, naPlaca), 3600000,
                delegate(double seg) { if (progresso != null && total > 0) progresso(Math.Min(1, seg / total)); },
                cancelado, out saidaTxt);
            if (cod == 0 && File.Exists(saida) && new FileInfo(saida).Length > 0) return null;
            try { if (File.Exists(saida)) File.Delete(saida); } catch { }
            if (cod == -3) return "cancelado";
            App.Log("Erro ao emendar os trechos com " + enc + (naPlaca ? " (CUDA)" : "") + " (" + cod + "): " + saidaTxt);
            ultimoErro = Ffmpeg.Resumo(saidaTxt) ?? "erro " + cod;
            if (relogio.ElapsedMilliseconds > 15000) break;   // rodou de verdade e falhou: nao recomeca tudo com outro
        }
        return ultimoErro;
    }

    // {codificador, "cuda" ou ""}: o do replay primeiro (ja se sabe que
    // funciona neste PC); NVENC tenta antes com a decodificacao na placa
    static List<string[]> TentativasDeEmenda()
    {
        List<string> encs = new List<string>();
        string emUso = Replay.Codificador;
        if (emUso != null && emUso.StartsWith("h264")) encs.Add(emUso);
        foreach (string e in new[] { "h264_nvenc", "h264_amf", "h264_qsv", "libx264" }) if (!encs.Contains(e)) encs.Add(e);
        List<string[]> l = new List<string[]>();
        foreach (string e in encs)
        {
            if (e.EndsWith("_nvenc")) l.Add(new[] { e, "cuda" });
            l.Add(new[] { e, "" });
        }
        return l;
    }

    static string ArgsQualidade(string enc)
    {
        if (enc.EndsWith("_nvenc")) return "-c:v " + enc + " -preset p2 -rc vbr -cq 19 -b:v 0 ";
        if (enc.EndsWith("_amf")) return "-c:v " + enc + " -quality speed -rc cqp -qp_i 18 -qp_p 20 ";
        if (enc.EndsWith("_qsv")) return "-c:v " + enc + " -preset veryfast -global_quality 20 ";
        return "-c:v libx264 -preset veryfast -crf 18 ";
    }

    public static string ArgumentosTrechos(string entrada, string saida, List<double[]> trechos, int volume, bool comSom, string enc, bool naPlaca = false)
    {
        // Pula direto para o primeiro trecho (numa gravacao longa nao decodifica
        // o comeco a toa); os tempos dos filtros ficam relativos a esse ponto
        double base0 = Math.Max(0, trechos[0][0] - 1);
        StringBuilder a = new StringBuilder("-hide_banner -loglevel error -nostdin -y ");
        // na placa: os quadros nem saem da memoria de video (trim/concat so
        // mexem no tempo, aceitam quadro CUDA)
        if (naPlaca) a.Append("-hwaccel cuda -hwaccel_output_format cuda ");
        if (base0 > 0) a.Append("-ss ").Append(Num(base0)).Append(' ');
        a.Append("-i ").Append(Ffmpeg.Aspas(entrada)).Append(' ');
        StringBuilder f = new StringBuilder();
        StringBuilder juntar = new StringBuilder();
        for (int i = 0; i < trechos.Count; i++)
        {
            string ini = Num(trechos[i][0] - base0), fim = Num(trechos[i][1] - base0);
            f.Append("[0:v:0]trim=start=").Append(ini).Append(":end=").Append(fim).Append(",setpts=PTS-STARTPTS[v").Append(i).Append("];");
            juntar.Append("[v").Append(i).Append(']');
            if (comSom)
            {
                f.Append("[0:a:0]atrim=start=").Append(ini).Append(":end=").Append(fim).Append(",asetpts=PTS-STARTPTS[a").Append(i).Append("];");
                juntar.Append("[a").Append(i).Append(']');
            }
        }
        f.Append(juntar).Append("concat=n=").Append(trechos.Count).Append(":v=1:a=").Append(comSom ? 1 : 0);
        f.Append(comSom ? "[vv][aa]" : "[vv]");
        if (comSom && volume != 100)
            f.Append(";[aa]volume=").Append((volume / 100.0).ToString("0.00", CultureInfo.InvariantCulture)).Append("[ab]");
        a.Append("-filter_complex \"").Append(f).Append("\" -map \"[vv]\" ");
        if (comSom) a.Append("-map \"[").Append(volume != 100 ? "ab" : "aa").Append("]\" -c:a aac -b:a 192k ");
        else a.Append("-an ");
        a.Append(ArgsQualidade(enc));
        if (!naPlaca) a.Append("-pix_fmt yuv420p ");
        a.Append("-movflags +faststart ").Append(Ffmpeg.Aspas(saida));
        return a.ToString();
    }

    // O arquivo tem trilha de som? (o ffmpeg lista as trilhas ao abrir)
    public static bool TemSom(string arquivo)
    {
        string s;
        Ffmpeg.Rodar("-hide_banner -nostdin -i " + Ffmpeg.Aspas(arquivo), null, 30000, out s);
        return s != null && s.Contains("Audio:");
    }

    // Faixa de miniaturas para a linha do tempo, num ffmpeg so: cada entrada
    // pula direto para um ponto (rapido mesmo numa gravacao de 1 hora)
    public static Bitmap Miniaturas(string arquivo, double duracao, int quantas, int altura)
    {
        if (Ffmpeg.Caminho == null || duracao <= 0) return null;
        string png = Path.Combine(Path.GetTempPath(), "TrajadoTools-faixa-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            StringBuilder a = new StringBuilder("-hide_banner -loglevel error -nostdin -y ");
            StringBuilder fil = new StringBuilder();
            for (int i = 0; i < quantas; i++)
            {
                double t = duracao * (i + 0.5) / quantas;
                a.Append("-noaccurate_seek -ss ").Append(Num(t)).Append(" -i ").Append(Ffmpeg.Aspas(arquivo)).Append(' ');
                fil.Append('[').Append(i).Append(":v:0]trim=end_frame=1,scale=-2:").Append(altura).Append(",setsar=1,setpts=PTS-STARTPTS[m").Append(i).Append("];");
            }
            for (int i = 0; i < quantas; i++) fil.Append("[m").Append(i).Append(']');
            fil.Append("hstack=inputs=").Append(quantas).Append("[faixa]");
            a.Append("-filter_complex \"").Append(fil).Append("\" -map \"[faixa]\" -frames:v 1 ").Append(Ffmpeg.Aspas(png));
            string saida;
            if (Ffmpeg.Rodar(a.ToString(), null, 60000, out saida) != 0 || !File.Exists(png))
            {
                App.Log("Erro nas miniaturas do clipe: " + Ffmpeg.Resumo(saida));
                return null;
            }
            using (Bitmap b = new Bitmap(png)) return new Bitmap(b);
        }
        catch (Exception ex) { App.Log("Erro nas miniaturas do clipe: " + ex.Message); return null; }
        finally { try { File.Delete(png); } catch { } }
    }

    public static string Tempo(double s)
    {
        if (s < 0) s = 0;
        int m = (int)(s / 60);
        double r = s - m * 60;
        return m + ":" + r.ToString("00.0", CultureInfo.InvariantCulture).Replace('.', ',');
    }
}

// Linha do tempo: miniaturas, o trecho escolhido entre duas alcas e o cursor
class LinhaDoTempo : Control
{
    public CorteClipe.Info Info;
    public Bitmap Faixa;
    public double Duracao = 1, Inicio, Fim = 1, Posicao;
    public event Action Mudou;            // inicio, fim ou trechos removidos
    public event Action<double> Buscou;   // clicou ou arrastou o cursor
    public const double Minimo = 0.5;     // trecho mais curto

    // TRECHOS REMOVIDOS (v2.1, 27/11/2026): pedacos do meio que saem do video,
    // em ordem e sem sobreposicao. MarcaRemocao = inicio de uma remocao que
    // ainda espera o fim (NaN = nenhuma).
    public readonly List<double[]> Removidos = new List<double[]>();
    public double MarcaRemocao = double.NaN;
    readonly List<double[]> ordemRemocoes = new List<double[]>();   // para o desfazer
    public const double MinimoRemovido = 0.05;

    int arrastando;   // 0 nada, 1 inicio, 2 fim, 3 cursor
    const int Margem = 14;

    public LinhaDoTempo()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Height = 84;
        BackColor = Tema.Fundo;
        Cursor = Cursors.Hand;
    }

    Rectangle Trilho { get { return new Rectangle(Margem, 14, Width - Margem * 2, Height - 22); } }
    int X(double t) { Rectangle r = Trilho; return r.X + (int)Math.Round(r.Width * Math.Max(0, Math.Min(1, t / Duracao))); }
    double T(int x) { Rectangle r = Trilho; return Math.Max(0, Math.Min(Duracao, (x - r.X) * Duracao / Math.Max(1, r.Width))); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle r = Trilho;
        g.FillRectangle(Tema.Pincel(Tema.Campo), r);
        if (Faixa != null)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.DrawImage(Faixa, r);
        }
        // Fora do trecho fica escuro
        int xi = X(Inicio), xf = X(Fim);
        using (SolidBrush escuro = new SolidBrush(Color.FromArgb(175, 10, 10, 14)))
        {
            if (xi > r.X) g.FillRectangle(escuro, r.X, r.Y, xi - r.X, r.Height);
            if (xf < r.Right) g.FillRectangle(escuro, xf, r.Y, r.Right - xf, r.Height);
        }
        using (Pen borda = new Pen(Tema.Destaque, 3))
        {
            g.DrawLine(borda, xi, r.Y + 1, xf, r.Y + 1);
            g.DrawLine(borda, xi, r.Bottom - 2, xf, r.Bottom - 2);
        }
        // Trechos removidos: vermelho riscado, com um X no meio
        using (SolidBrush verm = new SolidBrush(Color.FromArgb(170, 150, 20, 30)))
        using (HatchBrush risco = new HatchBrush(HatchStyle.WideDownwardDiagonal, Color.FromArgb(120, 255, 90, 90), Color.Transparent))
        using (Pen bordaR = new Pen(Color.FromArgb(235, 255, 70, 70), 2))
        using (Font fx = new Font("Segoe UI", 11f, FontStyle.Bold))
        {
            foreach (double[] rm in Removidos)
            {
                int a = X(rm[0]), b = Math.Max(X(rm[1]), X(rm[0]) + 2);
                Rectangle q = new Rectangle(a, r.Y, b - a, r.Height);
                g.FillRectangle(verm, q);
                g.FillRectangle(risco, q);
                g.DrawRectangle(bordaR, q);
                if (q.Width >= 18)
                    TextRenderer.DrawText(g, "✕", fx, q, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            // remocao comecada, esperando o fim
            if (!double.IsNaN(MarcaRemocao))
            {
                int xm = X(MarcaRemocao);
                g.DrawLine(bordaR, xm, r.Y - 4, xm, r.Bottom + 4);
                int xp2 = X(Posicao);
                if (xp2 != xm)
                    using (SolidBrush prev = new SolidBrush(Color.FromArgb(90, 255, 60, 60)))
                        g.FillRectangle(prev, Math.Min(xm, xp2), r.Y, Math.Abs(xp2 - xm), r.Height);
            }
        }

        Alca(g, xi, r, true);
        Alca(g, xf, r, false);

        // Cursor
        int xp = X(Posicao);
        g.FillRectangle(Brushes.White, xp - 1, r.Y - 6, 2, r.Height + 10);
        g.FillPolygon(Brushes.White, new[] { new Point(xp - 6, r.Y - 12), new Point(xp + 6, r.Y - 12), new Point(xp, r.Y - 5) });
    }

    static void Alca(Graphics g, int x, Rectangle r, bool esquerda)
    {
        Rectangle a = new Rectangle(esquerda ? x - 12 : x, r.Y, 12, r.Height);
        using (GraphicsPath p = Tema.Arredondado(a, 4)) g.FillPath(Tema.Pincel(Tema.Destaque), p);
        int cx = a.X + 6, cy = r.Y + r.Height / 2;
        using (Pen p = new Pen(Color.FromArgb(220, 255, 255, 255), 1.5f))
        {
            g.DrawLine(p, cx - 2, cy - 7, cx - 2, cy + 7);
            g.DrawLine(p, cx + 2, cy - 7, cx + 2, cy + 7);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        // botao direito num trecho removido = devolve o trecho ao video
        if (e.Button == MouseButtons.Right) { RestaurarEm(T(e.X)); return; }
        if (e.Button != MouseButtons.Left) return;
        int xi = X(Inicio), xf = X(Fim);
        if (e.X >= xi - 16 && e.X <= xi + 4) arrastando = 1;
        else if (e.X >= xf - 4 && e.X <= xf + 16) arrastando = 2;
        else { arrastando = 3; Buscar(e.X); }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (arrastando == 0)
        {
            int xi = X(Inicio), xf = X(Fim);
            Cursor = (e.X >= xi - 16 && e.X <= xi + 4) || (e.X >= xf - 4 && e.X <= xf + 16) ? Cursors.SizeWE : Cursors.Hand;
            return;
        }
        double t = T(e.X);
        if (arrastando == 1) DefinirInicio(t);
        else if (arrastando == 2) DefinirFim(t);
        else Buscar(e.X);
    }

    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); arrastando = 0; }

    void Buscar(int x)
    {
        Posicao = T(x);
        Invalidate();
        if (Buscou != null) Buscou(Posicao);
    }

    // O inicio encaixa no quadro-chave mais perto (o corte e sem recodificar)
    public void DefinirInicio(double t)
    {
        double c = CorteClipe.ChaveMaisPerto(Info, Math.Max(0, Math.Min(t, Fim - Minimo)));
        if (c > Fim - Minimo) c = Math.Max(0, Fim - Minimo);
        if (c == Inicio) return;
        Inicio = c;
        Invalidate();
        if (Mudou != null) Mudou();
    }

    public void DefinirFim(double t)
    {
        double f = Math.Max(Inicio + Minimo, Math.Min(Duracao, t));
        if (f == Fim) return;
        Fim = f;
        Invalidate();
        if (Mudou != null) Mudou();
    }

    // Primeira vez marca o inicio da remocao; a segunda marca o fim e tira o
    // pedaco. Devolve true quando um trecho entrou na lista.
    public bool MarcarRemocao(double t)
    {
        t = Math.Max(0, Math.Min(Duracao, t));
        if (double.IsNaN(MarcaRemocao)) { MarcaRemocao = t; Invalidate(); if (Mudou != null) Mudou(); return false; }
        double a = Math.Min(MarcaRemocao, t), b = Math.Max(MarcaRemocao, t);
        MarcaRemocao = double.NaN;
        bool entrou = Remover(a, b);
        Invalidate();
        if (Mudou != null) Mudou();
        return entrou;
    }

    public void CancelarMarca()
    {
        if (double.IsNaN(MarcaRemocao)) return;
        MarcaRemocao = double.NaN;
        Invalidate();
        if (Mudou != null) Mudou();
    }

    // Junta com trechos que encostam ou se cruzam
    public bool Remover(double a, double b)
    {
        a = Math.Max(0, a); b = Math.Min(Duracao, b);
        if (b - a < MinimoRemovido) return false;
        for (int i = Removidos.Count - 1; i >= 0; i--)
        {
            double[] r = Removidos[i];
            if (r[1] < a || r[0] > b) continue;
            a = Math.Min(a, r[0]); b = Math.Max(b, r[1]);
            Removidos.RemoveAt(i);
            ordemRemocoes.Remove(r);
        }
        double[] novo = { a, b };
        Removidos.Add(novo);
        Removidos.Sort((x, y) => x[0].CompareTo(y[0]));
        ordemRemocoes.Add(novo);
        return true;
    }

    public bool DesfazerRemocao()
    {
        if (!double.IsNaN(MarcaRemocao)) { CancelarMarca(); return true; }
        if (ordemRemocoes.Count == 0) return false;
        double[] r = ordemRemocoes[ordemRemocoes.Count - 1];
        ordemRemocoes.RemoveAt(ordemRemocoes.Count - 1);
        Removidos.Remove(r);
        Invalidate();
        if (Mudou != null) Mudou();
        return true;
    }

    public bool RestaurarEm(double t)
    {
        double[] r = RemovidoEm(t);
        if (r == null) return false;
        Removidos.Remove(r);
        ordemRemocoes.Remove(r);
        Invalidate();
        if (Mudou != null) Mudou();
        return true;
    }

    // Trecho removido que contem t (null = nenhum)
    public double[] RemovidoEm(double t)
    {
        foreach (double[] r in Removidos) if (t >= r[0] && t < r[1]) return r;
        return null;
    }

    // O que vai para o arquivo: [Inicio, Fim] menos os trechos removidos
    public List<double[]> Trechos()
    {
        List<double[]> ficam = new List<double[]>();
        double ini = Inicio;
        foreach (double[] r in Removidos)
        {
            if (r[1] <= ini || r[0] >= Fim) continue;
            if (r[0] > ini) ficam.Add(new[] { ini, Math.Min(r[0], Fim) });
            ini = Math.Max(ini, r[1]);
        }
        if (Fim > ini) ficam.Add(new[] { ini, Fim });
        ficam.RemoveAll(x => x[1] - x[0] < MinimoRemovido);
        return ficam;
    }

    public double DuracaoFinal()
    {
        double s = 0;
        foreach (double[] x in Trechos()) s += x[1] - x[0];
        return s;
    }
}

// A janela do editor. O video toca num MediaElement do WPF, que usa o
// Windows Media Player que ja vem no Windows. Tudo de WPF fica nesta classe:
// o WPF so e carregado quando o editor abre (o programa segue leve).
class EditorClipe : Form
{
    public static EditorClipe Atual;
    public string Arquivo { get { return arquivo; } }
    public LinhaDoTempo Linha { get { return linha; } }
    public bool Pronto { get { return carregado; } }
    public bool Salvando { get { return salvando; } }
    public string UltimoSalvo;   // para os testes

    readonly string arquivo;
    readonly System.Windows.Forms.Integration.ElementHost host;
    readonly System.Windows.Controls.MediaElement video;
    readonly LinhaDoTempo linha;
    readonly Label botaoPlay, tempo, trecho, rotuloVolume, botaoMudo, salvarNovo, substituir, aviso, botaoRemover, botaoDesfazer;
    readonly Deslizador volume;
    readonly ToolTip dicas = new ToolTip();
    readonly Timer relogio;
    readonly Icon icone;
    bool tocando, carregado, salvando, mudo;

    // area: onde abrir (o teste usa); sem ela, a tela onde esta o mouse
    public EditorClipe(string arquivo, Rectangle? area = null)
    {
        this.arquivo = arquivo;
        Atual = this;
        icone = Tema.CriarIcone();
        Icon = icone;
        Text = "Editar clipe - " + Path.GetFileName(arquivo);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        BackColor = Tema.Fundo;
        KeyPreview = true;
        Bounds = area ?? Screen.FromPoint(Cursor.Position).WorkingArea;

        // ---- Topo: nome e botoes ----
        // Os paineis ja nascem com a largura da janela: os botoes ancorados a
        // direita medem a distancia da borda a partir daqui
        int largura = ClientSize.Width;
        Panel topo = new Panel();
        topo.Dock = DockStyle.Top;
        topo.SetBounds(0, 0, largura, 48);
        topo.BackColor = Tema.Fundo;
        Label titulo = Rotulo(Path.GetFileName(arquivo), Tema.Titulo, Tema.Texto);
        titulo.SetBounds(16, 0, 700, 48);
        topo.Controls.Add(titulo);
        Label fechar = Botao("✕", 44, "Fechar (Esc)");
        fechar.Location = new Point(largura - 54, 7);
        fechar.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        fechar.Click += delegate { Close(); };
        topo.Controls.Add(fechar);
        Label player = Botao("Abrir no player", 130, "Assistir no player do Windows");
        player.Location = new Point(largura - 54 - 136, 7);
        player.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        player.Click += delegate { AbrirNoPlayer(); };
        topo.Controls.Add(player);

        // ---- Video ----
        host = new System.Windows.Forms.Integration.ElementHost();
        host.Dock = DockStyle.Fill;
        host.BackColor = Color.Black;
        video = new System.Windows.Controls.MediaElement();
        video.LoadedBehavior = System.Windows.Controls.MediaState.Manual;
        video.UnloadedBehavior = System.Windows.Controls.MediaState.Manual;
        video.ScrubbingEnabled = true;
        video.IsMuted = true;   // sem "bip" enquanto abre (toca um instante para carregar)
        video.MouseLeftButtonUp += delegate { Alternar(); };   // clicar no video toca ou pausa
        video.MediaOpened += delegate { Abriu(); };
        video.MediaEnded += delegate { if (tocando) Ir(linha.Inicio); };
        video.MediaFailed += delegate(object s, System.Windows.ExceptionRoutedEventArgs e)
        {
            App.Log("Erro ao abrir o clipe no editor: " + e.ErrorException.Message);
            Aviso.Mostrar("Não deu para abrir o vídeo aqui", "Abrindo no player do Windows", Tema.Perigo);
            AbrirNoPlayer();
        };
        host.Child = video;

        // ---- Base: linha do tempo, controles e salvar ----
        Panel baseP = new Panel();
        baseP.Dock = DockStyle.Bottom;
        baseP.SetBounds(0, 0, largura, 164);
        baseP.BackColor = Tema.Fundo;

        linha = new LinhaDoTempo();
        linha.SetBounds(10, 6, largura - 20, 84);
        linha.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        linha.Mudou += delegate { Atualizar(); };
        linha.Buscou += delegate(double t) { Ir(t); };
        baseP.Controls.Add(linha);

        int y = 100;
        botaoPlay = Botao("▶", 52, "Tocar ou pausar (Espaço)");
        botaoPlay.Font = new Font("Segoe UI Symbol", 13f);
        botaoPlay.Location = new Point(24, y);
        botaoPlay.Click += delegate { Alternar(); };
        baseP.Controls.Add(botaoPlay);

        tempo = Rotulo("0:00,0 / 0:00,0", Tema.Mono, Tema.Texto);
        tempo.SetBounds(86, y, 190, 34);
        baseP.Controls.Add(tempo);

        Label marcarIni = Botao("Início aqui", 96, "Começar o corte no cursor (I)");
        marcarIni.Location = new Point(280, y);
        marcarIni.Click += delegate { if (!salvando) linha.DefinirInicio(linha.Posicao); };
        baseP.Controls.Add(marcarIni);
        Label marcarFim = Botao("Fim aqui", 84, "Terminar o corte no cursor (O)");
        marcarFim.Location = new Point(380, y);
        marcarFim.Click += delegate { if (!salvando) linha.DefinirFim(linha.Posicao); };
        baseP.Controls.Add(marcarFim);

        // Remover um pedaco do meio: 1o clique marca o comeco, o 2o o fim
        botaoRemover = Botao("Remover trecho", 130, "Tirar um pedaço do meio: marque o começo e depois o fim (R)");
        botaoRemover.Location = new Point(470, y);
        botaoRemover.Click += delegate { MarcarRemocao(); };
        baseP.Controls.Add(botaoRemover);
        botaoDesfazer = Botao("Desfazer", 80, "Devolver o último trecho removido (Ctrl + Z)");
        botaoDesfazer.Location = new Point(604, y);
        botaoDesfazer.Click += delegate { if (!salvando) linha.DesfazerRemocao(); };
        baseP.Controls.Add(botaoDesfazer);

        // Tela estreita (monitor em pe): o trecho e o som descem para uma segunda linha
        bool estreito = largura < 1700;
        int y2 = estreito ? y + 42 : y, sx = estreito ? 370 : 1040;
        if (estreito) baseP.Height = 206;

        trecho = Rotulo("", Tema.Normal, Tema.Suave);
        trecho.SetBounds(estreito ? 24 : 692, y2, 330, 34);
        baseP.Controls.Add(trecho);

        Label som = Rotulo("Som", Tema.Negrito, Tema.Texto);
        som.SetBounds(sx, y2, 40, 34);
        baseP.Controls.Add(som);
        volume = new Deslizador();
        volume.Minimo = 0; volume.Maximo = 200; volume.Valor = 100;
        volume.BackColor = Tema.Fundo;
        volume.SetBounds(sx + 40, y2 + 2, 170, 30);
        volume.Mexeu += delegate { mudo = false; Atualizar(); };
        baseP.Controls.Add(volume);
        rotuloVolume = Rotulo("100%", Tema.Normal, Tema.Texto);
        rotuloVolume.SetBounds(sx + 212, y2, 52, 34);
        rotuloVolume.Cursor = Cursors.Hand;
        rotuloVolume.Click += delegate { volume.Valor = 100; mudo = false; Atualizar(); };
        dicas.SetToolTip(rotuloVolume, "Clique para voltar a 100%");
        baseP.Controls.Add(rotuloVolume);
        botaoMudo = Botao("Mudo", 64, "Tirar o som do clipe (M)");
        botaoMudo.Location = new Point(sx + 268, y2);
        botaoMudo.Click += delegate { if (!salvando) { mudo = !mudo; Atualizar(); } };
        baseP.Controls.Add(botaoMudo);

        salvarNovo = Botao("Salvar como novo", 150, "Salva o trecho num arquivo novo, ao lado do original (Ctrl + S)");
        salvarNovo.BackColor = Tema.Destaque;
        salvarNovo.Font = Tema.Negrito;
        salvarNovo.Location = new Point(largura - 24 - 150, y);
        salvarNovo.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        salvarNovo.MouseEnter += delegate { salvarNovo.BackColor = ControlPaint.Light(Tema.Destaque, 0.15f); };
        salvarNovo.MouseLeave += delegate { salvarNovo.BackColor = Tema.Destaque; };
        salvarNovo.Click += delegate { Salvar(false); };
        baseP.Controls.Add(salvarNovo);
        substituir = Botao("Substituir original", 150, "Troca o original pelo corte (o original vai para a Lixeira)");
        substituir.Location = new Point(largura - 24 - 150 - 156, y);
        substituir.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        substituir.Click += delegate { Salvar(true); };
        baseP.Controls.Add(substituir);

        aviso = Rotulo("Espaço toca  •  I e O marcam início e fim  •  R remove um trecho do meio (botão direito no vermelho devolve)  •  ← → andam um quadro (Shift: 1 s)",
                       Tema.Pequena, Tema.Suave);
        aviso.SetBounds(24, y2 + 40, largura - 48, 20);
        aviso.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        baseP.Controls.Add(aviso);

        Controls.Add(host);
        Controls.Add(baseP);
        Controls.Add(topo);

        relogio = new Timer();
        relogio.Interval = 33;
        relogio.Tick += delegate { Andou(); };

        Atualizar();
        video.Source = new Uri(arquivo);
        video.Play();   // abre o arquivo; pausa assim que abrir
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
#if TESTE
        if (SemFoco) return;   // o teste tira foto da janela
#endif
        Capturas.Esconder(Handle);   // o editor nao sai nos clipes
    }

    Label Rotulo(string texto, Font fonte, Color cor)
    {
        Label l = new Label();
        l.Text = texto; l.Font = fonte; l.ForeColor = cor; l.BackColor = Color.Transparent;
        l.UseMnemonic = false; l.TextAlign = ContentAlignment.MiddleLeft; l.AutoEllipsis = true;
        return l;
    }

    Label Botao(string texto, int largura, string dica)
    {
        Label l = Rotulo(texto, Tema.Normal, Tema.Texto);
        l.TextAlign = ContentAlignment.MiddleCenter;
        l.Size = new Size(largura, 34);
        l.BackColor = Tema.Campo;
        l.Cursor = Cursors.Hand;
        l.MouseEnter += delegate { if (l.BackColor == Tema.Campo) l.BackColor = Tema.CampoSob; };
        l.MouseLeave += delegate { if (l.BackColor == Tema.CampoSob) l.BackColor = Tema.Campo; };
        dicas.SetToolTip(l, dica);
        return l;
    }

    void Abriu()
    {
        video.Pause();
        video.IsMuted = false;
        tocando = false;
        CorteClipe.Info info = CorteClipe.Ler(arquivo);
        double dur = video.NaturalDuration.HasTimeSpan ? video.NaturalDuration.TimeSpan.TotalSeconds : (info != null ? info.Duracao : 0);
        if (dur <= 0 && info != null) dur = info.Duracao;
        linha.Info = info;
        linha.Duracao = Math.Max(0.1, dur);
        linha.Inicio = 0;
        linha.Fim = linha.Duracao;
        linha.Posicao = 0;
        Ir(0);
        carregado = true;
        Atualizar();
        // Miniaturas em fundo
        int quantas = Math.Max(4, Math.Min(24, linha.Width / 110));
        string arq = arquivo;
        double d = linha.Duracao;
        System.Threading.Thread t = new System.Threading.Thread(delegate()
        {
            Bitmap b = CorteClipe.Miniaturas(arq, d, quantas, 64);
            if (b == null) return;
            try { BeginInvoke((MethodInvoker)delegate { if (IsDisposed) { b.Dispose(); return; } linha.Faixa = b; linha.Invalidate(); }); }
            catch { b.Dispose(); }
        });
        t.IsBackground = true;
        t.Start();
    }

    double Posicao { get { return video.Position.TotalSeconds; } }

    void Ir(double t)
    {
        t = Math.Max(0, Math.Min(linha.Duracao, t));
        video.Position = TimeSpan.FromSeconds(t);
        linha.Posicao = t;
        linha.Invalidate();
        AtualizarTempo();
    }

    public void Alternar()
    {
        if (!carregado) return;
        if (tocando) { video.Pause(); tocando = false; relogio.Stop(); }
        else
        {
            if (linha.Posicao < linha.Inicio || linha.Posicao >= linha.Fim - 0.05) Ir(linha.Inicio);
            PularRemovido(linha.Posicao);
            video.Play();
            tocando = true;
            relogio.Start();
        }
        botaoPlay.Text = tocando ? "⏸" : "▶";
    }

    // Tocando: o cursor acompanha e o trecho repete
    void Andou()
    {
        if (!tocando) return;
        double p = Posicao;
        if (p >= linha.Fim) { Ir(linha.Inicio); return; }
        if (PularRemovido(p)) return;
        linha.Posicao = p;
        linha.Invalidate();
        AtualizarTempo();
    }

    // Tocando dentro de um trecho removido: pula para o fim dele (a previa
    // mostra o video como vai ficar). true = pulou.
    bool PularRemovido(double p)
    {
        double[] r = linha.RemovidoEm(p);
        if (r == null) return false;
        if (r[1] >= linha.Fim) { Ir(linha.Inicio); if (linha.RemovidoEm(linha.Inicio) != null) Ir(linha.RemovidoEm(linha.Inicio)[1]); return true; }
        Ir(r[1]);
        return true;
    }

    void MarcarRemocao()
    {
        if (!carregado || salvando) return;
        Pausar();
        linha.MarcarRemocao(linha.Posicao);
    }

    void AtualizarTempo()
    {
        tempo.Text = CorteClipe.Tempo(linha.Posicao) + " / " + CorteClipe.Tempo(linha.Duracao);
    }

    void Atualizar()
    {
        video.Volume = mudo ? 0 : Math.Min(1.0, volume.Valor / 100.0);
        rotuloVolume.Text = mudo ? "mudo" : volume.Valor + "%";
        botaoMudo.BackColor = mudo ? Tema.Selecao : Tema.Campo;
        int nRem = linha.Removidos.Count;
        trecho.Text = !carregado ? "Abrindo..."
            : salvando ? TextoSalvando()
            : !double.IsNaN(linha.MarcaRemocao) ? "Removendo a partir de " + CorteClipe.Tempo(linha.MarcaRemocao) + " — vá até o fim e aperte R"
            : nRem == 0
            ? "Trecho: " + CorteClipe.Tempo(linha.Inicio) + " até " + CorteClipe.Tempo(linha.Fim) + Tema.Ponto +
              (linha.Fim - linha.Inicio).ToString("0.0", CultureInfo.GetCultureInfo("pt-BR")) + " s"
            : "Fica com " + linha.DuracaoFinal().ToString("0.0", CultureInfo.GetCultureInfo("pt-BR")) + " s" + Tema.Ponto +
              nRem + (nRem == 1 ? " trecho removido" : " trechos removidos");
        botaoRemover.Text = double.IsNaN(linha.MarcaRemocao) ? "Remover trecho" : "Fim da remoção";
        botaoRemover.BackColor = double.IsNaN(linha.MarcaRemocao) ? Tema.Campo : Tema.Perigo;
        bool podeDesfazer = nRem > 0 || !double.IsNaN(linha.MarcaRemocao);
        botaoDesfazer.ForeColor = podeDesfazer ? Tema.Texto : Tema.Suave;
        bool mexeu = carregado && linha.Trechos().Count > 0 &&
                     (linha.Inicio > 0.01 || linha.Fim < linha.Duracao - 0.01 || mudo || volume.Valor != 100 || nRem > 0);
        salvarNovo.Enabled = substituir.Enabled = mexeu && !salvando;
        salvarNovo.ForeColor = substituir.ForeColor = mexeu && !salvando ? Tema.Texto : Tema.Suave;
        AtualizarTempo();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys k)
    {
        double quadro = linha.Info != null && linha.Info.Quadro > 0 ? linha.Info.Quadro : 1 / 60.0;
        if (salvando && k != Keys.Escape) return true;   // salvando: so o Esc (fechar/cancelar)
        switch (k)
        {
            case Keys.Escape:
                if (!double.IsNaN(linha.MarcaRemocao)) { linha.CancelarMarca(); return true; }
                Close(); return true;
            case Keys.R: MarcarRemocao(); return true;
            case Keys.Control | Keys.Z: linha.DesfazerRemocao(); return true;
            case Keys.Space: Alternar(); return true;
            case Keys.I: linha.DefinirInicio(linha.Posicao); return true;
            case Keys.O: linha.DefinirFim(linha.Posicao); return true;
            case Keys.M: mudo = !mudo; Atualizar(); return true;
            case Keys.Home: Ir(linha.Inicio); return true;
            case Keys.End: Ir(linha.Fim); return true;
            case Keys.Left: Pausar(); Ir(linha.Posicao - quadro); return true;
            case Keys.Right: Pausar(); Ir(linha.Posicao + quadro); return true;
            case Keys.Shift | Keys.Left: Ir(linha.Posicao - 1); return true;
            case Keys.Shift | Keys.Right: Ir(linha.Posicao + 1); return true;
            case Keys.Control | Keys.S: Salvar(false); return true;
        }
        return base.ProcessCmdKey(ref msg, k);
    }

    void Pausar()
    {
        if (!tocando) return;
        video.Pause(); tocando = false; relogio.Stop();
        botaoPlay.Text = "▶";
    }

    // SALVANDO (v2.2): com trecho removido, uma gravacao longa leva dezenas de
    // segundos. A tela mostra a porcentagem; fechar no meio pede uma segunda
    // vez e cancela (antes a janela fechava, as remocoes sumiam e a resposta
    // do salvamento derrubava o programa inteiro, em 27/11/2026). Cada
    // salvamento tem o seu arquivo temporario: dois nunca escrevem no mesmo.
    volatile bool cancelarSalvamento;
    bool fecharDepoisDeCancelar;
    DateTime pedidoParaFechar = DateTime.MinValue;
    double progressoSalvar = -1;   // 0..1; -1 = sem conta (corte rapido)
    bool emendando;

    public void Salvar(bool trocarOriginal)
    {
        if (!carregado || salvando) return;
        Pausar();
        List<double[]> trechos = linha.Trechos();
        if (trechos.Count == 0) return;
        salvando = true;
        cancelarSalvamento = false;
        fecharDepoisDeCancelar = false;
        emendando = trechos.Count > 1;
        progressoSalvar = emendando ? 0 : -1;
        linha.Enabled = false;
        Atualizar();
        string destino = trocarOriginal
            ? Path.Combine(Path.GetDirectoryName(arquivo), "." + Path.GetFileNameWithoutExtension(arquivo) + "-editando-" +
                           Guid.NewGuid().ToString("N").Substring(0, 8) + ".mp4")
            : CorteClipe.NomeNovo(arquivo);
        int vol = volume.Valor;
        bool semSom = mudo;
        System.Threading.Thread t = new System.Threading.Thread(delegate()
        {
            string erro;
            try
            {
                int ultimo = -1;
                erro = CorteClipe.ExportarTrechos(arquivo, destino, trechos, vol, semSom,
                    delegate(double p)
                    {
                        int pct = (int)(p * 100);
                        if (pct == ultimo) return;
                        ultimo = pct;
                        NaJanela(delegate { progressoSalvar = p; Atualizar(); });
                    },
                    delegate { return cancelarSalvamento; });
            }
            catch (Exception ex) { erro = ex.Message; App.Log("Erro ao salvar o corte: " + ex); }
            if (!NaJanela(delegate { Salvou(erro, destino, trocarOriginal); }))
            {
                // a janela sumiu (nao deveria): nada de arquivo temporario perdido
                if (trocarOriginal) try { if (File.Exists(destino)) File.Delete(destino); } catch { }
            }
        });
        t.IsBackground = true;
        t.Start();
    }

    // Roda na thread da janela. false = a janela ja foi fechada (nunca deixa
    // a excecao escapar: numa thread de fundo ela derruba o programa todo).
    bool NaJanela(MethodInvoker acao)
    {
        try
        {
            if (IsDisposed || !IsHandleCreated) return false;
            BeginInvoke(acao);
            return true;
        }
        catch { return false; }
    }

    string TextoSalvando()
    {
        if (cancelarSalvamento) return "Cancelando...";
        if (progressoSalvar < 0) return "Salvando...";
        return "Salvando " + (int)(progressoSalvar * 100) + "%" + (emendando ? " (emendando os trechos)" : "") + Tema.Ponto + "Esc 2x cancela";
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (salvando && (e.CloseReason == CloseReason.UserClosing || e.CloseReason == CloseReason.None))
        {
            e.Cancel = true;
            if ((DateTime.Now - pedidoParaFechar).TotalSeconds < 4)
            {
                cancelarSalvamento = true;
                fecharDepoisDeCancelar = true;
                Atualizar();
            }
            else
            {
                pedidoParaFechar = DateTime.Now;
                Aviso.Mostrar("Ainda salvando o vídeo", "Feche de novo em até 4 s para cancelar o salvamento", Tema.Perigo);
            }
            return;
        }
        if (salvando) cancelarSalvamento = true;   // o programa esta saindo
        base.OnFormClosing(e);
    }

    void Salvou(string erro, string destino, bool trocarOriginal)
    {
        salvando = false;
        linha.Enabled = true;
        progressoSalvar = -1;
        if (erro == "cancelado")
        {
            if (fecharDepoisDeCancelar) { Close(); return; }
            Aviso.Mostrar("Salvamento cancelado", "As marcações continuam no editor", Tema.Perigo);
            Atualizar();
            return;
        }
        if (erro != null)
        {
            Aviso.Mostrar("Não deu para salvar o corte", erro + " — as marcações continuam no editor", Tema.Perigo);
            Atualizar();
            return;
        }
        if (trocarOriginal)
        {
            // O player segura o arquivo: solta e espera ficar livre (sem travar a janela)
            video.Stop();
            video.Close();
            video.Source = null;
            int tentativas = 0;
            Timer espera = new Timer();
            espera.Interval = 150;
            espera.Tick += delegate
            {
                tentativas++;
                bool livre = Livre(arquivo);
                if (!livre && tentativas < 30) return;
                espera.Stop();
                espera.Dispose();
                Concluir(Trocar(destino, livre), true);
            };
            espera.Start();
            return;
        }
        Concluir(destino, false);
    }

    static bool Livre(string arq)
    {
        try { using (new FileStream(arq, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return true; }
        catch { return false; }
    }

    // Original para a Lixeira (sem janela nenhuma: um dialogo tiraria o foco do
    // jogo) e o corte no lugar dele. Se nao der, o corte fica como arquivo novo.
    string Trocar(string temporario, bool livre)
    {
        string original = arquivo;
        if (livre && Lixeira.Mandar(original))
        {
            string final = Path.ChangeExtension(original, ".mp4");
            if (File.Exists(final)) final = CorteClipe.NomeNovo(original);
            try { File.Move(temporario, final); return final; }
            catch (Exception ex) { App.Log("Erro ao pôr o corte no lugar: " + ex.Message); }
        }
        else App.Log("Não deu para mandar o original para a Lixeira (" + (livre ? "a Lixeira recusou" : "arquivo em uso") + ")");
        string novo = CorteClipe.NomeNovo(original);
        try { File.Move(temporario, novo); } catch { novo = temporario; }
        Aviso.Mostrar("Não deu para trocar o original", "O corte foi salvo como " + Path.GetFileName(novo), Tema.Perigo);
        return novo;
    }

    void Concluir(string final, bool trocarOriginal)
    {
        UltimoSalvo = final;
        long tam = 0;
        try { tam = new FileInfo(final).Length; } catch { }
        if (Config.SomAoCapturar) Som.Tocar();
        Aviso.Mostrar(trocarOriginal ? "Clipe substituído" : "Corte salvo",
                      linha.DuracaoFinal().ToString("0.0", CultureInfo.GetCultureInfo("pt-BR")) + " s" + Tema.Ponto +
                      Replay.Tamanho(tam) + Tema.Ponto + Path.GetFileName(final), Tema.Sucesso);
        voltarParaGaleria = true;
        Close();
    }

    bool voltarParaGaleria;

#if TESTE
    public bool SemFoco;   // o teste abre o editor fora da tela, sem tirar o foco de quem esta usando o PC
    protected override bool ShowWithoutActivation { get { return SemFoco; } }
    public void Mudo(bool m) { mudo = m; Atualizar(); }
    public void Volume(int v) { volume.Valor = v; Atualizar(); }
    public bool TocandoAgora { get { return tocando; } }

    // Foto da janela fora da tela: os controles e, no lugar do video, o quadro atual
    public Bitmap Foto()
    {
        Bitmap b = new Bitmap(Width, Height);
        DrawToBitmap(b, new Rectangle(0, 0, Width, Height));
        int w = host.Width, h = host.Height;
        var r = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        video.Measure(new System.Windows.Size(w, h));
        video.Arrange(new System.Windows.Rect(0, 0, w, h));
        r.Render(video);
        byte[] px = new byte[w * h * 4];
        r.CopyPixels(px, w * 4, 0);
        using (Bitmap v = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
        {
            BitmapData d = v.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            Marshal.Copy(px, 0, d.Scan0, px.Length);
            v.UnlockBits(d);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.FillRectangle(Brushes.Black, host.Left, host.Top, w, h);
                g.DrawImage(v, host.Left, host.Top);
            }
        }
        return b;
    }
#endif

    void AbrirNoPlayer()
    {
        try
        {
            ProcessStartInfo i = new ProcessStartInfo(arquivo);
            i.UseShellExecute = true;
            Process.Start(i);
        }
        catch (Exception ex) { App.Log("Erro ao abrir no player: " + ex.Message); }
        Close();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        relogio.Stop();
        try { video.Stop(); video.Close(); video.Source = null; } catch { }
        if (Atual == this) Atual = null;
        base.OnFormClosed(e);
        if (voltarParaGaleria) App.AbrirGaleria();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            relogio.Dispose();
            dicas.Dispose();
            icone.Dispose();
            if (linha.Faixa != null) { linha.Faixa.Dispose(); linha.Faixa = null; }
        }
    }

    // Abre o editor; se o WPF ou o player faltarem, cai no player do Windows
    public static void Abrir(string arquivo)
    {
        try
        {
            if (Atual != null) Atual.Close();
            EditorClipe e = new EditorClipe(arquivo);
            e.Show();
            e.Activate();
            Nativo.SetForegroundWindow(e.Handle);
        }
        catch (Exception ex)
        {
            App.Log("Erro ao abrir o editor de clipe: " + ex);
            try { ProcessStartInfo i = new ProcessStartInfo(arquivo); i.UseShellExecute = true; Process.Start(i); } catch { }
        }
    }
}

// Manda para a Lixeira sem mostrar janela nenhuma (nem de erro, nem de confirmacao)
static class Lixeira
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]   // o programa e 32 bits: o Windows usa pack 1
    struct Operacao
    {
        public IntPtr Janela;
        public uint Funcao;
        public string De, Para;
        public ushort Opcoes;
        public int Cancelada;
        public IntPtr Nomes;
        public string Titulo;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref Operacao op);

    public static bool Mandar(string arquivo)
    {
        try
        {
            Operacao op = new Operacao();
            op.Funcao = 3;                         // FO_DELETE
            op.De = Path.GetFullPath(arquivo) + "\0\0";
            op.Opcoes = 0x0040 | 0x0010 | 0x0004 | 0x0400;   // desfazivel (Lixeira), sem confirmar, silencioso, sem janela de erro
            int r = SHFileOperation(ref op);
            return r == 0 && op.Cancelada == 0 && !File.Exists(arquivo);
        }
        catch (Exception ex) { App.Log("Erro ao mandar para a Lixeira: " + ex.Message); return false; }
    }
}

// ---------------------------------------------------------------------
// DESENHAR NA TELA (v2.3, 01/12/2026): para tutoriais gravados
// ---------------------------------------------------------------------
// Uma janela transparente por cima do monitor onde esta o mouse. O desenho
// SAI nas gravacoes e clipes (a janela nao e escondida da captura); a barra
// de ferramentas NAO sai (WDA_EXCLUDEFROMCAPTURE, como o indicador REC).
//
// Dois modos, trocados pelo atalho (Ctrl + Alt + D):
//   desenhar = o mouse risca; teclas trocam ferramenta e cor
//   usar o PC = o desenho fica na tela e o clique atravessa para o programa
// Esc (desenhando) ou o X da barra fecham e apagam tudo.
//
// A imagem e uma DIB de 32 bits com alpha, entregue ao Windows por
// UpdateLayeredWindow: traco suave nas bordas e marca-texto translucido. Pixel
// com alpha 0 deixa o clique passar, entao desenhando o fundo vai com alpha 1
// (invisivel a olho) para a janela receber o mouse.
class Desenho : Form
{
    public static Desenho Atual;

    public enum Ferramenta { Caneta, MarcaTexto, Seta, Retangulo, Circulo }
    public static readonly Color[] Cores =
    {
        Color.FromArgb(239, 51, 51),    // vermelho
        Color.FromArgb(255, 210, 0),    // amarelo
        Color.FromArgb(38, 199, 92),    // verde
        Color.FromArgb(40, 140, 255),   // azul
        Color.White,
        Color.FromArgb(20, 20, 24)      // preto
    };
    public static readonly string[] NomesCores = { "Vermelho", "Amarelo", "Verde", "Azul", "Branco", "Preto" };

    public class Traco
    {
        public Ferramenta F;
        public Color Cor;
        public float Largura;
        public bool Reto;   // Shift na caneta: linha reta
        public List<PointF> Pontos = new List<PointF>();
    }

    readonly List<Traco> tracos = new List<Traco>();
    Traco atual;
    readonly int largura, altura;
    Bitmap feito;                      // tracos prontos (com o fundo do modo)
    Bitmap tela;                       // o que vai para o Windows (feito + traco em andamento), em cima da DIB
    IntPtr dib, dibAntiga, dcMem, bits;
    readonly Timer relogio;
    bool sujo;
    BarraDesenho barra;

    public bool Desenhando { get; private set; }
    public Ferramenta FerramentaAtual = Ferramenta.Caneta;
    public int IndiceCor;
    public float Espessura = 5;
    public int QuantosTracos { get { return tracos.Count; } }
    public Bitmap Imagem { get { return tela; } }   // para os testes

    // area: onde abrir (o teste usa); sem ela, o monitor onde esta o mouse
    public Desenho(Rectangle area)
    {
        Text = "Desenho na tela";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        KeyPreview = true;
        Cursor = Cursors.Cross;
        Bounds = area;
        largura = Math.Max(1, area.Width);
        altura = Math.Max(1, area.Height);
        Desenhando = true;

        CriarDib();
        feito = new Bitmap(largura, altura, PixelFormat.Format32bppPArgb);
        Refazer();

        relogio = new Timer();
        relogio.Interval = 15;
        relogio.Tick += delegate { if (sujo) { sujo = false; Montar(); } };
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams p = base.CreateParams;
            p.ExStyle |= 0x80000 | 0x80 | 0x8;   // WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST
            return p;
        }
    }

    // ---- Abrir, alternar e fechar (pelo atalho ou pelo menu) ----
    public static void Alternar()
    {
        if (Atual == null) { Abrir(); return; }
        Atual.DefinirModo(!Atual.Desenhando);
    }

    public static void Abrir(Rectangle? area = null)
    {
        if (Atual != null) return;
        IntPtr dpiAntigo = IntPtr.Zero;
        try { dpiAntigo = Nativo.SetThreadDpiAwarenessContext(new IntPtr(-4)); } catch { }
        try
        {
            // em pixels reais: com zoom de tela (125%...) o desenho nao fica deslocado
            Rectangle a = area ?? Screen.FromPoint(Cursor.Position).Bounds;
            Desenho d = new Desenho(a);
            Atual = d;
            d.Show();
            d.barra = new BarraDesenho(d);
            d.barra.Show(d);
            d.barra.Posicionar();
        }
        catch (Exception ex)
        {
            App.Log("Erro ao abrir o desenho na tela: " + ex);
            if (Atual != null) { try { Atual.Close(); } catch { } Atual = null; }
            return;
        }
        finally
        {
            if (dpiAntigo != IntPtr.Zero) try { Nativo.SetThreadDpiAwarenessContext(dpiAntigo); } catch { }
        }
        Atual.relogio.Start();
        Atual.Montar();
        Atual.Focar();
    }

#if TESTE
    public static bool SemFoco;   // o teste abre fora da tela sem tirar o foco de ninguem
    protected override bool ShowWithoutActivation { get { return SemFoco; } }
    public BarraDesenho Barra { get { return barra; } }
    public bool ClicaAtravessa { get { return (GetWindowLong(Handle, -20) & 0x20) != 0; } }
    public void MontarAgora() { Montar(); }
#endif

    void Focar()
    {
#if TESTE
        if (SemFoco) return;
#endif
        if (!Desenhando) return;
        Activate();
        Nativo.SetForegroundWindow(Handle);
    }

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);

    // Usar o PC: o clique atravessa (WS_EX_TRANSPARENT) e o fundo some de vez
    public void DefinirModo(bool desenhar)
    {
        if (desenhar == Desenhando) { Focar(); return; }
        Desenhando = desenhar;
        if (atual != null) Concluir();
        int ex = GetWindowLong(Handle, -20);
        SetWindowLong(Handle, -20, desenhar ? ex & ~0x20 : ex | 0x20);
        Refazer();
        Montar();
        if (barra != null) barra.Atualizar();
        Focar();
    }

    // ---- Ferramentas ----
    public void Escolher(Ferramenta f) { FerramentaAtual = f; if (barra != null) barra.Atualizar(); }
    public void EscolherCor(int i) { IndiceCor = Math.Max(0, Math.Min(Cores.Length - 1, i)); if (barra != null) barra.Atualizar(); }
    public void MudarEspessura(float delta) { Espessura = Math.Max(2, Math.Min(40, Espessura + delta)); if (barra != null) barra.Atualizar(); }

    public bool Desfazer()
    {
        if (atual != null) { atual = null; sujo = true; return true; }
        if (tracos.Count == 0) return false;
        tracos.RemoveAt(tracos.Count - 1);
        Refazer();
        sujo = true;
        return true;
    }

    public void Limpar()
    {
        tracos.Clear();
        atual = null;
        Refazer();
        sujo = true;
    }

    // ---- Mouse ----
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Desenhando) return;
        if (e.Button == MouseButtons.Right) { Desfazer(); return; }
        if (e.Button != MouseButtons.Left) return;
        Comecar(e.Location, (ModifierKeys & Keys.Shift) != 0);
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (atual != null) Continuar(e.Location, (ModifierKeys & Keys.Shift) != 0);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && atual != null) { Continuar(e.Location, (ModifierKeys & Keys.Shift) != 0); Concluir(); }
        Capture = false;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (Desenhando) MudarEspessura(e.Delta > 0 ? 1 : -1);
    }

    // Publicos para o teste riscar sem mouse
    public void Comecar(Point p, bool shift)
    {
        atual = new Traco { F = FerramentaAtual, Cor = Cores[IndiceCor], Largura = FerramentaAtual == Ferramenta.MarcaTexto ? Espessura * 4 : Espessura, Reto = shift };
        atual.Pontos.Add(p);
        sujo = true;
    }

    public void Continuar(Point p, bool shift)
    {
        if (atual == null) return;
        bool livre = (atual.F == Ferramenta.Caneta || atual.F == Ferramenta.MarcaTexto) && !shift;
        atual.Reto = shift;
        if (livre)
        {
            PointF u = atual.Pontos[atual.Pontos.Count - 1];
            if (Math.Abs(u.X - p.X) + Math.Abs(u.Y - p.Y) < 2) return;
            atual.Pontos.Add(p);
        }
        else
        {
            // reta, seta e formas: so o comeco e o ponto de agora
            if (atual.Pontos.Count < 2) atual.Pontos.Add(p);
            else atual.Pontos[atual.Pontos.Count - 1] = p;
            if (atual.Pontos.Count > 2) atual.Pontos.RemoveRange(1, atual.Pontos.Count - 2);
        }
        sujo = true;
    }

    public void Concluir()
    {
        if (atual == null) return;
        tracos.Add(atual);
        using (Graphics g = Graphics.FromImage(feito))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Riscar(g, atual);
        }
        atual = null;
        sujo = true;
    }

    // ---- Teclado (desenhando) ----
    protected override bool ProcessCmdKey(ref Message msg, Keys k)
    {
        switch (k)
        {
            case Keys.Escape: Close(); return true;
            case Keys.Control | Keys.Z: Desfazer(); return true;
            case Keys.Delete: case Keys.Back: Limpar(); return true;
            case Keys.Space: case Keys.Tab: DefinirModo(false); return true;
            case Keys.P: Escolher(Ferramenta.Caneta); return true;
            case Keys.M: Escolher(Ferramenta.MarcaTexto); return true;
            case Keys.A: Escolher(Ferramenta.Seta); return true;
            case Keys.R: Escolher(Ferramenta.Retangulo); return true;
            case Keys.C: Escolher(Ferramenta.Circulo); return true;
            case Keys.Oemplus: case Keys.Add: MudarEspessura(1); return true;
            case Keys.OemMinus: case Keys.Subtract: MudarEspessura(-1); return true;
        }
        if (k >= Keys.D1 && k <= Keys.D6) { EscolherCor(k - Keys.D1); return true; }
        if (k >= Keys.NumPad1 && k <= Keys.NumPad6) { EscolherCor(k - Keys.NumPad1); return true; }
        return base.ProcessCmdKey(ref msg, k);
    }

    // ---- Desenho ----
    public static void Riscar(Graphics g, Traco t)
    {
        if (t.Pontos.Count == 0) return;
        Color cor = t.F == Ferramenta.MarcaTexto ? Color.FromArgb(110, t.Cor) : t.Cor;
        using (Pen p = new Pen(cor, t.Largura))
        {
            p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
            PointF a = t.Pontos[0], b = t.Pontos[t.Pontos.Count - 1];
            switch (t.F)
            {
                case Ferramenta.Caneta:
                case Ferramenta.MarcaTexto:
                    if (t.Pontos.Count == 1 || (t.Reto && a == b))
                        using (SolidBrush s = new SolidBrush(cor)) g.FillEllipse(s, a.X - t.Largura / 2, a.Y - t.Largura / 2, t.Largura, t.Largura);
                    else if (t.Reto) g.DrawLine(p, a, b);
                    else g.DrawLines(p, t.Pontos.ToArray());   // um caminho so: o marca-texto nao escurece onde cruza
                    break;
                case Ferramenta.Seta:
                    if (a == b) break;
                    using (AdjustableArrowCap ponta = new AdjustableArrowCap(3.2f, 3.2f, true))
                    {
                        p.CustomEndCap = ponta;
                        g.DrawLine(p, a, b);
                    }
                    break;
                case Ferramenta.Retangulo:
                case Ferramenta.Circulo:
                    float x = Math.Min(a.X, b.X), y = Math.Min(a.Y, b.Y), w = Math.Abs(b.X - a.X), h = Math.Abs(b.Y - a.Y);
                    if (t.Reto) { float l = Math.Max(w, h); w = h = l; if (b.X < a.X) x = a.X - l; if (b.Y < a.Y) y = a.Y - l; }
                    if (w < 1 && h < 1) break;
                    p.LineJoin = t.F == Ferramenta.Retangulo ? LineJoin.Miter : LineJoin.Round;
                    if (t.F == Ferramenta.Retangulo) g.DrawRectangle(p, x, y, w, h);
                    else g.DrawEllipse(p, x, y, w, h);
                    break;
            }
        }
    }

    // Os tracos prontos de novo, com o fundo do modo atual
    void Refazer()
    {
        using (Graphics g = Graphics.FromImage(feito))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            using (SolidBrush fundo = new SolidBrush(Color.FromArgb(Desenhando ? 1 : 0, 0, 0, 0)))
                g.FillRectangle(fundo, 0, 0, largura, altura);
            g.CompositingMode = CompositingMode.SourceOver;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (Traco t in tracos) Riscar(g, t);
        }
    }

    void Montar()
    {
        if (tela == null) return;
        using (Graphics g = Graphics.FromImage(tela))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImageUnscaled(feito, 0, 0);
            if (atual != null)
            {
                g.CompositingMode = CompositingMode.SourceOver;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Riscar(g, atual);
            }
        }
        if (IsHandleCreated) Entregar();
    }

    // ---- Janela em camadas ----
    [StructLayout(LayoutKind.Sequential)] struct Ponto { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct Tamanho { public int Cx, Cy; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Mistura { public byte Op, Flags, Alpha, Formato; }
    [StructLayout(LayoutKind.Sequential)]
    struct CabecalhoBmp
    {
        public int Tamanho, Largura, Altura; public short Planos, Bits; public int Compressao, TamImagem, XPpm, YPpm, Usadas, Importantes;
    }
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dcDestino, ref Ponto pos, ref Tamanho tam, IntPtr dcOrigem, ref Ponto origem, int chave, ref Mistura mistura, int flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref CabecalhoBmp cab, uint uso, out IntPtr bits, IntPtr secao, uint desloc);

    // A imagem mora numa DIB (alpha pre-multiplicado, como o Windows quer); o
    // Bitmap do GDI+ escreve direto na mesma memoria, sem copia a cada quadro
    void CriarDib()
    {
        CabecalhoBmp c = new CabecalhoBmp();
        c.Tamanho = Marshal.SizeOf(typeof(CabecalhoBmp));
        c.Largura = largura; c.Altura = -altura;   // de cima para baixo
        c.Planos = 1; c.Bits = 32;
        IntPtr telaDc = GetDC(IntPtr.Zero);
        try
        {
            dcMem = CreateCompatibleDC(telaDc);
            dib = CreateDIBSection(telaDc, ref c, 0, out bits, IntPtr.Zero, 0);
            if (dib == IntPtr.Zero) throw new Exception("CreateDIBSection falhou");
            dibAntiga = SelectObject(dcMem, dib);
        }
        finally { ReleaseDC(IntPtr.Zero, telaDc); }
        tela = new Bitmap(largura, altura, largura * 4, PixelFormat.Format32bppPArgb, bits);
    }

    void Entregar()
    {
        IntPtr telaDc = GetDC(IntPtr.Zero);
        try
        {
            Ponto pos = new Ponto { X = Left, Y = Top }, zero = new Ponto();
            Tamanho tam = new Tamanho { Cx = largura, Cy = altura };
            Mistura m = new Mistura { Op = 0, Flags = 0, Alpha = 255, Formato = 1 };   // AC_SRC_ALPHA
            UpdateLayeredWindow(Handle, telaDc, ref pos, ref tam, dcMem, ref zero, 0, ref m, 2);   // ULW_ALPHA
        }
        finally { ReleaseDC(IntPtr.Zero, telaDc); }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Montar();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        relogio.Stop();
        if (barra != null) { try { barra.Close(); } catch { } barra = null; }
        if (Atual == this) Atual = null;
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        relogio.Dispose();
        if (tela != null) { tela.Dispose(); tela = null; }
        if (feito != null) { feito.Dispose(); feito = null; }
        if (dcMem != IntPtr.Zero) { SelectObject(dcMem, dibAntiga); DeleteDC(dcMem); dcMem = IntPtr.Zero; }
        if (dib != IntPtr.Zero) { DeleteObject(dib); dib = IntPtr.Zero; }
    }
}

// Barra de ferramentas do desenho: no topo do monitor, sem roubar o foco
// (WS_EX_NOACTIVATE) e sem sair na gravacao
class BarraDesenho : Form
{
    readonly Desenho d;
    readonly FlowLayoutPanel linha;
    readonly ToolTip dicas = new ToolTip();

    public BarraDesenho(Desenho dono)
    {
        d = dono;
        Text = "Ferramentas de desenho";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        BackColor = Tema.Fundo;
        Padding = new Padding(6);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        linha = new FlowLayoutPanel();
        linha.AutoSize = true;
        linha.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        linha.WrapContents = false;
        linha.BackColor = Tema.Fundo;
        Controls.Add(linha);
        Atualizar();
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams p = base.CreateParams;
            p.ExStyle |= 0x08000000 | 0x80 | 0x8;   // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST
            return p;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
#if !TESTE
        Capturas.Esconder(Handle);   // a barra nao sai no video; o desenho sai
#endif
    }

    public void Posicionar()
    {
        Location = new Point(d.Left + (d.Width - Width) / 2, d.Top + 12);
    }

    Label Botao(string texto, string dica, bool marcado, Action clique, int largura = 0)
    {
        Label l = new Label();
        l.Text = texto;
        l.Font = Tema.Normal;
        l.ForeColor = Tema.Texto;
        l.BackColor = marcado ? Tema.Destaque : Tema.Campo;
        l.TextAlign = ContentAlignment.MiddleCenter;
        l.AutoSize = largura == 0;
        if (largura > 0) l.Size = new Size(largura, 34);
        else { l.Padding = new Padding(10, 8, 10, 8); l.MinimumSize = new Size(34, 34); }
        l.Margin = new Padding(2);
        l.Cursor = Cursors.Hand;
        l.UseMnemonic = false;
        l.Click += delegate { clique(); };
        dicas.SetToolTip(l, dica);
        return l;
    }

    public void Atualizar()
    {
        linha.SuspendLayout();
        // copia antes: Dispose tira o controle da lista e o foreach pulava metade
        Control[] velhos = new Control[linha.Controls.Count];
        linha.Controls.CopyTo(velhos, 0);
        linha.Controls.Clear();
        foreach (Control c in velhos) c.Dispose();
        if (d.Desenhando)
        {
            linha.Controls.Add(Botao("✏ Caneta", "Caneta (P) — Shift faz linha reta", d.FerramentaAtual == Desenho.Ferramenta.Caneta, delegate { d.Escolher(Desenho.Ferramenta.Caneta); }));
            linha.Controls.Add(Botao("▌ Marca-texto", "Marca-texto translúcido (M)", d.FerramentaAtual == Desenho.Ferramenta.MarcaTexto, delegate { d.Escolher(Desenho.Ferramenta.MarcaTexto); }));
            linha.Controls.Add(Botao("➜ Seta", "Seta (A)", d.FerramentaAtual == Desenho.Ferramenta.Seta, delegate { d.Escolher(Desenho.Ferramenta.Seta); }));
            linha.Controls.Add(Botao("▭", "Retângulo (R) — Shift faz quadrado", d.FerramentaAtual == Desenho.Ferramenta.Retangulo, delegate { d.Escolher(Desenho.Ferramenta.Retangulo); }));
            linha.Controls.Add(Botao("◯", "Círculo (C) — Shift faz círculo perfeito", d.FerramentaAtual == Desenho.Ferramenta.Circulo, delegate { d.Escolher(Desenho.Ferramenta.Circulo); }));
            for (int i = 0; i < Desenho.Cores.Length; i++)
            {
                int indice = i;
                Label cor = Botao("", Desenho.NomesCores[i] + " (" + (i + 1) + ")", false, delegate { d.EscolherCor(indice); }, 30);
                cor.BackColor = Desenho.Cores[i];
                // borda clara: o preto sumia no fundo escuro da barra
                cor.Paint += delegate(object s, PaintEventArgs e)
                {
                    Label l = (Label)s;
                    using (Pen p = new Pen(Color.FromArgb(120, 255, 255, 255))) e.Graphics.DrawRectangle(p, 0, 0, l.Width - 1, l.Height - 1);
                };
                if (i == d.IndiceCor) { cor.Text = "●"; cor.ForeColor = i == 4 ? Color.Black : Color.White; }
                linha.Controls.Add(cor);
            }
            linha.Controls.Add(Botao("−", "Mais fino (rodinha ou −)", false, delegate { d.MudarEspessura(-1); }, 30));
            Label esp = Botao(((int)d.Espessura) + " px", "Espessura", false, delegate { }, 54);
            esp.Cursor = Cursors.Default;
            linha.Controls.Add(esp);
            linha.Controls.Add(Botao("+", "Mais grosso (rodinha ou +)", false, delegate { d.MudarEspessura(1); }, 30));
            linha.Controls.Add(Botao("↶", "Desfazer (Ctrl + Z ou botão direito)", false, delegate { d.Desfazer(); }, 34));
            linha.Controls.Add(Botao("Limpar", "Apagar tudo (Delete)", false, delegate { d.Limpar(); }));
            linha.Controls.Add(Botao("Usar o PC", "O desenho fica e o clique passa para os programas (Ctrl + Alt + D ou Espaço)", false, delegate { d.DefinirModo(false); }));
        }
        else
        {
            Label aviso = Botao("Desenho na tela", "", false, delegate { }, 0);
            aviso.BackColor = Tema.Fundo; aviso.ForeColor = Tema.Suave; aviso.Cursor = Cursors.Default;
            linha.Controls.Add(aviso);
            linha.Controls.Add(Botao("✏ Desenhar", "Voltar a desenhar (Ctrl + Alt + D)", true, delegate { d.DefinirModo(true); }));
            linha.Controls.Add(Botao("Limpar", "Apagar tudo", false, delegate { d.Limpar(); }));
        }
        linha.Controls.Add(Botao("✕", "Fechar e apagar (Esc)", false, delegate { d.Close(); }, 34));
        linha.ResumeLayout();
        if (IsHandleCreated) Posicionar();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) dicas.Dispose();
        base.Dispose(disposing);
    }
}

// ---------------------------------------------------------------------
// OTIMIZACAO (v2.4, 01/12/2026): limpeza, RAM, modo jogo, programas
// ---------------------------------------------------------------------
// Pedido do dono: uma aba como o menu do SnyX OS, "mais pratica e avancada",
// pensando no Free Fire no BlueStacks, que depende muito do processador.
//
// Regra de seguranca da limpeza (o "Limpar tudo" ja apagou o codigo uma vez):
// so apaga DENTRO de pastas conhecidas, nunca a pasta em si, nunca segue
// atalho de pasta (junction/symlink) e pula o que estiver em uso.
static class Otimizacao
{
    // ---- Limpeza ----
    public class Categoria
    {
        public string Nome, Dica, Filtro;
        public string[] Pastas = new string[0];
        public bool Admin, Lixeira, MarcadaPadrao = true;
        public long Bytes = -1;   // -1 = ainda medindo
        public int Arquivos;
    }

    public static List<Categoria> Categorias()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string comum = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        List<Categoria> l = new List<Categoria>();
        l.Add(new Categoria { Nome = "Arquivos temporários", Dica = "A pasta TEMP do seu usuário", Pastas = new[] { Path.GetTempPath() } });
        l.Add(new Categoria { Nome = "Cache de miniaturas", Dica = "O Explorer recria as miniaturas quando precisar", Pastas = new[] { Path.Combine(local, @"Microsoft\Windows\Explorer") }, Filtro = "thumbcache_*.db" });
        l.Add(new Categoria { Nome = "Relatórios de erro e despejos", Dica = "Arquivos que ficam depois de um programa travar", Pastas = new[] { Path.Combine(local, "CrashDumps"), Path.Combine(local, @"Microsoft\Windows\WER") } });
        l.Add(new Categoria { Nome = "Logs do BlueStacks", Dica = "Registros antigos do emulador", Pastas = new[] { Path.Combine(comum, @"BlueStacks_nxt\Logs"), Path.Combine(comum, @"BlueStacks\Logs") }, Filtro = "*.log;*.log.*;*.txt" });
        l.Add(new Categoria { Nome = "Cache de shaders da placa", Dica = "Libera espaço, mas o jogo recria: pode engasgar nos primeiros minutos. Só use se o jogo estiver com defeito gráfico", Pastas = new[] { Path.Combine(local, @"NVIDIA\DXCache"), Path.Combine(local, @"NVIDIA\GLCache"), Path.Combine(local, "D3DSCache"), Path.Combine(local, @"AMD\DxCache"), Path.Combine(local, @"AMD\DxcCache") }, MarcadaPadrao = false });
        l.Add(new Categoria { Nome = "Temporários do Windows", Dica = "Windows\\Temp e downloads antigos do Windows Update (pede administrador)", Pastas = new[] { Path.Combine(win, "Temp"), Path.Combine(win, @"SoftwareDistribution\Download") }, Admin = true });
        l.Add(new Categoria { Nome = "Cache do player de música", Dica = "Músicas já ouvidas (no máximo 400 MB). Apagar só faz baixar de novo quando tocar", Pastas = new[] { Musica.PastaCache }, MarcadaPadrao = false });
        // DESMARCADA de proposito: no PC do dono ela tinha 136 GB; esvaziar e
        // definitivo e nao pode sair de um "Limpar selecionados" distraido
        l.Add(new Categoria { Nome = "Lixeira", Dica = "Esvazia a Lixeira de todos os discos (não tem volta)", Lixeira = true, MarcadaPadrao = false });
        return l;
    }

    static bool PastaSegura(string p)
    {
        try
        {
            if (string.IsNullOrEmpty(p)) return false;
            string cheia = Path.GetFullPath(p).TrimEnd('\\');
            if (cheia.Length <= 3) return false;   // nunca a raiz de um disco
            return Directory.Exists(cheia) && (File.GetAttributes(cheia) & FileAttributes.ReparsePoint) == 0;
        }
        catch { return false; }
    }

    static bool Casa(string nome, string filtro)
    {
        if (string.IsNullOrEmpty(filtro)) return true;
        foreach (string f in filtro.Split(';'))
        {
            string padrao = "^" + System.Text.RegularExpressions.Regex.Escape(f).Replace("\\*", ".*").Replace("\\?", ".") + "$";
            if (System.Text.RegularExpressions.Regex.IsMatch(nome, padrao, System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return true;
        }
        return false;
    }

    // Percorre sem seguir atalhos de pasta. apagar=false so mede.
    static void Varrer(string pasta, string filtro, bool apagar, ref long bytes, ref int arquivos, int nivel)
    {
        if (nivel > 30) return;
        string[] arqs, subs;
        try { arqs = Directory.GetFiles(pasta); subs = Directory.GetDirectories(pasta); }
        catch { return; }
        foreach (string a in arqs)
        {
            try
            {
                if (!Casa(Path.GetFileName(a), filtro)) continue;
                FileInfo fi = new FileInfo(a);
                long t = fi.Length;
                if (apagar)
                {
                    if ((fi.Attributes & FileAttributes.ReadOnly) != 0) fi.Attributes &= ~FileAttributes.ReadOnly;
                    fi.Delete();
                }
                bytes += t; arquivos++;
            }
            catch { }   // em uso ou sem permissao: fica
        }
        foreach (string s in subs)
        {
            try
            {
                if ((File.GetAttributes(s) & FileAttributes.ReparsePoint) != 0) continue;
                Varrer(s, filtro, apagar, ref bytes, ref arquivos, nivel + 1);
                if (apagar && string.IsNullOrEmpty(filtro) && Directory.GetFileSystemEntries(s).Length == 0) Directory.Delete(s);
            }
            catch { }
        }
    }

    // SHQUERYRBINFO em 32 bits vem SEM folga depois do cbSize (o shellapi.h
    // usa pshpack1 fora do x64). Sem o Pack, o tamanho era lido 4 bytes
    // adiantado e a quantidade de itens virava a parte alta: a Lixeira do dono
    // (3,5 GB, 34 itens) apareceu como 136 GB = 34 x 4 GB (01/12/2026).
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct InfoLixeira { public int Tamanho; public long Bytes; public long Itens; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string raiz, ref InfoLixeira info);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr h, string raiz, uint flags);

    public static void Medir(Categoria c)
    {
        long b = 0; int n = 0;
        if (c.Lixeira)
        {
            InfoLixeira i = new InfoLixeira(); i.Tamanho = Marshal.SizeOf(typeof(InfoLixeira));
            if (SHQueryRecycleBin(null, ref i) == 0) { b = i.Bytes; n = (int)i.Itens; }
        }
        else foreach (string p in c.Pastas) if (PastaSegura(p)) Varrer(Path.GetFullPath(p), c.Filtro, false, ref b, ref n, 0);
        c.Bytes = b; c.Arquivos = n;
    }

    // Devolve quanto saiu de verdade (o que estava em uso fica)
    public static long Limpar(Categoria c)
    {
        long b = 0; int n = 0;
        if (c.Lixeira)
        {
            InfoLixeira i = new InfoLixeira(); i.Tamanho = Marshal.SizeOf(typeof(InfoLixeira));
            long antes = SHQueryRecycleBin(null, ref i) == 0 ? i.Bytes : 0;
            SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4);   // sem perguntar, sem progresso, sem som
            return antes;
        }
        foreach (string p in c.Pastas) if (PastaSegura(p)) Varrer(Path.GetFullPath(p), c.Filtro, true, ref b, ref n, 0);
        return b;
    }

    public static string Tamanho(long b)
    {
        if (b < 0) return "medindo...";
        if (b < 1024 * 1024) return (b / 1024) + " KB";
        if (b < 1024L * 1024 * 1024) return (b / (1024.0 * 1024)).ToString("0.0", CultureInfo.GetCultureInfo("pt-BR")) + " MB";
        return (b / (1024.0 * 1024 * 1024)).ToString("0.00", CultureInfo.GetCultureInfo("pt-BR")) + " GB";
    }

    // ---- Memoria ----
    [StructLayout(LayoutKind.Sequential)]
    class EstadoMemoria
    {
        public uint Tamanho = 64, Carga;
        public ulong TotalFisica, LivreFisica, TotalPagina, LivrePagina, TotalVirtual, LivreVirtual, LivreEstendida;
    }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] EstadoMemoria m);

    // carga 0..100, usado e total em bytes
    public static int Memoria(out ulong usado, out ulong total)
    {
        EstadoMemoria m = new EstadoMemoria();
        if (!GlobalMemoryStatusEx(m)) { usado = total = 0; return 0; }
        total = m.TotalFisica; usado = m.TotalFisica - m.LivreFisica;
        return (int)m.Carga;
    }

    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint acesso, bool herdar, int pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", EntryPoint = "K32EmptyWorkingSet")] static extern bool EmptyWorkingSet(IntPtr h);

    // Programas de jogo: nunca tem a memoria esvaziada (dar falta de pagina no
    // meio da partida e engasgo garantido) e ganham prioridade no modo jogo
    public static readonly string[] Jogos = { "HD-Player", "HD-Frontend", "Bluestacks", "BlueStacksAppplayerWeb", "dnplayer", "MEmu", "Nox", "FreeFire" };

    public static bool EhJogo(string nome)
    {
        foreach (string j in Jogos) if (string.Equals(j, nome, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    // Esvazia a memoria em uso dos outros programas (o Windows traz de volta o
    // que for preciso). Nao precisa de administrador. Devolve MB que sobraram.
    public static long LiberarRam()
    {
        ulong usadoAntes, total, usadoDepois;
        Memoria(out usadoAntes, out total);
        int eu = Process.GetCurrentProcess().Id;
        foreach (Process p in Process.GetProcesses())
        {
            try
            {
                if (p.Id == eu || p.Id <= 4 || EhJogo(p.ProcessName)) continue;
                IntPtr h = OpenProcess(0x0400 | 0x0100, false, p.Id);   // QUERY_INFORMATION | SET_QUOTA
                if (h == IntPtr.Zero) continue;
                EmptyWorkingSet(h);
                CloseHandle(h);
            }
            catch { }
            finally { p.Dispose(); }
        }
        Thread.Sleep(400);
        Memoria(out usadoDepois, out total);
        return usadoAntes > usadoDepois ? (long)((usadoAntes - usadoDepois) / (1024 * 1024)) : 0;
    }

    // ---- Precisa de administrador: roda o proprio programa elevado ----
    // O Windows pergunta (UAC). Codigo de saida = MB liberados, ou negativo.
    public static int ComoAdmin(string acao, params string[] extras)
    {
        try
        {
            StringBuilder a = new StringBuilder("--admin " + acao);
            foreach (string e in extras) a.Append(" \"").Append(e.Replace("\"", "")).Append('"');
            ProcessStartInfo i = new ProcessStartInfo(Application.ExecutablePath, a.ToString());
            i.UseShellExecute = true;
            i.Verb = "runas";
            i.WindowStyle = ProcessWindowStyle.Hidden;
            using (Process p = Process.Start(i))
            {
                if (!p.WaitForExit(120000)) return -2;
                return p.ExitCode;
            }
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            if (ex.NativeErrorCode == 1223) return -1223;   // a pessoa disse "Nao"
            App.Log("Erro ao pedir administrador (" + acao + "): " + ex.Message);
            return -1;
        }
        catch (Exception ex) { App.Log("Erro ao pedir administrador (" + acao + "): " + ex.Message); return -1; }
    }

    // Chamado pelo Main quando o programa abre com --admin (ja elevado)
    public static int ExecutarAdmin(string[] args)
    {
        string acao = args.Length > 1 ? args[1] : "";
        try
        {
            switch (acao)
            {
                case "cache-ram": return LimparCacheRam();
                case "limpar-sistema":
                    foreach (Categoria c in Categorias()) if (c.Admin) { long b = Limpar(c); return (int)(b / (1024 * 1024)); }
                    return 0;
                case "dns":
                    {
                        string s;
                        return RodarOculto("ipconfig", "/flushdns", out s) == 0 ? 0 : -1;
                    }
                case "inicio":   // inicio <chave HKLM> <nome> <0|1>
                    if (args.Length < 5) return -1;
                    Inicializacao.GravarAprovacao(Registry.LocalMachine, args[2], args[3], args[4] == "1");
                    return 0;
            }
        }
        catch (Exception ex) { App.Log("Erro na ação de administrador " + acao + ": " + ex.Message); }
        return -1;
    }

    public static int RodarOculto(string exe, string args, out string saida)
    {
        saida = "";
        try
        {
            ProcessStartInfo i = new ProcessStartInfo(exe, args);
            i.UseShellExecute = false; i.CreateNoWindow = true;
            i.RedirectStandardOutput = true; i.RedirectStandardError = true;
            using (Process p = Process.Start(i))
            {
                saida = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                p.WaitForExit(30000);
                return p.ExitCode;
            }
        }
        catch (Exception ex) { saida = ex.Message; return -1; }
    }

    // Cache da RAM (lista "standby"): o Windows guarda arquivos lidos na RAM
    // livre. Esvaziar exige o privilegio SeProfileSingleProcessPrivilege.
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct Privilegio { public int Quantos; public long Luid; public int Atributos; }
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr p, int acesso, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValue(string sistema, string nome, out long luid);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr token, bool tudo, ref Privilegio novo, int tam, IntPtr antigo, IntPtr tamAntigo);
    [DllImport("ntdll.dll")] static extern int NtSetSystemInformation(int classe, ref int info, int tam);

    static int LimparCacheRam()
    {
        IntPtr token;
        if (!OpenProcessToken(Process.GetCurrentProcess().Handle, 0x20 | 0x8, out token)) return -1;
        Privilegio p = new Privilegio { Quantos = 1, Atributos = 2 };
        LookupPrivilegeValue(null, "SeProfileSingleProcessPrivilege", out p.Luid);
        AdjustTokenPrivileges(token, false, ref p, 0, IntPtr.Zero, IntPtr.Zero);
        CloseHandle(token);
        ulong antes, total, depois;
        Memoria(out antes, out total);
        int cmd = 4;   // MemoryPurgeStandbyList
        int r = NtSetSystemInformation(80, ref cmd, 4);   // SystemMemoryListInformation
        if (r != 0) return -1;
        Thread.Sleep(300);
        Memoria(out depois, out total);
        // a lista standby conta como "disponivel": o ganho aparece no cache, nao no "usado"
        return 0;
    }

    // ---- Explorer ----
    public static void ReiniciarExplorer()
    {
        foreach (Process p in Process.GetProcessesByName("explorer"))
        {
            try { p.Kill(); p.WaitForExit(5000); } catch { }
            p.Dispose();
        }
        Thread.Sleep(800);
        // o Windows costuma reabrir sozinho; se nao reabriu, abre
        if (Process.GetProcessesByName("explorer").Length == 0)
            try { Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")); } catch { }
    }

    // ---- Xbox Game Bar (gravacao em segundo plano gasta CPU/GPU) ----
    public static bool GameDvrLigado()
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore"))
                return k == null || Convert.ToInt32(k.GetValue("GameDVR_Enabled", 1)) != 0;
        }
        catch { return true; }
    }

    public static void DefinirGameDvr(bool ligado)
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"System\GameConfigStore"))
                k.SetValue("GameDVR_Enabled", ligado ? 1 : 0, RegistryValueKind.DWord);
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\GameDVR"))
                k.SetValue("AppCaptureEnabled", ligado ? 1 : 0, RegistryValueKind.DWord);
        }
        catch (Exception ex) { App.Log("Erro ao mudar o Game DVR: " + ex.Message); }
    }

    // ---- Programas pesados ----
    public class Programa
    {
        public string Nome, Titulo;
        public int Quantos;
        public double Cpu;     // % do processador inteiro
        public long RamMb;
        public bool Protegido;
    }

    static readonly string[] Protegidos =
    {
        "System", "Idle", "Registry", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "svchost", "dwm",
        "explorer", "fontdrvhost", "sihost", "ctfmon", "audiodg", "Memory Compression", "spoolsv", "SearchHost",
        "StartMenuExperienceHost", "ShellExperienceHost", "TextInputHost", "RuntimeBroker", "conhost", "dllhost",
        "taskhostw", "WmiPrvSE", "MsMpEng", "NisSrv", "SecurityHealthService", "TrajadoTools", "ffmpeg",
        // Reabrem sozinhos (01/12/2026: o dono fechava e marcava ★, e voltavam
        // em segundos). SearchApp = pesquisa do Iniciar, o Windows reabre;
        // NVDisplay.Container/nvcontainer = servicos do driver da NVIDIA (o
        // painel da NVIDIA depende deles). Parados, ficam em 0% de CPU.
        "SearchApp", "SearchIndexer", "SearchProtocolHost", "SearchFilterHost", "NVDisplay.Container", "nvcontainer",
        "WUDFHost", "SgrmBroker", "smartscreen", "SecurityHealthSystray", "LockApp"
    };

    public static bool EhProtegido(string nome)
    {
        foreach (string p in Protegidos) if (string.Equals(p, nome, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    // Duas leituras com intervalo: o tempo de CPU gasto no meio vira %.
    // Agrupa por nome (o Chrome tem dezenas de processos).
    public static List<Programa> Pesados(int intervaloMs)
    {
        Dictionary<int, TimeSpan> cpu0 = new Dictionary<int, TimeSpan>();
        int sessao = Process.GetCurrentProcess().SessionId;
        foreach (Process p in Process.GetProcesses())
        {
            try { if (p.SessionId == sessao) cpu0[p.Id] = p.TotalProcessorTime; } catch { }
            p.Dispose();
        }
        Stopwatch sw = Stopwatch.StartNew();
        Thread.Sleep(intervaloMs);
        double ms = sw.Elapsed.TotalMilliseconds * Environment.ProcessorCount;
        Dictionary<string, Programa> grupos = new Dictionary<string, Programa>(StringComparer.OrdinalIgnoreCase);
        foreach (Process p in Process.GetProcesses())
        {
            try
            {
                if (p.SessionId != sessao) continue;
                TimeSpan antes;
                double uso = cpu0.TryGetValue(p.Id, out antes) ? (p.TotalProcessorTime - antes).TotalMilliseconds / ms * 100 : 0;
                Programa g;
                if (!grupos.TryGetValue(p.ProcessName, out g))
                {
                    g = new Programa { Nome = p.ProcessName, Protegido = EhProtegido(p.ProcessName) };
                    grupos[p.ProcessName] = g;
                }
                g.Quantos++;
                g.Cpu += Math.Max(0, uso);
                // memoria EM USO na RAM (como o Gerenciador de Tarefas), nao a
                // reservada: com a reservada, o Discord enxugado (45 MB de fato)
                // continuava aparecendo com 987 MB e parecia que nao funcionou
                g.RamMb += p.WorkingSet64 / (1024 * 1024);
                if (string.IsNullOrEmpty(g.Titulo)) { try { g.Titulo = p.MainWindowTitle; } catch { } }
            }
            catch { }
            finally { p.Dispose(); }
        }
        List<Programa> l = new List<Programa>(grupos.Values);
        l.Sort((a, b) => (b.Cpu * 40 + b.RamMb).CompareTo(a.Cpu * 40 + a.RamMb));
        return l;
    }

    // ---- Discord (v2.4.2, pedido do dono) ----
    // E Electron: varios processos que seguram memoria parada. Esvaziar a
    // memoria em uso devolve ao Windows o que ele nao esta usando; o que ele
    // precisar volta sozinho. Prioridade baixa no modo jogo: a voz continua,
    // so nao disputa o processador com o BlueStacks.
    public static readonly string[] Discords = { "Discord", "DiscordPTB", "DiscordCanary" };

    // MB em uso (memoria fisica) e quantos processos
    public static long MemoriaDiscord(out int processos)
    {
        long b = 0; processos = 0;
        foreach (string n in Discords)
            foreach (Process p in Process.GetProcessesByName(n))
            {
                try { b += p.WorkingSet64; processos++; } catch { }
                p.Dispose();
            }
        return b / (1024 * 1024);
    }

    // Devolve quantos MB saíram
    public static long EnxugarDiscord()
    {
        int n;
        long antes = MemoriaDiscord(out n);
        foreach (string nome in Discords)
            foreach (Process p in Process.GetProcessesByName(nome))
            {
                try
                {
                    IntPtr h = OpenProcess(0x0400 | 0x0100, false, p.Id);
                    if (h != IntPtr.Zero) { EmptyWorkingSet(h); CloseHandle(h); }
                }
                catch { }
                p.Dispose();
            }
        Thread.Sleep(200);
        long depois = MemoriaDiscord(out n);
        return Math.Max(0, antes - depois);
    }

    public static void PrioridadeDiscord(bool baixa)
    {
        foreach (string nome in Discords)
            foreach (Process p in Process.GetProcessesByName(nome))
            {
                try
                {
                    ProcessPriorityClass quer = baixa ? ProcessPriorityClass.BelowNormal : ProcessPriorityClass.Normal;
                    if (p.PriorityClass != quer) p.PriorityClass = quer;
                }
                catch { }
                p.Dispose();
            }
    }

    // Fecha todos os processos com esse nome. Devolve quantos fechou.
    public static int Fechar(string nome)
    {
        if (EhProtegido(nome)) return 0;
        int n = 0;
        foreach (Process p in Process.GetProcessesByName(nome))
        {
            try { p.Kill(); n++; } catch { }
            p.Dispose();
        }
        return n;
    }
}

// Programas que abrem com o Windows. Liga/desliga do mesmo jeito que o
// Gerenciador de Tarefas (chave StartupApproved): nada e apagado, so marcado.
static class Inicializacao
{
    public class Entrada
    {
        public string Nome, Comando, Origem;   // Origem: "HKCU", "HKLM", "HKLM32", "Pasta"
        public bool Ligado, PrecisaAdmin;
    }

    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Run32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    const string Aprovado = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    public static List<Entrada> Listar()
    {
        List<Entrada> l = new List<Entrada>();
        Ler(l, Registry.CurrentUser, Run, "Run", "HKCU", false);
        Ler(l, Registry.LocalMachine, Run, "Run", "HKLM", true);
        Ler(l, Registry.LocalMachine, Run32, "Run32", "HKLM32", true);
        try
        {
            string pasta = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            foreach (string f in Directory.GetFiles(pasta))
            {
                if (Path.GetFileName(f).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                l.Add(new Entrada { Nome = Path.GetFileName(f), Comando = f, Origem = "Pasta", Ligado = Ligado(Registry.CurrentUser, "StartupFolder", Path.GetFileName(f)) });
            }
        }
        catch { }
        // o proprio Trajado Tools tem chave na engrenagem
        l.RemoveAll(e => e.Nome.Equals("TrajadoTools", StringComparison.OrdinalIgnoreCase));
        return l;
    }

    static void Ler(List<Entrada> l, RegistryKey raiz, string caminho, string aprov, string origem, bool admin)
    {
        try
        {
            using (RegistryKey k = raiz.OpenSubKey(caminho))
            {
                if (k == null) return;
                foreach (string n in k.GetValueNames())
                {
                    if (string.IsNullOrEmpty(n)) continue;
                    l.Add(new Entrada { Nome = n, Comando = Convert.ToString(k.GetValue(n)), Origem = origem, PrecisaAdmin = admin, Ligado = Ligado(raiz, aprov, n) });
                }
            }
        }
        catch { }
    }

    static bool Ligado(RegistryKey raiz, string aprov, string nome)
    {
        try
        {
            using (RegistryKey k = raiz.OpenSubKey(Aprovado + aprov))
            {
                byte[] v = k == null ? null : k.GetValue(nome) as byte[];
                return v == null || v.Length == 0 || (v[0] & 1) == 0;   // 02 = ligado, 03 = desligado
            }
        }
        catch { return true; }
    }

    public static string ChaveAprovacao(Entrada e)
    {
        return e.Origem == "Pasta" ? "StartupFolder" : e.Origem == "HKLM32" ? "Run32" : "Run";
    }

    public static void GravarAprovacao(RegistryKey raiz, string aprov, string nome, bool ligar)
    {
        using (RegistryKey k = raiz.CreateSubKey(Aprovado + aprov))
        {
            byte[] v = new byte[12];
            v[0] = (byte)(ligar ? 2 : 3);
            if (!ligar) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(v, 4);
            k.SetValue(nome, v, RegistryValueKind.Binary);
        }
    }

    // true = deu certo
    public static bool Definir(Entrada e, bool ligar)
    {
        if (!e.PrecisaAdmin)
        {
            try { GravarAprovacao(Registry.CurrentUser, ChaveAprovacao(e), e.Nome, ligar); e.Ligado = ligar; return true; }
            catch (Exception ex) { App.Log("Erro ao mudar a inicialização: " + ex.Message); return false; }
        }
        bool ok = Otimizacao.ComoAdmin("inicio", ChaveAprovacao(e), e.Nome, ligar ? "1" : "0") == 0;
        if (ok) e.Ligado = ligar;
        return ok;
    }
}

// MODO JOGO: tudo que ajuda o processador a entregar FPS no BlueStacks, e
// desfaz ao desligar. Fica no programa principal (prioridade e o relogio de
// 0,5 ms valem enquanto ele esta aberto).
static class ModoJogo
{
    public static bool Ligado { get; private set; }
    public static bool LigadoSozinho { get; private set; }
    public static string PlanoUsado = "";
    public static event Action Mudou;
    static string planoAnterior;
    static Timer vigia;

    [DllImport("ntdll.dll")] static extern int NtSetTimerResolution(int desejado, bool definir, out int atual);

    public const string AltoDesempenho = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    public const string DesempenhoMaximo = "e9a42b02-d5df-448d-aa00-03f14749eb61";

    public static void Iniciar()
    {
        if (vigia != null) return;
        if (Config.FecharNoJogo.RemoveAll(n => Otimizacao.EhProtegido(n)) > 0) Config.Salvar();   // ★ em quem o Windows reabre
        vigia = new Timer();
        vigia.Interval = 5000;
        vigia.Tick += delegate { Vigiar(); };
        vigia.Start();
    }

    // A cada 5 s: liga sozinho quando o jogo abre (se pedido) e reaplica a
    // prioridade (o BlueStacks pode ter sido aberto depois do modo jogo)
    static void Vigiar()
    {
        bool jogoAberto = JogoAberto();
        if (!Ligado && Config.ModoJogoAuto && jogoAberto) { Ligar(true); return; }
        if (Ligado && LigadoSozinho && !jogoAberto) { Desligar(); return; }
        if (Ligado) Prioridade(true);
        // Discord leve: prioridade baixa reaplicada e enxuto a cada minuto
        if (Ligado && Config.DiscordLeve)
        {
            Otimizacao.PrioridadeDiscord(true);
            if ((DateTime.Now - ultimoEnxugo).TotalSeconds >= 60)
            {
                ultimoEnxugo = DateTime.Now;
                ThreadPool.QueueUserWorkItem(delegate { Otimizacao.EnxugarDiscord(); });
            }
        }
    }
    static DateTime ultimoEnxugo = DateTime.MinValue;

    public static bool JogoAberto()
    {
        foreach (string j in Otimizacao.Jogos)
        {
            Process[] ps = Process.GetProcessesByName(j);
            bool tem = ps.Length > 0;
            foreach (Process p in ps) p.Dispose();
            if (tem) return true;
        }
        return false;
    }

    public static void Alternar() { if (Ligado) Desligar(); else Ligar(false); }

    // Devolve o resumo do que fez (para o aviso)
    public static string Ligar(bool sozinho)
    {
        if (Ligado) return "já estava ligado";
        Ligado = true;
        LigadoSozinho = sozinho;
        List<string> feito = new List<string>();
        try
        {
            planoAnterior = PlanoAtivo();
            string melhor = MelhorPlano();
            if (melhor == null) { planoAnterior = null; feito.Add("energia já em desempenho (" + PlanoUsado + ")"); }
            else if (!melhor.Equals(planoAnterior, StringComparison.OrdinalIgnoreCase))
            {
                string s;
                if (Otimizacao.RodarOculto("powercfg", "/setactive " + melhor, out s) == 0) feito.Add("energia: " + PlanoUsado);
                else planoAnterior = null;
            }
        }
        catch (Exception ex) { App.Log("Modo jogo (energia): " + ex.Message); }
        int atual;
        try { if (NtSetTimerResolution(5000, true, out atual) == 0) feito.Add("relógio 0,5 ms"); } catch { }
        if (Prioridade(true) > 0) feito.Add("jogo em prioridade alta");
        int fechados = 0;
        // ★ antigas em programas que o Windows reabre: saem da lista (fechar
        // de novo a cada partida so fazia o Windows reabrir)
        if (Config.FecharNoJogo.RemoveAll(n => Otimizacao.EhProtegido(n)) > 0) Config.Salvar();
        foreach (string n in Config.FecharNoJogo) fechados += Otimizacao.Fechar(n);
        if (fechados > 0) feito.Add(fechados + " programa(s) fechado(s)");
        ThreadPool.QueueUserWorkItem(delegate { Otimizacao.LiberarRam(); });
        feito.Add("RAM liberada");
        int procDiscord;
        if (Config.DiscordLeve && Otimizacao.MemoriaDiscord(out procDiscord) > 0)
        {
            Otimizacao.PrioridadeDiscord(true);
            ultimoEnxugo = DateTime.Now;
            ThreadPool.QueueUserWorkItem(delegate { Otimizacao.EnxugarDiscord(); });
            feito.Add("Discord leve");
        }
        UltimoResumo = string.Join(Tema.Ponto, feito.ToArray());
        if (Mudou != null) Mudou();
        return UltimoResumo;
    }

    public static string UltimoResumo = "";   // o que o ultimo Ligar fez (vai no aviso)

    public static void Desligar()
    {
        if (!Ligado) return;
        Ligado = false;
        LigadoSozinho = false;
        try
        {
            if (!string.IsNullOrEmpty(planoAnterior))
            {
                string s;
                Otimizacao.RodarOculto("powercfg", "/setactive " + planoAnterior, out s);
            }
        }
        catch { }
        int atual;
        try { NtSetTimerResolution(5000, false, out atual); } catch { }
        Prioridade(false);
        Otimizacao.PrioridadeDiscord(false);
        if (Mudou != null) Mudou();
    }

    // Quantos processos de jogo mudaram
    static int Prioridade(bool alta)
    {
        int n = 0;
        foreach (string j in Otimizacao.Jogos)
            foreach (Process p in Process.GetProcessesByName(j))
            {
                try
                {
                    ProcessPriorityClass quer = alta ? ProcessPriorityClass.High : ProcessPriorityClass.Normal;
                    if (p.PriorityClass != quer) p.PriorityClass = quer;
                    n++;
                }
                catch { }
                p.Dispose();
            }
        return n;
    }

    public static string PlanoAtivo()
    {
        string s;
        Otimizacao.RodarOculto("powercfg", "/getactivescheme", out s);
        System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(s, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
        return m.Success ? m.Value : null;
    }

    // Nota de cada plano pelo nome. 2 ou mais = ja e de desempenho.
    // No PC do dono (01/12/2026): SnyX OS (ativo), Bitsum Highest Performance,
    // Alto desempenho, Equilibrado, Economia de energia.
    public static int Nota(string guid, string nome)
    {
        string n = (nome ?? "").ToLowerInvariant();
        if (n.Contains("bitsum") || n.Contains("highest")) return 4;
        if (guid.Equals(DesempenhoMaximo, StringComparison.OrdinalIgnoreCase) || n.Contains("máximo") || n.Contains("maximo") || n.Contains("ultimate")) return 3;
        if (n.Contains("snyx")) return 3;
        if (guid.Equals(AltoDesempenho, StringComparison.OrdinalIgnoreCase) || n.Contains("alto desempenho") || n.Contains("high performance")) return 2;
        if (n.Contains("equilibrado") || n.Contains("balanced")) return 0;
        if (n.Contains("economia") || n.Contains("saver")) return -1;
        return 1;   // plano personalizado desconhecido
    }

    // null = o plano ativo ja e de desempenho: nao troca (um plano do SnyX ou
    // do Bitsum ja vem ajustado; trocar podia piorar). Senao, o de nota maior;
    // sem nenhum de desempenho, cria o "Desempenho maximo" escondido do Windows.
    public static string MelhorPlano()
    {
        string lista;
        Otimizacao.RodarOculto("powercfg", "/list", out lista);
        string ativo = PlanoAtivo() ?? "";
        string alto = null, nomeAlto = null;
        int notaAlto = int.MinValue, notaAtivo = int.MinValue;
        foreach (string linha in lista.Split('\n'))
        {
            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(linha, "([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\\s*\\((.+?)\\)");
            if (!m.Success) continue;
            string guid = m.Groups[1].Value, nome = m.Groups[2].Value;
            int nota = Nota(guid, nome);
            if (guid.Equals(ativo, StringComparison.OrdinalIgnoreCase)) { notaAtivo = nota; PlanoUsado = nome; }
            if (nota > notaAlto) { notaAlto = nota; alto = guid; nomeAlto = nome; }
        }
        if (notaAtivo >= 2) return null;
        if (notaAlto >= 2) { PlanoUsado = nomeAlto; return alto; }
        string criado;
        if (Otimizacao.RodarOculto("powercfg", "-duplicatescheme " + DesempenhoMaximo, out criado) == 0)
        {
            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(criado, "([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\\s*\\((.+?)\\)");
            if (m.Success) { PlanoUsado = m.Groups[2].Value; return m.Groups[1].Value; }
        }
        return alto;
    }
}

// Submenu "Trajado Tools" no botao direito da area de trabalho (HKCU, sem
// administrador). Cada item chama o programa com --acao; se ele ja estiver
// aberto, o pedido chega pelo canal abaixo e quem faz e o programa aberto.
static class MenuDireito
{
    const string Chave = @"Software\Classes\DesktopBackground\Shell\TrajadoTools";

    public static readonly string[,] Itens =
    {
        { "01limpar",   "Limpar arquivos temporários", "limpar" },
        { "02ram",      "Liberar RAM", "ram" },
        { "03cache",    "Limpar cache da RAM (administrador)", "cache" },
        { "04jogo",     "Modo jogo: ligar ou desligar", "jogo" },
        { "05lixeira",  "Esvaziar Lixeira", "lixeira" },
        { "06explorer", "Reiniciar o Windows Explorer", "explorer" },
        { "07abrir",    "Abrir a otimização", "abrir" },
    };

    public static void Aplicar(bool mostrar)
    {
        try
        {
            if (!mostrar) { Registry.CurrentUser.DeleteSubKeyTree(Chave, false); return; }
            string exe = Application.ExecutablePath;
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Chave))
            {
                k.SetValue("MUIVerb", "Trajado Tools");
                // SEM aspas: com "caminho",0 o Explorer nao acha o icone e
                // mostra o generico (visto no PC do dono em 01/12/2026)
                k.SetValue("Icon", exe + ",0");
                k.SetValue("SubCommands", "");
                for (int i = 0; i < Itens.GetLength(0); i++)
                    using (RegistryKey s = k.CreateSubKey(@"shell\" + Itens[i, 0]))
                    {
                        s.SetValue("MUIVerb", Itens[i, 1]);
                        if (Itens[i, 2] == "cache") s.SetValue("HasLUAShield", "");
                        if (Itens[i, 2] == "abrir") s.SetValue("CommandFlags", 0x20, RegistryValueKind.DWord);   // linha antes
                        using (RegistryKey c = s.CreateSubKey("command"))
                            c.SetValue("", "\"" + exe + "\" --acao " + Itens[i, 2]);
                    }
            }
        }
        catch (Exception ex) { App.Log("Erro no menu do botão direito: " + ex.Message); }
    }

    public static bool Instalado()
    {
        try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Chave)) return k != null; }
        catch { return false; }
    }
}

// Canal entre o programa aberto e o que o menu do botao direito abre.
// Nome com o usuario: duas contas logadas nao se misturam.
static class CanalAcoes
{
    public static string Sufixo = "";   // o teste usa outro nome para nao falar com o programa aberto
    static string Nome { get { return "TrajadoTools-acoes-" + Environment.UserName + Sufixo; } }

    public static bool Enviar(string acao)
    {
        try
        {
            using (System.IO.Pipes.NamedPipeClientStream c = new System.IO.Pipes.NamedPipeClientStream(".", Nome, System.IO.Pipes.PipeDirection.Out))
            {
                c.Connect(3000);
                byte[] b = Encoding.UTF8.GetBytes(acao);
                c.Write(b, 0, b.Length);
                c.Flush();
            }
            return true;
        }
        catch { return false; }
    }

    public static void Ouvir(Action<string> chegou)
    {
        Thread t = new Thread(delegate()
        {
            while (true)
            {
                try
                {
                    using (System.IO.Pipes.NamedPipeServerStream s = new System.IO.Pipes.NamedPipeServerStream(Nome, System.IO.Pipes.PipeDirection.In, 1))
                    {
                        s.WaitForConnection();
                        byte[] buf = new byte[256];
                        int n = s.Read(buf, 0, buf.Length);
                        string acao = Encoding.UTF8.GetString(buf, 0, Math.Max(0, n)).Trim();
                        if (acao.Length > 0 && acao.Length < 40) chegou(acao);
                    }
                }
                catch (Exception ex) { App.Log("Canal de ações: " + ex.Message); Thread.Sleep(1000); }
            }
        });
        t.IsBackground = true;
        t.Start();
    }
}

// Janelas que nao devem aparecer nos clipes, gravacoes e prints (Windows 10 2004+)
static class Capturas
{
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint afinidade);
    public static void Esconder(IntPtr h)
    {
        try { SetWindowDisplayAffinity(h, 0x11); } catch { }   // WDA_EXCLUDEFROMCAPTURE
    }
}

// "● REC 1:23" no canto do monitor gravado; nao sai na gravacao
class Indicador : Form
{
    public Indicador(Rectangle tela)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        BackColor = Color.FromArgb(18, 18, 22);
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        Size = new Size(112, 32);
        Location = new Point(tela.Right - Width - 24, tela.Top + 24);
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 | 0x80 | 0x20 | 0x8;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Capturas.Esconder(Handle); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.FillEllipse(Tema.Pincel(Color.FromArgb(235, 60, 60)), 12, 10, 12, 12);
        TextRenderer.DrawText(g, "REC  " + Gravacao.Tempo, Tema.Negrito, new Rectangle(30, 0, Width - 34, Height), Tema.Texto, Tema.Linha);
    }
}

// Aviso no canto da tela, como o da NVIDIA. Nao rouba o foco do jogo e o
// mouse passa por ele.
class Aviso : Form
{
    static Aviso atual;
    readonly string titulo;
    string texto;
    readonly Color cor;
    readonly Timer fim;

    Aviso(string titulo, string texto, Color cor)
    {
        this.titulo = titulo;
        this.texto = texto;
        this.cor = cor;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        BackColor = Tema.Painel;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);

        int w = Math.Max(TextRenderer.MeasureText(titulo, Tema.Negrito).Width, TextRenderer.MeasureText(texto, Tema.Pequena).Width) + 44;
        Size = new Size(Math.Max(300, Math.Min(560, w)), 70);
        IntPtr frente = Nativo.GetForegroundWindow();
        Rectangle tela = frente != IntPtr.Zero ? Screen.FromHandle(frente).Bounds : Screen.PrimaryScreen.Bounds;
        Location = new Point(tela.Right - Width - 24, tela.Top + (Gravacao.Ativa || Gravacao.Iniciando ? 68 : 24));

        fim = new Timer();
        fim.Interval = 3500;
        fim.Tick += delegate { fim.Stop(); Close(); };
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 | 0x80 | 0x20 | 0x8;   // sem foco, sem barra de tarefas, clique passa, no topo
            return cp;
        }
    }

    // Nao sai nos clipes e gravacoes
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Capturas.Esconder(Handle); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Tema.Painel);
        using (Pen p = new Pen(Tema.Borda)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        g.FillRectangle(Tema.Pincel(cor), 0, 0, 4, Height);
        TextRenderer.DrawText(g, titulo, Tema.Negrito, new Rectangle(20, 10, Width - 32, 26), Tema.Texto, Tema.Linha);
        TextRenderer.DrawText(g, texto, Tema.Pequena, new Rectangle(20, 36, Width - 32, 22), Tema.Suave, Tema.Linha);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        fim.Dispose();
        if (atual == this) atual = null;
        base.OnFormClosed(e);
    }

    public static void Mostrar(string titulo, string texto, Color cor)
    {
        try
        {
            if (atual != null) atual.Close();
            Aviso a = new Aviso(titulo, texto ?? "", cor);
            atual = a;
            a.Show();
            a.fim.Start();
        }
        catch (Exception ex) { App.Log("Erro ao mostrar aviso: " + ex.Message); }
    }

    // Mesmo aviso ja na tela (o volume girando no botao do teclado): so troca o
    // texto e conta o tempo de novo, em vez de fechar e abrir uma janela a cada clique
    public static void Atualizar(string titulo, string texto, Color cor)
    {
        try
        {
            if (atual != null && !atual.IsDisposed && atual.titulo == titulo)
            {
                atual.texto = texto ?? "";
                atual.Invalidate();
                atual.fim.Stop();
                atual.fim.Start();
                return;
            }
        }
        catch { }
        Mostrar(titulo, texto, cor);
    }
}

// Botao grande da barra da galeria: icone, titulo e uma linha de estado
class BotaoGrande : Control
{
    public static readonly Font FonteIcone = new Font("Segoe MDL2 Assets", 18f);
    readonly string icone, titulo;
    string sub = "";
    bool ativo, aceso, sobre;

    public BotaoGrande(string icone, string titulo)
    {
        this.icone = icone;
        this.titulo = titulo;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        Size = new Size(290, 76);
        Cursor = Cursors.Hand;
    }

    public void Definir(string sub, bool ativo, bool aceso)
    {
        if (this.sub == sub && this.ativo == ativo && this.aceso == aceso) return;
        this.sub = sub;
        this.ativo = ativo;
        this.aceso = aceso;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { sobre = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { sobre = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Parent != null ? Parent.BackColor : BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath p = Tema.Arredondado(new Rectangle(0, 0, Width - 1, Height - 1), 12))
        {
            g.FillPath(Tema.Pincel(ativo ? Tema.Selecao : sobre ? Tema.CampoSob : Tema.Campo), p);
            if (ativo) using (Pen pen = new Pen(Tema.Destaque, 2)) g.DrawPath(pen, p);
        }
        TextRenderer.DrawText(g, icone, FonteIcone, new Rectangle(14, 0, 44, Height), ativo ? Tema.Destaque : Tema.Texto, Tema.Centro);
        if (aceso) g.FillEllipse(Tema.Pincel(Tema.Perigo), 46, 18, 10, 10);
        TextRenderer.DrawText(g, titulo, Tema.Negrito, new Rectangle(66, 14, Width - 76, 24), Tema.Texto, Tema.Linha);
        TextRenderer.DrawText(g, sub, Tema.Pequena, new Rectangle(66, 40, Width - 76, 22), aceso ? Tema.Texto : Tema.Suave, Tema.Linha);
    }
}

// Barra deslizante (taxa de bits)
class Deslizador : Control
{
    int valor;
    bool arrastando;
    public int Minimo, Maximo = 100;
    public event EventHandler Mexeu, Soltou;
    public bool Arrastando { get { return arrastando; } }

    public int Valor
    {
        get { return valor; }
        set { int v = Math.Max(Minimo, Math.Min(Maximo, value)); if (v != valor) { valor = v; Invalidate(); } }
    }

    public Deslizador()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        Size = new Size(420, 30);
        Cursor = Cursors.Hand;
    }

    int X(int v) { return 10 + (Width - 20) * (v - Minimo) / Math.Max(1, Maximo - Minimo); }

    void Mover(int x)
    {
        int antes = valor;
        Valor = Minimo + (int)Math.Round((x - 10) * (double)(Maximo - Minimo) / Math.Max(1, Width - 20));
        if (valor != antes && Mexeu != null) Mexeu(this, EventArgs.Empty);
    }

    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { arrastando = true; Mover(e.X); } base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (arrastando) Mover(e.X); base.OnMouseMove(e); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (arrastando) { arrastando = false; if (Soltou != null) Soltou(this, EventArgs.Empty); }
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int y = Height / 2, x = X(valor);
        using (GraphicsPath p = Tema.Arredondado(new Rectangle(10, y - 3, Width - 20, 6), 3)) g.FillPath(Tema.Pincel(Tema.Campo), p);
        if (x > 12) using (GraphicsPath p = Tema.Arredondado(new Rectangle(10, y - 3, x - 10, 6), 3)) g.FillPath(Tema.Pincel(Tema.Destaque), p);
        g.FillEllipse(Brushes.White, x - 9, y - 9, 18, 18);
    }
}

// Um print ou clipe da galeria
class Midia
{
    public string Caminho;
    public bool Video;
    public DateTime Data;
    public long Tamanho;
    public string Duracao;
    public Bitmap Mini;
    public bool Pedida;
    public bool Marcada;      // selecionada
    public Rectangle Caixa;   // posicao na grade, sem a rolagem

    public bool Gravacao { get { return Video && Path.GetFileName(Caminho).StartsWith("gravacao-", StringComparison.OrdinalIgnoreCase); } }
    public string Tipo { get { return !Video ? "Print" : Gravacao ? "Gravação" : "Clipe"; } }
}

// Grade de miniaturas agrupada por dia. So desenha o que aparece e carrega
// as miniaturas numa thread propria, as visiveis primeiro.
class GradeMidias : Control
{
    public const int Margem = 48, Espaco = 20, AlturaTexto = 54, AlturaDia = 50, LarguraMin = 280, MaxMinis = 150;
    static readonly CultureInfo Br = new CultureInfo("pt-BR");
    public static readonly Font FonteVazia = new Font("Segoe MDL2 Assets", 26f);

    List<Midia> itens = new List<Midia>();
    readonly List<KeyValuePair<int, string>> dias = new List<KeyValuePair<int, string>>();
    volatile int rolagem, alturaVista;
    int total, larg, alt;
    Midia sobre;
    bool arrastando;
    int arrasteY, arrasteRol;
    public event Action<Midia, MouseButtons, Point> Clicou;
    public event Action SelecaoMudou;
    public static readonly Font FonteMarca = new Font("Segoe MDL2 Assets", 10f);

    // Selecao: laco = retangulo arrastado com o mouse
    bool laco, pendente;
    Point lacoIni, lacoFim;   // no conteudo (com a rolagem)
    Point desceu;
    Midia ancora;             // ponto de partida do Shift + clique
    HashSet<Midia> antesDoLaco = new HashSet<Midia>();
    readonly Timer rolarLaco = new Timer();
    int marcadas;

    readonly Stack<Midia> pedidos = new Stack<Midia>();
    readonly AutoResetEvent temPedido = new AutoResetEvent(false);
    volatile bool parar;
    readonly Thread trabalhador;

    public GradeMidias()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.Selectable, true);
        rolarLaco.Interval = 30;
        rolarLaco.Tick += delegate { RolarNoLaco(); };
        trabalhador = new Thread(Carregador, 512 * 1024);
        trabalhador.IsBackground = true;
        trabalhador.Priority = ThreadPriority.BelowNormal;
        trabalhador.Start();
    }

    public void Definir(List<Midia> lista)
    {
        foreach (Midia m in itens) m.Marcada = false;
        foreach (Midia m in lista) m.Marcada = false;
        itens = lista;
        rolagem = 0;
        sobre = null;
        ancora = null;
        Organizar();
        SelecaoAlterada();
    }

    // ---- Selecao ----
    public int Marcadas { get { return marcadas; } }

    public List<Midia> Selecionadas()
    {
        List<Midia> l = new List<Midia>();
        foreach (Midia m in itens) if (m.Marcada) l.Add(m);
        return l;
    }

    public void SelecionarTudo() { foreach (Midia m in itens) m.Marcada = true; SelecaoAlterada(); }
    public void LimparSelecao() { foreach (Midia m in itens) m.Marcada = false; ancora = null; SelecaoAlterada(); }
    public void Alternar(Midia m) { m.Marcada = !m.Marcada; ancora = m; SelecaoAlterada(); }

    void SelecaoAlterada()
    {
        marcadas = 0;
        foreach (Midia m in itens) if (m.Marcada) marcadas++;
        Invalidate();
        if (SelecaoMudou != null) SelecaoMudou();
    }

    // Circulo de marcar, no canto de cima de cada miniatura
    static Rectangle Circulo(Rectangle r) { return new Rectangle(r.X + 10, r.Y + 10, 26, 26); }

    static Rectangle Retangulo(Point a, Point b)
    {
        return Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
    }

    void ComecarLaco(Point p)
    {
        laco = true;
        lacoIni = new Point(desceu.X, desceu.Y + rolagem);
        antesDoLaco = new HashSet<Midia>();
        if ((ModifierKeys & (Keys.Control | Keys.Shift)) != 0)
            foreach (Midia m in itens) if (m.Marcada) antesDoLaco.Add(m);
        rolarLaco.Start();
        AtualizarLaco(p);
    }

    void AtualizarLaco(Point p)
    {
        lacoFim = new Point(Math.Max(0, Math.Min(Width, p.X)), Math.Max(0, Math.Min(Height, p.Y)) + rolagem);
        Rectangle r = Retangulo(lacoIni, lacoFim);
        foreach (Midia m in itens)
        {
            Rectangle c = m.Caixa;
            c.Height += AlturaTexto;
            m.Marcada = antesDoLaco.Contains(m) || r.IntersectsWith(c);
        }
        SelecaoAlterada();
    }

    // Arrastando perto da borda de cima ou de baixo: a grade rola sozinha
    void RolarNoLaco()
    {
        if (!laco) { rolarLaco.Stop(); return; }
        Point p = PointToClient(MousePosition);
        int d = p.Y < 50 ? -(50 - p.Y) : p.Y > Height - 50 ? p.Y - (Height - 50) : 0;
        if (d == 0) return;
        Rolar(Math.Max(-60, Math.Min(60, d)));
        AtualizarLaco(p);
    }

    void Organizar()
    {
        alturaVista = Height;
        int util = Math.Max(LarguraMin, Width - 2 * Margem);
        int colunas = Math.Max(1, (util + Espaco) / (LarguraMin + Espaco));
        larg = (util - (colunas - 1) * Espaco) / colunas;
        alt = larg * 9 / 16;
        dias.Clear();
        int y = 4, c = 0;
        DateTime dia = DateTime.MinValue;
        foreach (Midia m in itens)
        {
            if (m.Data.Date != dia)
            {
                if (c > 0) { y += alt + AlturaTexto + Espaco; c = 0; }
                dias.Add(new KeyValuePair<int, string>(y, NomeDia(m.Data)));
                y += AlturaDia;
                dia = m.Data.Date;
            }
            m.Caixa = new Rectangle(Margem + c * (larg + Espaco), y, larg, alt);
            if (++c == colunas) { c = 0; y += alt + AlturaTexto + Espaco; }
        }
        if (c > 0) y += alt + AlturaTexto + Espaco;
        total = y + 24;
        rolagem = Math.Max(0, Math.Min(rolagem, total - Height));
    }

    public static string NomeDia(DateTime d)
    {
        if (d.Date == DateTime.Today) return "Hoje";
        if (d.Date == DateTime.Today.AddDays(-1)) return "Ontem";
        string s = d.ToString("dddd, d 'de' MMMM", Br);
        if (d.Year != DateTime.Today.Year) s += " de " + d.Year;
        return char.ToUpper(s[0]) + s.Substring(1);
    }

    protected override void OnResize(EventArgs e) { Organizar(); Invalidate(); base.OnResize(e); }

    public void Rolar(int d)
    {
        int n = (int)Math.Max(0, Math.Min((long)rolagem + d, total - Height));
        if (n == rolagem) return;
        rolagem = n;
        AtualizarSobre(PointToClient(MousePosition));
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        Rolar(-e.Delta * (alt + AlturaTexto + Espaco) / 240);
        base.OnMouseWheel(e);
    }

    Midia Achar(Point p)
    {
        Point q = new Point(p.X, p.Y + rolagem);
        foreach (Midia m in itens)
        {
            Rectangle r = m.Caixa;
            r.Height += AlturaTexto;
            if (r.Contains(q)) return m;
        }
        return null;
    }

    void AtualizarSobre(Point p)
    {
        Midia n = ClientRectangle.Contains(p) ? Achar(p) : null;
        if (n == sobre) return;
        sobre = n;
        Cursor = n != null ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    int AlturaPolegar { get { return Math.Max(48, Height * Height / Math.Max(1, total)); } }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        if (e.Button == MouseButtons.Left && total > Height && e.X >= Width - 22)
        {
            arrastando = true;
            arrasteY = e.Y;
            arrasteRol = rolagem;
            Capture = true;
        }
        else if (e.Button == MouseButtons.Left)
        {
            pendente = true;
            desceu = e.Location;
            Capture = true;
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (arrastando)
        {
            int livre = Math.Max(1, Height - AlturaPolegar);
            rolagem = Math.Max(0, Math.Min(total - Height, arrasteRol + (e.Y - arrasteY) * (total - Height) / livre));
            Invalidate();
        }
        else
        {
            if (pendente && !laco && (Math.Abs(e.X - desceu.X) > 6 || Math.Abs(e.Y - desceu.Y) > 6)) ComecarLaco(e.Location);
            if (laco) AtualizarLaco(e.Location);
            else AtualizarSobre(e.Location);
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        Capture = false;
        if (arrastando) { arrastando = false; return; }
        if (laco) { laco = false; pendente = false; rolarLaco.Stop(); Invalidate(); return; }
        bool clicou = pendente;
        pendente = false;
        Midia m = Achar(e.Location);

        if (e.Button == MouseButtons.Right)
        {
            if (m != null && Clicou != null) Clicou(m, MouseButtons.Right, PointToScreen(e.Location));
            return;
        }
        if (e.Button != MouseButtons.Left || !clicou) return;
        Keys mod = ModifierKeys;
        if (m == null)
        {
            if ((mod & Keys.Control) == 0 && marcadas > 0) LimparSelecao();
            return;
        }
        Rectangle r = m.Caixa;
        r.Offset(0, -rolagem);
        if ((mod & Keys.Shift) != 0 && ancora != null && itens.Contains(ancora))
        {
            int a = itens.IndexOf(ancora), b = itens.IndexOf(m);
            if ((mod & Keys.Control) == 0) foreach (Midia x in itens) x.Marcada = false;
            for (int i = Math.Min(a, b); i <= Math.Max(a, b); i++) itens[i].Marcada = true;
            SelecaoAlterada();
            return;
        }
        if ((mod & Keys.Control) != 0 || marcadas > 0 || Circulo(r).Contains(e.Location))
        {
            m.Marcada = !m.Marcada;
            ancora = m;
            SelecaoAlterada();
            return;
        }
        ancora = m;
        if (Clicou != null) Clicou(m, MouseButtons.Left, PointToScreen(e.Location));
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (sobre != null) { sobre = null; Invalidate(); }
        base.OnMouseLeave(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(BackColor);
        g.InterpolationMode = InterpolationMode.Bilinear;
        int topo = rolagem;
        foreach (KeyValuePair<int, string> d in dias)
            if (d.Key + AlturaDia > topo && d.Key < topo + Height)
                TextRenderer.DrawText(g, d.Value, Tema.Titulo, new Rectangle(Margem, d.Key - topo, 700, AlturaDia - 10), Tema.Texto, Tema.Linha);

        foreach (Midia m in itens)
        {
            Rectangle r = m.Caixa;
            r.Offset(0, -topo);
            if (r.Bottom + AlturaTexto < 0 || r.Top > Height) continue;
            if (e.ClipRectangle.IntersectsWith(new Rectangle(r.X, r.Y, r.Width, r.Height + AlturaTexto))) Desenhar(g, m, r);
            if (m.Mini == null && !m.Pedida) Pedir(m);
        }

        if (laco)
        {
            Rectangle r = Retangulo(lacoIni, lacoFim);
            r.Offset(0, -topo);
            g.SmoothingMode = SmoothingMode.None;
            g.FillRectangle(Tema.Pincel(Color.FromArgb(50, Tema.Destaque)), r);
            using (Pen pen = new Pen(Tema.Destaque)) g.DrawRectangle(pen, r);
        }

        if (total > Height)
        {
            int livre = Height - AlturaPolegar;
            int y = (int)((long)rolagem * livre / Math.Max(1, total - Height));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Tema.Arredondado(new Rectangle(Width - 14, y + 4, 6, AlturaPolegar - 8), 3))
                g.FillPath(Tema.Pincel(arrastando ? Tema.Suave : Tema.CampoSob), p);
        }
    }

    void Desenhar(Graphics g, Midia m, Rectangle r)
    {
        bool s = m == sobre;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath p = Tema.Arredondado(r, 10))
        {
            g.FillPath(Tema.Pincel(Tema.Painel), p);
            if (m.Mini != null)
            {
                GraphicsState estado = g.Save();
                g.SetClip(p, CombineMode.Intersect);
                g.DrawImage(m.Mini, r);
                g.Restore(estado);
            }
            else
                TextRenderer.DrawText(g, m.Video ? "" : "", FonteVazia, r, Tema.CampoSob, Tema.Centro);
            if (m.Marcada) g.FillPath(Tema.Pincel(Color.FromArgb(70, Tema.Destaque)), p);
            if (s || m.Marcada) using (Pen pen = new Pen(Tema.Destaque, 3)) g.DrawPath(pen, p);
        }
        // Circulo de marcar: aparece no item sob o mouse ou quando ha selecao
        if (m.Marcada || s || marcadas > 0)
        {
            Rectangle c = Circulo(r);
            if (m.Marcada)
            {
                g.FillEllipse(Tema.Pincel(Tema.Destaque), c);
                TextRenderer.DrawText(g, "", FonteMarca, c, Color.White, Tema.Centro);
            }
            else
            {
                g.FillEllipse(Tema.Pincel(Color.FromArgb(120, 0, 0, 0)), c);
                using (Pen pen = new Pen(Color.FromArgb(230, 255, 255, 255), 2)) g.DrawEllipse(pen, c);
            }
        }
        if (m.Video)
        {
            string t = "▶  " + (m.Duracao ?? "clipe");
            Size ts = TextRenderer.MeasureText(t, Tema.Pequena);
            Rectangle b = new Rectangle(r.Right - ts.Width - 20, r.Bottom - 32, ts.Width + 10, 22);
            using (GraphicsPath p = Tema.Arredondado(b, 6)) g.FillPath(Tema.Pincel(Color.FromArgb(210, 0, 0, 0)), p);
            TextRenderer.DrawText(g, t, Tema.Pequena, b, Color.White, Tema.Centro);
        }
        g.SmoothingMode = SmoothingMode.None;
        TextRenderer.DrawText(g, m.Tipo, Tema.Negrito, new Rectangle(r.X + 2, r.Bottom + 8, r.Width - 74, 22),
            s || m.Marcada ? Tema.Destaque : Tema.Texto, Tema.Linha);
        TextRenderer.DrawText(g, m.Data.ToString("HH:mm"), Tema.Pequena, new Rectangle(r.Right - 72, r.Bottom + 8, 70, 22),
            Tema.Suave, Tema.Linha | TextFormatFlags.Right);
        TextRenderer.DrawText(g, Replay.Tamanho(m.Tamanho) + Tema.Ponto + Path.GetFileName(m.Caminho), Tema.Pequena,
            new Rectangle(r.X + 2, r.Bottom + 30, r.Width - 4, 20), Tema.Suave, Tema.Linha);
    }

    // ---- Miniaturas ----
    void Pedir(Midia m)
    {
        m.Pedida = true;
        lock (pedidos) pedidos.Push(m);
        temPedido.Set();
    }

    bool PertoDaTela(Midia m)
    {
        int topo = rolagem, h = alturaVista;
        return m.Caixa.Bottom + AlturaTexto > topo - h && m.Caixa.Top < topo + 2 * h;
    }

    void Carregador()
    {
        while (!parar)
        {
            temPedido.WaitOne(1000);
            while (!parar)
            {
                Midia m;
                lock (pedidos)
                {
                    if (pedidos.Count == 0) break;
                    m = pedidos.Pop();
                }
                if (!PertoDaTela(m)) { m.Pedida = false; continue; }   // rolou para longe
                string d = null;
                Bitmap b = null;
                try { b = Miniaturas.Ler(m.Caminho, m.Video, out d); }
                catch (Exception ex) { App.Log("Erro na miniatura de " + m.Caminho + ": " + ex.Message); }
                try { BeginInvoke((MethodInvoker)delegate { Entregar(m, b, d); }); }
                catch { if (b != null) b.Dispose(); return; }
            }
        }
    }

    void Entregar(Midia m, Bitmap b, string d)
    {
        if (parar || IsDisposed) { if (b != null) b.Dispose(); return; }
        if (m.Mini != null) m.Mini.Dispose();
        m.Mini = b;
        if (d != null) m.Duracao = d;

        // Memoria: solta as miniaturas que ficaram longe
        int carregadas = 0;
        foreach (Midia x in itens) if (x.Mini != null) carregadas++;
        if (carregadas > MaxMinis)
            foreach (Midia x in itens)
                if (x.Mini != null && Math.Abs(x.Caixa.Y - rolagem) > 3 * Height)
                {
                    x.Mini.Dispose();
                    x.Mini = null;
                    x.Pedida = false;
                }

        Rectangle r = m.Caixa;
        r.Offset(0, -rolagem);
        r.Height += AlturaTexto;
        Invalidate(r);
    }

    public void Parar()
    {
        parar = true;
        temPedido.Set();
    }

    protected override void Dispose(bool disposing)
    {
        Parar();
        if (disposing) rolarLaco.Dispose();
        base.Dispose(disposing);
    }
}

// Alt + Z: prints e clipes numa tela so, com o replay e as configuracoes
// do clipe no topo, como a sobreposicao da NVIDIA
class Galeria : Form
{
    public static Galeria Atual;
    public bool FicarAberta;    // testes: nao fecha ao perder o foco
    public bool SemConfirmar;   // testes: exclui sem perguntar
    public GradeMidias Grade { get { return grade; } }
    public void ExcluirSelecionadas(bool permanente) { Excluir(grade.Selecionadas(), permanente); }
    static readonly Color Fundo = Color.FromArgb(14, 14, 18);
    static readonly Font FonteTitulo = new Font("Segoe UI Semibold", 20f);

    string pastaPrints, pastaClipes;
    readonly IntPtr anterior;
    readonly List<Midia> todas = new List<Midia>();
    List<Midia> visiveis = new List<Midia>();
    int filtro;                 // 0 = tudo, 1 = prints, 2 = clipes
    bool emConfig, dialogo, abrindo;
    readonly GradeMidias grade;
    readonly Panel barra, filtros, corpo;
    Panel config;
    readonly Label[] chips = new Label[3];
    readonly Label vazio, pastaP, pastaC;
    readonly BotaoGrande btReplay, btSalvar, btGravar, btConfig;
    readonly ToolTip dicas = new ToolTip();
    readonly List<Action> atualizar = new List<Action>();
    readonly Nucleo nucleo;          // para gravar atalhos (null nos testes)
    int gravandoAtalho = -1;
    Label msgAtalho;
    readonly Panel barraSel;         // aparece no lugar dos filtros quando ha selecao
    readonly Label textoSel;

    public Galeria(Nucleo n) : this(Config.PastaPrints, ConfigClipe.Pasta, n) { }

    public Galeria(string prints, string clipes, Nucleo n = null)
    {
        pastaPrints = prints;
        pastaClipes = clipes;
        nucleo = n;
        if (nucleo != null) nucleo.TeclaGravada += TeclaGravada;
        anterior = Nativo.GetForegroundWindow();

        Text = "Galeria";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        BackColor = Fundo;
        Bounds = Screen.FromPoint(System.Windows.Forms.Cursor.Position).Bounds;

        // ---- Barra de cima ----
        barra = new Panel();
        barra.Dock = DockStyle.Top;
        barra.Height = 124;
        barra.BackColor = Fundo;
        barra.Paint += PintarBarra;

        btReplay = new BotaoGrande("", "Replay instantâneo");
        btSalvar = new BotaoGrande("", "Salvar clipe");
        btGravar = new BotaoGrande("", "Gravar");
        btConfig = new BotaoGrande("", "Configurações");
        BotaoGrande[] bts = { btReplay, btSalvar, btGravar, btConfig };
        // Cabe numa linha ao lado do titulo? Senao (monitor em pe), desce para uma segunda linha
        int livre = Width - 300 - 110, largBt, x, yBt = 24;
        if (4 * 230 + 3 * 12 <= livre)
        {
            largBt = Math.Min(290, (livre - 3 * 12) / 4);
            x = Math.Max(300, (Width - (4 * largBt + 3 * 12)) / 2);
        }
        else
        {
            largBt = Math.Min(290, (Width - 2 * GradeMidias.Margem - 3 * 12) / 4);
            x = GradeMidias.Margem;
            yBt = 108;
            barra.Height = 204;
        }
        foreach (BotaoGrande b in bts) { b.Width = largBt; b.Location = new Point(x, yBt); x += b.Width + 12; barra.Controls.Add(b); }
        btReplay.Click += delegate { Replay.DefinirLigado(!ConfigClipe.Ligado); };
        btSalvar.Click += delegate { Replay.SalvarClipe(); };
        btGravar.Click += delegate
        {
            bool comecar = !Gravacao.Ativa;
            Gravacao.Alternar();
            if (comecar) Close();   // volta para o jogo
        };
        btConfig.Click += delegate { MostrarConfig(!emConfig); };
        dicas.SetToolTip(btGravar, "Grava até você parar (" + Config.Atalhos[Config.Gravar] + ")");
        dicas.SetToolTip(btReplay, "Liga ou desliga (" + Config.Atalhos[Config.AlternarReplay] + ")");
        dicas.SetToolTip(btSalvar, "Salva os últimos segundos (" + Config.Atalhos[Config.SalvarClipe] + ")");

        Label fechar = new Label();
        fechar.Text = "";
        fechar.Font = new Font("Segoe MDL2 Assets", 13f);
        fechar.ForeColor = Tema.Suave;
        fechar.BackColor = Fundo;
        fechar.TextAlign = ContentAlignment.MiddleCenter;
        fechar.Bounds = new Rectangle(Width - 92, 34, 56, 56);
        fechar.Cursor = Cursors.Hand;
        fechar.MouseEnter += delegate { fechar.BackColor = Tema.Fechar; fechar.ForeColor = Color.White; };
        fechar.MouseLeave += delegate { fechar.BackColor = Fundo; fechar.ForeColor = Tema.Suave; };
        fechar.MouseDown += delegate { Close(); };
        dicas.SetToolTip(fechar, "Fechar (Esc)");
        barra.Controls.Add(fechar);

        // ---- Filtros ----
        filtros = new Panel();
        filtros.Dock = DockStyle.Top;
        filtros.Height = 70;
        filtros.BackColor = Fundo;
        for (int i = 0; i < 3; i++)
        {
            Label c = new Label();
            c.Font = Tema.Negrito;
            c.TextAlign = ContentAlignment.MiddleCenter;
            c.UseMnemonic = false;
            c.Cursor = Cursors.Hand;
            int idx = i;
            c.MouseEnter += delegate { if (idx != filtro) c.BackColor = Tema.CampoSob; };
            c.MouseLeave += delegate { if (idx != filtro) c.BackColor = Tema.Campo; };
            c.MouseDown += delegate { filtro = idx; Filtrar(); };
            chips[i] = c;
            filtros.Controls.Add(c);
        }
        pastaC = LinkPasta("Pasta de clipes", delegate { return pastaClipes; });
        pastaP = LinkPasta("Pasta de prints", delegate { return pastaPrints; });
        pastaC.Location = new Point(Width - GradeMidias.Margem - pastaC.Width, 22);
        pastaP.Location = new Point(pastaC.Left - 16 - pastaP.Width, 22);
        filtros.Controls.Add(pastaP);
        filtros.Controls.Add(pastaC);

        // ---- Barra da selecao ----
        barraSel = new Panel();
        barraSel.Dock = DockStyle.Top;
        barraSel.Height = 70;
        barraSel.BackColor = Fundo;
        barraSel.Visible = false;
        textoSel = new Label();
        textoSel.Font = Tema.Titulo;
        textoSel.ForeColor = Tema.Texto;
        textoSel.BackColor = Fundo;
        textoSel.TextAlign = ContentAlignment.MiddleLeft;
        textoSel.Bounds = new Rectangle(GradeMidias.Margem, 16, 240, 38);
        barraSel.Controls.Add(textoSel);
        int xs = GradeMidias.Margem + 250;
        xs = BotaoSel(xs, "Copiar", Tema.Campo, delegate { Copiar(grade.Selecionadas()); });
        xs = BotaoSel(xs, "Mostrar na pasta", Tema.Campo, delegate { MostrarVarios(grade.Selecionadas()); });
        xs = BotaoSel(xs, "Mandar para a Lixeira", Tema.Campo, delegate { Excluir(grade.Selecionadas(), false); });
        xs = BotaoSel(xs, "Excluir permanentemente", Color.FromArgb(120, 36, 36), delegate { Excluir(grade.Selecionadas(), true); });
        xs = BotaoSel(xs + 16, "Selecionar tudo", Tema.Campo, delegate { grade.SelecionarTudo(); });
        BotaoSel(xs, "Cancelar", Tema.Campo, delegate { grade.LimparSelecao(); });

        // ---- Corpo ----
        corpo = new Panel();
        corpo.Dock = DockStyle.Fill;
        corpo.BackColor = Fundo;
        grade = new GradeMidias();
        grade.Dock = DockStyle.Fill;
        grade.BackColor = Fundo;
        grade.Clicou += Clicou;
        grade.SelecaoMudou += AtualizarSelecao;
        vazio = new Label();
        vazio.Dock = DockStyle.Fill;
        vazio.TextAlign = ContentAlignment.MiddleCenter;
        vazio.Font = Tema.Normal;
        vazio.ForeColor = Tema.Suave;
        vazio.BackColor = Fundo;
        vazio.Visible = false;
        corpo.Controls.Add(grade);
        corpo.Controls.Add(vazio);

        Controls.Add(corpo);
        Controls.Add(barraSel);
        Controls.Add(filtros);
        Controls.Add(barra);

        Replay.Mudou += AtualizarReplay;
        AtualizarReplay();
        Carregar();
    }

    // Nao aparece nos clipes nem nas gravacoes
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Capturas.Esconder(Handle); }

    int BotaoSel(int x, string texto, Color fundo, Action acao)
    {
        Label b = new Label();
        b.Text = texto;
        b.Font = Tema.Negrito;
        b.ForeColor = Tema.Texto;
        b.BackColor = fundo;
        b.UseMnemonic = false;
        b.TextAlign = ContentAlignment.MiddleCenter;
        b.Cursor = Cursors.Hand;
        int w = TextRenderer.MeasureText(texto, Tema.Negrito).Width + 32, y = 16;
        foreach (Control c in barraSel.Controls) y = Math.Max(y, c.Top);
        if (x + w > Width - GradeMidias.Margem)   // tela estreita: quebra a linha
        {
            x = GradeMidias.Margem;
            y += 46;
            barraSel.Height = y + 54;
        }
        b.Bounds = new Rectangle(x, y, w, 38);
        Color sob = ControlPaint.Light(fundo, 0.25f);
        b.MouseEnter += delegate { b.BackColor = sob; };
        b.MouseLeave += delegate { b.BackColor = fundo; };
        b.MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) acao(); };
        barraSel.Controls.Add(b);
        return b.Right + 8;
    }

    void AtualizarSelecao()
    {
        int n = grade.Marcadas;
        textoSel.Text = n == 1 ? "1 selecionado" : n + " selecionados";
        AtualizarCorpo();
    }

    Label LinkPasta(string texto, Func<string> pasta)
    {
        Label l = new Label();
        l.Text = texto;
        l.Font = Tema.Pequena;
        l.ForeColor = Tema.Suave;
        l.BackColor = Fundo;
        l.Size = new Size(TextRenderer.MeasureText(texto, Tema.Pequena).Width + 8, 26);
        l.TextAlign = ContentAlignment.MiddleCenter;
        l.Cursor = Cursors.Hand;
        l.MouseEnter += delegate { l.ForeColor = Tema.Destaque; };
        l.MouseLeave += delegate { l.ForeColor = Tema.Suave; };
        l.MouseDown += delegate { abrindo = true; App.AbrirPasta(pasta()); Close(); };
        return l;
    }

    void PintarBarra(object s, PaintEventArgs e)
    {
        TextRenderer.DrawText(e.Graphics, "Galeria", FonteTitulo, new Point(44, 28), Tema.Texto);
        TextRenderer.DrawText(e.Graphics, Config.Nome + Tema.Ponto + "prints, clipes e gravações" + Tema.Ponto + Config.Atalhos[Config.AbrirGaleria], Tema.Pequena,
            new Point(48, 72), Tema.Suave);
        e.Graphics.FillRectangle(Tema.Pincel(Tema.Borda), GradeMidias.Margem, barra.Height - 1, barra.Width - 2 * GradeMidias.Margem, 1);
    }

    public void Mostrar()
    {
        Atual = this;
        Show();
        Activate();
        Nativo.SetForegroundWindow(Handle);
        grade.Focus();
    }

    // ---- Lista ----
    public void Recarregar() { Carregar(); }

    void Carregar()
    {
        Dictionary<string, Midia> antes = new Dictionary<string, Midia>(StringComparer.OrdinalIgnoreCase);
        foreach (Midia m in todas) antes[m.Caminho] = m;
        todas.Clear();
        HashSet<string> vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Listar(pastaPrints, false, vistos, antes, ".png", ".jpg", ".jpeg", ".bmp");
        Listar(pastaClipes, true, vistos, antes, ".mp4", ".mkv", ".mov");
        foreach (Midia m in antes.Values)
            if (!todas.Contains(m) && m.Mini != null) { m.Mini.Dispose(); m.Mini = null; }
        todas.Sort(delegate(Midia a, Midia b) { return b.Data.CompareTo(a.Data); });
        Filtrar();
    }

    void Listar(string pasta, bool video, HashSet<string> vistos, Dictionary<string, Midia> antes, params string[] tipos)
    {
        try
        {
            if (!Directory.Exists(pasta)) return;
            foreach (FileInfo f in new DirectoryInfo(pasta).EnumerateFiles())
            {
                if (Array.IndexOf(tipos, f.Extension.ToLowerInvariant()) < 0 || f.Length == 0) continue;
                if (!vistos.Add(f.FullName)) continue;
                Midia m;
                if (!antes.TryGetValue(f.FullName, out m) || m.Tamanho != f.Length || m.Data != f.LastWriteTime)
                {
                    m = new Midia();
                    m.Caminho = f.FullName;
                    m.Video = video;
                    m.Data = f.LastWriteTime;
                    m.Tamanho = f.Length;
                }
                todas.Add(m);
            }
        }
        catch (Exception ex) { App.Log("Erro ao listar " + pasta + ": " + ex.Message); }
    }

    void Filtrar()
    {
        int prints = 0, clipes = 0;
        foreach (Midia m in todas) if (m.Video) clipes++; else prints++;
        visiveis = new List<Midia>();
        foreach (Midia m in todas)
            if (filtro == 0 || (filtro == 2) == m.Video) visiveis.Add(m);

        string[] nomes = { "Tudo   " + todas.Count, "Prints   " + prints, "Clipes   " + clipes };
        int x = GradeMidias.Margem;
        for (int i = 0; i < 3; i++)
        {
            chips[i].Text = nomes[i];
            chips[i].Bounds = new Rectangle(x, 16, TextRenderer.MeasureText(nomes[i], Tema.Negrito).Width + 36, 38);
            chips[i].BackColor = i == filtro ? Tema.Destaque : Tema.Campo;
            chips[i].ForeColor = i == filtro ? Color.White : Tema.Texto;
            x += chips[i].Width + 8;
        }

        grade.Definir(visiveis);
        if (filtro == 1) vazio.Text = "Nenhum print ainda.\n" + Config.Atalhos[Config.PrintTela] + " tira um print da tela inteira.";
        else if (filtro == 2 || todas.Count == 0)
            vazio.Text = "Nenhum clipe ainda.\nCom o replay ligado, " + Config.Atalhos[Config.SalvarClipe] +
                         " salva os últimos " + ConfigClipe.NomeDuracao(ConfigClipe.Segundos) + " da tela.";
        AtualizarCorpo();
    }

    void AtualizarCorpo()
    {
        bool sel = !emConfig && grade.Marcadas > 0;
        barraSel.Visible = sel;
        filtros.Visible = !emConfig && !sel;
        grade.Visible = !emConfig && visiveis.Count > 0;
        vazio.Visible = !emConfig && visiveis.Count == 0;
        if (config != null) config.Visible = emConfig;
    }

    // ---- Acoes nos itens ----
    // Botao direito: vale para a selecao se o item estiver nela, senao so para ele
    void Clicou(Midia m, MouseButtons b, Point tela)
    {
        if (b == MouseButtons.Left) { Abrir(m); return; }
        if (b != MouseButtons.Right) return;
        List<Midia> alvo = m.Marcada ? grade.Selecionadas() : new List<Midia> { m };
        bool um = alvo.Count == 1;
        ContextMenuStrip menu = CoresMenu.NovoMenu();
        if (um)
        {
            ToolStripItem abrir = menu.Items.Add(m.Video ? "Cortar e ajustar" : "Abrir no editor", null, delegate { Abrir(m); });
            abrir.Font = Tema.Negrito;
            if (m.Video) menu.Items.Add("Assistir no player", null, delegate { Abrir(m, true); });
        }
        menu.Items.Add(um ? (m.Video ? "Copiar o arquivo" : "Copiar a imagem") : "Copiar " + alvo.Count + " arquivos", null, delegate { Copiar(alvo); });
        menu.Items.Add("Mostrar na pasta", null, delegate { MostrarVarios(alvo); });
        if (!m.Marcada) menu.Items.Add("Selecionar", null, delegate { grade.Alternar(m); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(um ? "Mandar para a Lixeira" : "Mandar " + alvo.Count + " para a Lixeira", null, delegate { Excluir(alvo, false); });
        ToolStripItem perm = menu.Items.Add(um ? "Excluir permanentemente" : "Excluir " + alvo.Count + " permanentemente", null, delegate { Excluir(alvo, true); });
        perm.ForeColor = Tema.Perigo;
        menu.Closed += delegate { BeginInvoke((MethodInvoker)delegate { menu.Dispose(); }); };
        menu.Show(tela);
    }

    // Video: o editor de clipe (cortar e som); noPlayer = o player do Windows
    void Abrir(Midia m, bool noPlayer = false)
    {
        if (!File.Exists(m.Caminho)) { Carregar(); return; }
        abrindo = true;
        Close();
        try
        {
            if (m.Video && !noPlayer) AbrirEditorDeClipe(m.Caminho);
            else if (m.Video)
            {
                ProcessStartInfo i = new ProcessStartInfo(m.Caminho);
                i.UseShellExecute = true;
                Process.Start(i);
            }
            else App.Editar(Historico.LerImagem(m.Caminho));
        }
        catch (Exception ex)
        {
            App.Log("Erro ao abrir " + m.Caminho + ": " + ex.Message);
            MostrarNaPasta(m.Caminho);
        }
    }

    // Num metodo a parte: se faltar o WPF no Windows, o erro de carregar o
    // editor acontece aqui dentro e cai no catch de quem chamou (abre no player)
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void AbrirEditorDeClipe(string arquivo) { EditorClipe.Abrir(arquivo); }

    static void MostrarNaPasta(string arq)
    {
        try { Process.Start("explorer.exe", "/select,\"" + arq + "\""); }
        catch (Exception ex) { App.Log("Erro ao mostrar na pasta: " + ex.Message); }
    }

    // Uma janela do Explorer por pasta (prints e clipes ficam em pastas diferentes)
    void MostrarVarios(List<Midia> alvo)
    {
        if (alvo.Count == 0) return;
        abrindo = true;
        HashSet<string> pastas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Midia m in alvo)
            if (pastas.Add(Path.GetDirectoryName(m.Caminho))) MostrarNaPasta(m.Caminho);
        Close();
    }

    // Uma imagem vai como imagem (cola em qualquer lugar); o resto vai como arquivos
    void Copiar(List<Midia> alvo)
    {
        if (alvo.Count == 0) return;
        try
        {
            if (alvo.Count == 1 && !alvo[0].Video)
                using (Bitmap b = Historico.LerImagem(alvo[0].Caminho)) App.PorImagem(b);
            else
            {
                System.Collections.Specialized.StringCollection l = new System.Collections.Specialized.StringCollection();
                foreach (Midia m in alvo) l.Add(m.Caminho);
                Clipboard.SetFileDropList(l);
            }
            Aviso.Mostrar(alvo.Count == 1 ? alvo[0].Tipo + " copiado" : alvo.Count + " arquivos copiados",
                "Cole com Ctrl + V (no WhatsApp, Discord, numa pasta...)", Tema.Sucesso);
        }
        catch (Exception ex) { App.Log("Erro ao copiar da galeria: " + ex.Message); }
    }

    void Excluir(List<Midia> alvo, bool permanente)
    {
        if (alvo.Count == 0) return;
        dialogo = true;
        try
        {
            if (permanente && !SemConfirmar)
            {
                string q = alvo.Count == 1 ? "\"" + Path.GetFileName(alvo[0].Caminho) + "\"" : alvo.Count + " itens";
                if (MessageBox.Show(this, "Excluir " + q + " para sempre?\n\nN\u00e3o vai para a Lixeira e n\u00e3o d\u00e1 para desfazer.",
                        Config.Nome, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    return;
            }
            int erros = 0;
            foreach (Midia m in alvo)
            {
                try
                {
                    if (permanente) File.Delete(m.Caminho);
                    else Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(m.Caminho,
                        Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                }
                catch (Exception ex) { erros++; App.Log("Erro ao excluir " + m.Caminho + ": " + ex.Message); }
            }
            int feitos = alvo.Count - erros;
            if (feitos > 0)
                Aviso.Mostrar((feitos == 1 ? "1 item " : feitos + " itens ") + (permanente ? "exclu\u00eddo" + (feitos == 1 ? "" : "s") + " para sempre" : "na Lixeira"),
                    erros > 0 ? erros + " n\u00e3o deu (arquivo em uso?)" : permanente ? "" : "D\u00e1 para restaurar pela Lixeira do Windows", permanente ? Tema.Perigo : Tema.Sucesso);
        }
        finally { dialogo = false; }
        Activate();
        Carregar();
    }

    // ---- Estado do replay ----
    void AtualizarReplay()
    {
        if (IsDisposed) return;
        string sub;
        bool aceso = false;
        if (!ConfigClipe.Ligado) sub = "Desligado" + Tema.Ponto + "clique para ligar";
        else if (Replay.Gravando) { sub = "Gravando" + Tema.Ponto + "últimos " + ConfigClipe.NomeDuracao(Replay.SegundosAtuais); aceso = true; }
        else if (Replay.Iniciando) sub = "Iniciando...";
        else sub = "Com problema" + Tema.Ponto + "veja nas configurações";
        btReplay.Definir(sub, ConfigClipe.Ligado, aceso);
        btSalvar.Definir(Replay.Salvando ? "Salvando..." : "Últimos " + ConfigClipe.NomeDuracao(ConfigClipe.Segundos) +
                         Tema.Ponto + Config.Atalhos[Config.SalvarClipe], false, false);
        string subGravar;
        if (Gravacao.Ativa) subGravar = "Gravando " + Gravacao.Tempo + Tema.Ponto + "clique para parar";
        else if (Gravacao.Iniciando) subGravar = "Iniciando...";
        else if (Gravacao.Parando) subGravar = "Salvando a gravação...";
        else subGravar = "Até você parar" + Tema.Ponto + Config.Atalhos[Config.Gravar];
        btGravar.Definir(subGravar, Gravacao.Ativa, Gravacao.Ativa);
        btConfig.Definir("Qualidade, FPS, som, atalhos", emConfig, false);
        foreach (Action a in atualizar) a();
    }

    // ---- Configuracoes do clipe ----
    public void MostrarConfig(bool sim)
    {
        emConfig = sim;
        if (sim && config == null) CriarConfig();
        AtualizarCorpo();
        AtualizarReplay();
        if (sim) { Replay.TestarCodecs(); config.Focus(); }
        else grade.Focus();
    }

    int x0, xv;   // colunas: rotulo e valor
    const int LarguraConfig = 1040;
    int Direita { get { return Math.Min(x0 + LarguraConfig, Width - 40); } }   // limite sem rolagem para o lado
    int LarguraNota { get { return Direita - xv; } }

    Label Texto(int x, int y, int w, int h, string t, Font f, Color c)
    {
        Label l = new Label();
        l.Text = t;
        l.Font = f;
        l.ForeColor = c;
        l.BackColor = Fundo;
        l.UseMnemonic = false;
        l.Bounds = new Rectangle(x, y, w, h);
        l.TextAlign = ContentAlignment.MiddleLeft;
        config.Controls.Add(l);
        return l;
    }

    Label Botao(int x, int y, string t)
    {
        Label l = Texto(x, y, TextRenderer.MeasureText(t, Tema.Pequena).Width + 30, 34, t, Tema.Pequena, Tema.Texto);
        l.BackColor = Tema.Campo;
        l.TextAlign = ContentAlignment.MiddleCenter;
        l.Cursor = Cursors.Hand;
        l.MouseEnter += delegate { l.BackColor = Tema.CampoSob; };
        l.MouseLeave += delegate { l.BackColor = Tema.Campo; };
        return l;
    }

    void Secao(ref int y, string t)
    {
        y += 14;
        Texto(x0, y, 600, 34, t, Tema.Titulo, Tema.Texto);
        y += 44;
    }

    void Nota(ref int y, Func<string> texto, Func<Color> cor)
    {
        Label l = Texto(xv, y - 6, LarguraNota, 22, "", Tema.Pequena, Tema.Suave);
        l.AutoEllipsis = true;
        atualizar.Add(delegate { l.Text = texto(); if (cor != null) l.ForeColor = cor(); });
        y += 26;
    }

    // Mudou algo: grava, reinicia o replay (com pausa) e redesenha
    void Mudou()
    {
        ConfigClipe.Salvar();
        Replay.Reconfigurar();
        AtualizarReplay();
    }

    void Opcoes(ref int y, string rotulo, string[] nomes, Func<int> atual, Action<int> escolher, Func<int, bool> pode)
    {
        Texto(x0, y, xv - x0 - 10, 34, rotulo, Tema.Normal, Tema.Texto);
        int x = xv;
        Label[] bs = new Label[nomes.Length];
        for (int i = 0; i < nomes.Length; i++)
        {
            int w = TextRenderer.MeasureText(nomes[i], Tema.Pequena).Width + 28;
            if (x + w > Direita) { x = xv; y += 40; }
            Label b = Texto(x, y, w, 34, nomes[i], Tema.Pequena, Tema.Texto);
            b.TextAlign = ContentAlignment.MiddleCenter;
            x += w + 6;
            int idx = i;
            b.MouseEnter += delegate { if (idx != atual() && (pode == null || pode(idx))) b.BackColor = Tema.CampoSob; };
            b.MouseLeave += delegate { if (idx != atual()) b.BackColor = Tema.Campo; };
            b.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left || idx == atual() || (pode != null && !pode(idx))) return;
                escolher(idx);
                Mudou();
            };
            bs[i] = b;
        }
        atualizar.Add(delegate
        {
            int a = atual();
            for (int i = 0; i < bs.Length; i++)
            {
                bool ok = pode == null || pode(i);
                bs[i].BackColor = i == a ? Tema.Destaque : Tema.Campo;
                bs[i].ForeColor = i == a ? Color.White : ok ? Tema.Texto : Color.FromArgb(96, 96, 108);
                bs[i].Cursor = ok && i != a ? Cursors.Hand : Cursors.Default;
            }
        });
        y += 46;
    }

    void Chave(ref int y, string rotulo, Func<bool> atual, Action<bool> mudar)
    {
        Texto(x0, y, xv - x0 - 10, 34, rotulo, Tema.Normal, Tema.Texto);
        Interruptor o = new Interruptor();
        o.BackColor = Fundo;
        o.Location = new Point(xv, y + 4);
        o.Mudou += delegate { mudar(o.Marcado); };
        config.Controls.Add(o);
        atualizar.Add(delegate { o.Marcado = atual(); });
        y += 44;
    }

    void CriarConfig()
    {
        config = new Panel();
        config.Dock = DockStyle.Fill;
        config.BackColor = Fundo;
        config.AutoScroll = true;
        corpo.Controls.Add(config);
        config.BringToFront();
        x0 = Math.Max(GradeMidias.Margem, (Width - LarguraConfig) / 2);
        xv = x0 + 280;
        int y = 4;

        Secao(ref y, "Replay instantâneo");
        Chave(ref y, "Gravar sempre os últimos segundos", delegate { return ConfigClipe.Ligado; }, delegate(bool v) { Replay.DefinirLigado(v); });
        Nota(ref y, delegate { return "Agora: " + Replay.StatusLongo; },
             delegate { return ConfigClipe.Ligado && !Replay.Gravando && !Replay.Iniciando ? Tema.Perigo : Tema.Suave; });

        string[] dur = new string[ConfigClipe.Duracoes.Length];
        for (int i = 0; i < dur.Length; i++) dur[i] = ConfigClipe.NomeDuracao(ConfigClipe.Duracoes[i]);
        Opcoes(ref y, "Duração do clipe", dur, delegate { return Array.IndexOf(ConfigClipe.Duracoes, ConfigClipe.Segundos); },
               delegate(int i) { ConfigClipe.Segundos = ConfigClipe.Duracoes[i]; }, null);

        SecaoAtalhos(ref y);

        Secao(ref y, "Vídeo");
        Opcoes(ref y, "Qualidade", ConfigClipe.NomesQualidade, ConfigClipe.Qualidade, ConfigClipe.UsarQualidade,
               delegate(int i) { return i < 3; });
        Nota(ref y, delegate { return "Baixa: 720p 30 FPS 10 Mbps" + Tema.Ponto + "Média: 1080p 60 FPS 20 Mbps" + Tema.Ponto + "Alta: nativa 60 FPS 50 Mbps"; }, null);

        Rectangle tela = Replay.MonitorEscolhido().Bounds;
        string[] res = new string[ConfigClipe.Alturas.Length];
        for (int i = 0; i < res.Length; i++)
            res[i] = ConfigClipe.Alturas[i] == 0 ? "Nativa (" + tela.Width + " × " + tela.Height + ")" : ConfigClipe.NomeAltura(ConfigClipe.Alturas[i]);
        Opcoes(ref y, "Resolução", res, delegate { return Array.IndexOf(ConfigClipe.Alturas, ConfigClipe.Altura); },
               delegate(int i) { ConfigClipe.Altura = ConfigClipe.Alturas[i]; }, null);
        Nota(ref y, delegate
        {
            return ConfigClipe.Altura == 0 ? "Nativa é a mais leve: a imagem nem passa pelo processador."
                                           : "Reduzir a resolução usa um pouco do processador para redimensionar a imagem.";
        }, null);

        string[] fps = new string[ConfigClipe.Quadros.Length];
        for (int i = 0; i < fps.Length; i++) fps[i] = ConfigClipe.Quadros[i] + " FPS";
        Opcoes(ref y, "Taxa de quadros", fps, delegate { return Array.IndexOf(ConfigClipe.Quadros, ConfigClipe.Fps); },
               delegate(int i) { ConfigClipe.Fps = ConfigClipe.Quadros[i]; }, null);

        Texto(x0, y, xv - x0 - 10, 34, "Taxa de bits", Tema.Normal, Tema.Texto);
        Deslizador d = new Deslizador();
        d.Minimo = ConfigClipe.MbpsMin;
        d.Maximo = ConfigClipe.MbpsMax;
        d.BackColor = Fundo;
        d.Location = new Point(xv - 10, y + 2);
        d.Size = new Size(440, 30);
        config.Controls.Add(d);
        Label valor = Texto(xv + 444, y, 140, 34, "", Tema.Negrito, Tema.Texto);
        d.Mexeu += delegate { ConfigClipe.Mbps = d.Valor; AtualizarReplay(); };
        d.Soltou += delegate { Mudou(); };
        atualizar.Add(delegate { d.Valor = ConfigClipe.Mbps; valor.Text = ConfigClipe.Mbps + " Mbps"; });
        y += 46;
        Nota(ref y, delegate
        {
            return "≈ " + (ConfigClipe.Mbps * 60 / 8) + " MB por minuto de clipe" + Tema.Ponto + "mais bits, mais qualidade e arquivo maior";
        }, null);

        Opcoes(ref y, "Formato", ConfigClipe.NomesCodecs, delegate { return Array.IndexOf(ConfigClipe.Codecs, ConfigClipe.Codec); },
               delegate(int i) { ConfigClipe.Codec = ConfigClipe.Codecs[i]; },
               delegate(int i) { return Replay.Disponivel(ConfigClipe.Codecs[i]) != false; });
        Nota(ref y, delegate
        {
            string s = "H.264 abre em qualquer lugar (WhatsApp, Discord). HEVC: arquivo menor, mesma qualidade.";
            foreach (string c in ConfigClipe.Codecs)
                if (Replay.Disponivel(c) == false) { s += " Apagado: a placa não grava."; break; }
            return s;
        }, null);

        Screen[] telas = Screen.AllScreens;
        string[] mons = new string[telas.Length + 1];
        mons[0] = "Principal";
        for (int i = 0; i < telas.Length; i++)
            mons[i + 1] = "Monitor " + (i + 1) + " (" + telas[i].Bounds.Width + " × " + telas[i].Bounds.Height + ")";
        Opcoes(ref y, "Monitor", mons, delegate
        {
            for (int i = 0; i < telas.Length; i++) if (telas[i].DeviceName == ConfigClipe.Monitor) return i + 1;
            return 0;
        }, delegate(int i) { ConfigClipe.Monitor = i == 0 ? "" : telas[i - 1].DeviceName; }, null);

        Secao(ref y, "Som");
        Chave(ref y, "Som do PC (jogo, música, chamada)", delegate { return ConfigClipe.SomPc; },
              delegate(bool v) { ConfigClipe.SomPc = v; Mudou(); });
        Chave(ref y, "Microfone", delegate { return ConfigClipe.Microfone; },
              delegate(bool v) { ConfigClipe.Microfone = v; Mudou(); });

        Secao(ref y, "Outros");
        Chave(ref y, "Mostrar o cursor do mouse", delegate { return ConfigClipe.MostrarCursor; },
              delegate(bool v) { ConfigClipe.MostrarCursor = v; Mudou(); });

        Texto(x0, y, xv - x0 - 10, 34, "Pasta dos clipes", Tema.Normal, Tema.Texto);
        Label pasta = Texto(xv, y, 480, 34, "", Tema.Pequena, Tema.Suave);
        pasta.AutoEllipsis = true;
        pasta.Cursor = Cursors.Hand;
        pasta.MouseEnter += delegate { pasta.ForeColor = Tema.Destaque; };
        pasta.MouseLeave += delegate { pasta.ForeColor = Tema.Suave; };
        pasta.MouseDown += delegate { abrindo = true; App.AbrirPasta(ConfigClipe.Pasta); Close(); };
        Label mudar = Botao(xv + 490, y, "Mudar...");
        mudar.MouseDown += delegate { EscolherPasta(); };
        Label padrao = Botao(mudar.Right + 6, y, "Padrão");
        padrao.MouseDown += delegate { ConfigClipe.Pasta = ConfigClipe.PastaPadrao; pastaClipes = ConfigClipe.Pasta; ConfigClipe.Salvar(); Carregar(); AtualizarReplay(); };
        atualizar.Add(delegate { pasta.Text = ConfigClipe.Pasta; padrao.Visible = ConfigClipe.Pasta != ConfigClipe.PastaPadrao; });
        y += 44;
        Nota(ref y, delegate
        {
            return "O replay ocupa até " + ConfigClipe.EspacoAnel() + " MB do disco, sempre reaproveitados (" + ConfigClipe.PastaAnel + ")";
        }, null);

        Texto(x0, y, xv - x0 - 10, 34, "ffmpeg", Tema.Normal, Tema.Texto);
        Label ff = Texto(xv, y, 480, 34, "", Tema.Pequena, Tema.Suave);
        ff.AutoEllipsis = true;
        Label baixar = Botao(xv + 490, y, "Baixar o ffmpeg (115 MB)");
        baixar.MouseDown += delegate { Replay.BaixarFfmpeg(); };
        atualizar.Add(delegate
        {
            string c = Ffmpeg.Caminho;
            if (Replay.ProgressoDownload >= 0) ff.Text = "Baixando... " + Replay.ProgressoDownload + "%";
            else ff.Text = c ?? "Não encontrado. O replay precisa dele para gravar a tela.";
            ff.ForeColor = c == null && Replay.ProgressoDownload < 0 ? Tema.Perigo : Tema.Suave;
            baixar.Visible = c == null && Replay.ProgressoDownload < 0;
        });
        y += 44;

        Texto(x0, y + 20, 10, 20, "", Tema.Pequena, Tema.Suave);   // margem no fim da rolagem
    }

    // ---- Atalhos dos clipes: clique na caixa e aperte a combinacao ----
    static readonly int[] AtalhosDaGaleria = { Config.SalvarClipe, Config.Gravar, Config.DesenharNaTela, Config.AbrirGaleria, Config.AlternarReplay };
    readonly Label[] caixasAtalho = new Label[AtalhosDaGaleria.Length];

    void SecaoAtalhos(ref int y)
    {
        Secao(ref y, "Atalhos");
        for (int i = 0; i < AtalhosDaGaleria.Length; i++)
        {
            int acao = AtalhosDaGaleria[i];
            Texto(x0, y, xv - x0 - 10, 34, Config.NomesAcoes[acao], Tema.Normal, Tema.Texto);
            Label caixa = Texto(xv, y, 280, 34, "", Tema.Negrito, Tema.Texto);
            caixa.BackColor = Tema.Campo;
            caixa.TextAlign = ContentAlignment.MiddleCenter;
            caixa.Cursor = nucleo != null ? Cursors.Hand : Cursors.Default;
            caixa.MouseEnter += delegate { if (gravandoAtalho != acao) caixa.BackColor = Tema.CampoSob; };
            caixa.MouseLeave += delegate { caixa.BackColor = Tema.Campo; };
            caixa.MouseDown += delegate { ComecarAtalho(acao); };
            dicas.SetToolTip(caixa, "Clique e aperte a nova combinação");
            caixasAtalho[i] = caixa;
            y += 42;
        }
        atualizar.Add(MostrarAtalhos);
        msgAtalho = Texto(xv, y - 4, LarguraNota, 22,
            "Clique numa caixa e aperte a combinação" + Tema.Ponto + "Esc cancela" + Tema.Ponto + "Backspace remove",
            Tema.Pequena, Tema.Suave);
        y += 24;
        Label restaurar = Botao(xv, y, "Restaurar os padrões (Alt + F10, Alt + F9, Alt + Z, Alt + Shift + F10)");
        restaurar.MouseDown += delegate
        {
            PararAtalho();
            foreach (int a in AtalhosDaGaleria) Config.Atalhos[a] = Config.Padrao[a];
            // Se algum outro atalho ja usava a mesma combinacao, ele fica sem
            for (int j = 0; j < Config.Atalhos.Length; j++)
                if (Array.IndexOf(AtalhosDaGaleria, j) < 0)
                    foreach (int a in AtalhosDaGaleria)
                        if (Config.Atalhos[j].Igual(Config.Atalhos[a])) Config.Atalhos[j] = new Atalho(0, 0);
            SalvarAtalhos("Atalhos padrão restaurados.", false);
        };
        y += 48;
    }

    void MostrarAtalhos()
    {
        for (int i = 0; i < AtalhosDaGaleria.Length; i++)
        {
            if (caixasAtalho[i] == null) continue;
            int acao = AtalhosDaGaleria[i];
            if (acao == gravandoAtalho) { caixasAtalho[i].Text = "Aperte as teclas..."; caixasAtalho[i].ForeColor = Tema.Destaque; continue; }
            Atalho a = Config.Atalhos[acao];
            caixasAtalho[i].Text = a.ToString();
            caixasAtalho[i].ForeColor = a.Vazio ? Tema.Suave : Tema.Texto;
        }
    }

    void ComecarAtalho(int acao)
    {
        if (nucleo == null) return;
        gravandoAtalho = acao;
        nucleo.Gravando = true;
        Mensagem("", false);
        MostrarAtalhos();
    }

    void PararAtalho()
    {
        gravandoAtalho = -1;
        if (nucleo != null) nucleo.Gravando = false;
        MostrarAtalhos();
    }

    void Mensagem(string t, bool erro)
    {
        if (msgAtalho == null) return;
        msgAtalho.Text = t;
        msgAtalho.ForeColor = erro ? Tema.Perigo : Tema.Sucesso;
    }

    // Vem do gancho de teclado (que esconde a tecla do resto do Windows)
    void TeclaGravada(Atalho a)
    {
        if (gravandoAtalho < 0 || IsDisposed) return;
        int i = gravandoAtalho;
        if (a.Vk == 0x1B && a.Mods == 0) { PararAtalho(); return; }                          // Esc
        if (a.Vk == 0x08 && a.Mods == 0) { Config.Atalhos[i] = new Atalho(0, 0); SalvarAtalhos("Atalho removido.", false); return; }
        string problema = Config.ProblemaDoAtalho(i, a);
        if (problema != null) { PararAtalho(); Mensagem(problema, true); return; }
        Config.Atalhos[i] = a;
        SalvarAtalhos("Salvo: " + Config.NomesAcoes[i] + " = " + a, false);
    }

    void SalvarAtalhos(string msg, bool erro)
    {
        gravandoAtalho = -1;
        if (nucleo != null) { nucleo.Gravando = false; nucleo.RegistrarReservas(); }
        Config.Salvar();
        AtualizarReplay();
        Mensagem(msg, erro);
    }

    void EscolherPasta()
    {
        dialogo = true;
        try
        {
            using (FolderBrowserDialog f = new FolderBrowserDialog())
            {
                f.Description = "Onde salvar os clipes";
                f.SelectedPath = ConfigClipe.Pasta;
                if (f.ShowDialog(this) == DialogResult.OK && f.SelectedPath.Length > 0)
                {
                    ConfigClipe.Pasta = f.SelectedPath;
                    pastaClipes = ConfigClipe.Pasta;
                    ConfigClipe.Salvar();
                    Carregar();
                }
            }
        }
        finally { dialogo = false; }
        Activate();
        AtualizarReplay();
    }

    // ---- Teclado e ciclo de vida ----
    protected override bool ProcessCmdKey(ref Message msg, Keys k)
    {
        if (k == Keys.Escape)
        {
            if (emConfig) MostrarConfig(false);
            else if (grade.Marcadas > 0) grade.LimparSelecao();
            else Close();
            return true;
        }
        if (!emConfig)
        {
            switch (k)
            {
                case Keys.Control | Keys.A: grade.SelecionarTudo(); return true;
                case Keys.Control | Keys.C: if (grade.Marcadas > 0) Copiar(grade.Selecionadas()); return true;
                case Keys.Delete:           if (grade.Marcadas > 0) Excluir(grade.Selecionadas(), false); return true;
                case Keys.Shift | Keys.Delete: if (grade.Marcadas > 0) Excluir(grade.Selecionadas(), true); return true;
                case Keys.PageDown: grade.Rolar(grade.Height - 120); return true;
                case Keys.PageUp:   grade.Rolar(-(grade.Height - 120)); return true;
                case Keys.Down:     grade.Rolar(120); return true;
                case Keys.Up:       grade.Rolar(-120); return true;
                case Keys.Home:     grade.Rolar(-1000000000); return true;
                case Keys.End:      grade.Rolar(1000000000); return true;
                case Keys.F5:       Carregar(); return true;
            }
        }
        return base.ProcessCmdKey(ref msg, k);
    }

    // Clicou em outro monitor ou trocou de janela: fecha, como a da NVIDIA
    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (dialogo || abrindo || FicarAberta) return;
        BeginInvoke((MethodInvoker)delegate
        {
            if (!IsDisposed && !dialogo && !abrindo && Form.ActiveForm != this) Close();
        });
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        Replay.Mudou -= AtualizarReplay;
        if (nucleo != null)
        {
            nucleo.TeclaGravada -= TeclaGravada;
            if (gravandoAtalho >= 0) nucleo.Gravando = false;
        }
        if (Atual == this) Atual = null;
        grade.Parar();
        foreach (Midia m in todas)
            if (m.Mini != null) { m.Mini.Dispose(); m.Mini = null; }
        if (!abrindo && anterior != IntPtr.Zero) Nativo.SetForegroundWindow(anterior);
        dicas.Dispose();
        base.OnFormClosed(e);
        App.Aparar();
    }
}


// ---------------------------------------------------------------------
// 9c. PLAYER DE MUSICA (v2.5)
// ---------------------------------------------------------------------
// Sem navegador (o dono nao quer nada do Edge no PC, 02/12/2026): a busca e
// o mix vem da API interna do YouTube Music, o audio e baixado pelo yt-dlp
// para um cache, o ffmpeg decodifica e o som sai direto pelo waveOut.
// Gasta poucos MB: nada de motor de pagina, video ou anuncio.

// Leitor de JSON pequeno: objeto = Dictionary, lista = List, numero = double
static class Json
{
    public static object Ler(string s)
    {
        int i = 0;
        return Valor(s, ref i);
    }

    static void Pular(string s, ref int i) { while (i < s.Length && s[i] <= ' ') i++; }
    static bool Comeca(string s, int i, string p) { return string.CompareOrdinal(s, i, p, 0, p.Length) == 0; }

    static object Valor(string s, ref int i)
    {
        Pular(s, ref i);
        char c = s[i];
        if (c == '{')
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            i++; Pular(s, ref i);
            if (s[i] == '}') { i++; return d; }
            while (true)
            {
                Pular(s, ref i);
                string k = Texto(s, ref i);
                Pular(s, ref i);
                if (s[i] != ':') throw new FormatException("JSON: faltou ':' em " + i);
                i++;
                d[k] = Valor(s, ref i);
                Pular(s, ref i);
                if (s[i] == ',') { i++; continue; }
                if (s[i] == '}') { i++; return d; }
                throw new FormatException("JSON: objeto quebrado em " + i);
            }
        }
        if (c == '[')
        {
            List<object> l = new List<object>();
            i++; Pular(s, ref i);
            if (s[i] == ']') { i++; return l; }
            while (true)
            {
                l.Add(Valor(s, ref i));
                Pular(s, ref i);
                if (s[i] == ',') { i++; continue; }
                if (s[i] == ']') { i++; return l; }
                throw new FormatException("JSON: lista quebrada em " + i);
            }
        }
        if (c == '"') return Texto(s, ref i);
        if (Comeca(s, i, "true")) { i += 4; return true; }
        if (Comeca(s, i, "false")) { i += 5; return false; }
        if (Comeca(s, i, "null")) { i += 4; return null; }
        int ini = i;
        while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
        if (i == ini) throw new FormatException("JSON: valor estranho em " + i);
        double n;
        double.TryParse(s.Substring(ini, i - ini), NumberStyles.Float, CultureInfo.InvariantCulture, out n);
        return n;
    }

    static string Texto(string s, ref int i)
    {
        if (s[i] != '"') throw new FormatException("JSON: esperava texto em " + i);
        i++;
        StringBuilder sb = new StringBuilder();
        while (i < s.Length)
        {
            char c = s[i++];
            if (c == '"') return sb.ToString();
            if (c != '\\') { sb.Append(c); continue; }
            char e = s[i++];
            switch (e)
            {
                case 'n': sb.Append('\n'); break;
                case 't': sb.Append('\t'); break;
                case 'r': sb.Append('\r'); break;
                case 'b': sb.Append('\b'); break;
                case 'f': sb.Append('\f'); break;
                case 'u': sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16)); i += 4; break;
                default: sb.Append(e); break;
            }
        }
        throw new FormatException("JSON: texto sem fim");
    }

    public static string Aspas(string s)
    {
        StringBuilder sb = new StringBuilder(s.Length + 2);
        sb.Append('"');
        foreach (char c in s)
        {
            if (c == '"' || c == '\\') sb.Append('\\').Append(c);
            else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
            else sb.Append(c);
        }
        return sb.Append('"').ToString();
    }

    // Todos os objetos com essa chave, em qualquer profundidade
    public static void Achar(object o, string chave, List<Dictionary<string, object>> saida)
    {
        Dictionary<string, object> d = o as Dictionary<string, object>;
        if (d != null)
        {
            foreach (KeyValuePair<string, object> kv in d)
            {
                if (kv.Key == chave)
                {
                    Dictionary<string, object> x = kv.Value as Dictionary<string, object>;
                    if (x != null) saida.Add(x);
                }
                else Achar(kv.Value, chave, saida);
            }
            return;
        }
        List<object> l = o as List<object>;
        if (l != null) foreach (object x in l) Achar(x, chave, saida);
    }

    // Caminho como "flexColumns.0.text.runs"; null se nao existir
    public static object Ir(object o, string caminho)
    {
        foreach (string p in caminho.Split('.'))
        {
            if (o == null) return null;
            Dictionary<string, object> d = o as Dictionary<string, object>;
            if (d != null) { object v; o = d.TryGetValue(p, out v) ? v : null; continue; }
            List<object> l = o as List<object>;
            int n;
            if (l != null && int.TryParse(p, out n)) { o = n >= 0 && n < l.Count ? l[n] : null; continue; }
            return null;
        }
        return o;
    }

    // Junta os "text" de uma lista de "runs" do YouTube
    public static string Runs(object runs)
    {
        List<object> l = runs as List<object>;
        if (l == null) return "";
        StringBuilder sb = new StringBuilder();
        foreach (object r in l)
        {
            string t = Ir(r, "text") as string;
            if (t != null) sb.Append(t);
        }
        return sb.ToString().Trim();
    }
}

// Uma musica (da busca, da fila ou das favoritas)
class Faixa
{
    public string Id = "", Titulo = "", Artista = "", Album = "", Duracao = "", Capa = "";

    public string Info
    {
        get
        {
            List<string> p = new List<string>();
            if (Artista.Length > 0) p.Add(Artista);
            if (Album.Length > 0 && Album != Titulo) p.Add(Album);
            if (Duracao.Length > 0) p.Add(Duracao);
            return string.Join(" • ", p.ToArray());
        }
    }

    public string Link { get { return "https://www.youtube.com/watch?v=" + Id; } }
    public int Segundos { get { return LerTempo(Duracao); } }

    // O id vai para a linha de comando do yt-dlp: so aceita o formato do YouTube
    public static bool IdValido(string id)
    {
        if (id == null || id.Length != 11) return false;
        foreach (char c in id)
            if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '-' || c == '_')) return false;
        return true;
    }

    // "5:24" ou "1:02:03" -> segundos (0 = nao e tempo)
    public static int LerTempo(string d)
    {
        if (string.IsNullOrEmpty(d) || d.IndexOf(':') < 0) return 0;
        int total = 0;
        foreach (string p in d.Split(':'))
        {
            int n;
            if (!int.TryParse(p, out n) || n < 0) return 0;
            total = total * 60 + n;
        }
        return total;
    }

    public static string Tempo(double s)
    {
        int t = (int)Math.Max(0, s);
        return t >= 3600 ? (t / 3600) + ":" + (t / 60 % 60).ToString("00") + ":" + (t % 60).ToString("00")
                         : (t / 60) + ":" + (t % 60).ToString("00");
    }

    // "Matuê • 333 • 5:24" (busca) ou "Matuê • 333 • 2024" (mix)
    public void LerLinha(string linha)
    {
        List<string> resto = new List<string>();
        foreach (string x in (linha ?? "").Split(new[] { "•" }, StringSplitOptions.RemoveEmptyEntries))
        {
            string p = x.Trim();
            if (p.Length == 0) continue;
            if (LerTempo(p) > 0) { if (Duracao.Length == 0) Duracao = p; continue; }
            int ano;
            if (p.Length == 4 && int.TryParse(p, out ano)) continue;
            string m = p.ToLowerInvariant();
            if (m.Contains("visualiza") || m.Contains("views") || m.Contains("curtida") || m.Contains("likes") ||
                m.Contains("tocou") || m.Contains("plays") || m.Contains("reprodu")) continue;
            if (resto.Count == 0 && (m == "música" || m == "song" || m == "vídeo" || m == "video" || m == "single")) continue;
            resto.Add(p);
        }
        if (resto.Count > 0) Artista = resto[0];
        if (resto.Count > 1) Album = resto[1];
    }

    static string Limpo(string s) { return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }

    public string Linha()
    {
        return Limpo(Id) + "\t" + Limpo(Titulo) + "\t" + Limpo(Artista) + "\t" + Limpo(Album) + "\t" + Limpo(Duracao) + "\t" + Limpo(Capa);
    }

    public static Faixa DaLinha(string l)
    {
        string[] p = (l ?? "").Split('\t');
        if (p.Length < 2 || !IdValido(p[0])) return null;
        Faixa f = new Faixa();
        f.Id = p[0];
        f.Titulo = p[1];
        if (p.Length > 2) f.Artista = p[2];
        if (p.Length > 3) f.Album = p[3];
        if (p.Length > 4) f.Duracao = p[4];
        if (p.Length > 5) f.Capa = p[5];
        return f;
    }

    public Faixa Copia() { return DaLinha(Linha()); }
}

static class Rede
{
    public const string Navegador = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36";
    static bool pronta;

    public static void Preparar()
    {
        if (pronta) return;
        pronta = true;
        System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072;   // TLS 1.2
        System.Net.ServicePointManager.Expect100Continue = false;   // POST sem esperar o "100 continue"
        if (System.Net.ServicePointManager.DefaultConnectionLimit < 8) System.Net.ServicePointManager.DefaultConnectionLimit = 8;
    }

    public static System.Net.HttpWebRequest Pedido(string url)
    {
        Preparar();
        System.Net.HttpWebRequest r = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
        r.UserAgent = Navegador;
        r.AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate;
        r.Timeout = 15000;
        r.ReadWriteTimeout = 15000;
        return r;
    }

    public static string Texto(string url)
    {
        System.Net.HttpWebRequest r = Pedido(url);
        using (System.Net.WebResponse resp = r.GetResponse())
        using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            return sr.ReadToEnd();
    }
}

// API interna do YouTube Music (a mesma que o site usa): busca e mix
static class YtMusica
{
    const string VersaoCliente = "1.20251124.01.00";
    const string SoMusicas = "EgWKAQIIAWoKEAkQBRAKEAMQBA%3D%3D";   // filtro "Músicas" da busca

    const string VersaoYoutube = "2.20251124.01.00";
    const string SoVideos = "EgIQAQ%3D%3D";   // filtro "Vídeos" da busca do YouTube normal

    static string Chamar(string ponto, string corpo) { return Chamar("music.youtube.com", "WEB_REMIX", VersaoCliente, ponto, corpo); }

    static string Chamar(string site, string cliente, string versao, string ponto, string corpo)
    {
        string tudo = "{\"context\":{\"client\":{\"clientName\":\"" + cliente + "\",\"clientVersion\":\"" + versao +
                      "\",\"hl\":\"pt\",\"gl\":\"BR\"}}," + corpo + "}";
        System.Net.HttpWebRequest r = Rede.Pedido("https://" + site + "/youtubei/v1/" + ponto + "?prettyPrint=false");
        r.Method = "POST";
        r.ContentType = "application/json";
        r.Headers["Origin"] = "https://" + site;
        byte[] b = Encoding.UTF8.GetBytes(tudo);
        using (Stream s = r.GetRequestStream()) s.Write(b, 0, b.Length);
        using (System.Net.WebResponse resp = r.GetResponse())
        using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            return sr.ReadToEnd();
    }

    static string Capa(object lista)
    {
        List<object> l = lista as List<object>;
        if (l == null || l.Count == 0) return "";
        string url = Json.Ir(l[l.Count - 1], "url") as string ?? "";
        if (!url.StartsWith("https://")) return "";
        return System.Text.RegularExpressions.Regex.Replace(url, "=w\\d+-h\\d+", "=w120-h120");
    }

    static void Juntar(List<Faixa> r, HashSet<string> ja, Faixa f)
    {
        if (!Faixa.IdValido(f.Id) || f.Titulo.Length == 0 || !ja.Add(f.Id)) return;
        r.Add(f);
    }

    public static List<Faixa> Buscar(string q)
    {
        object o = Json.Ler(Chamar("search", "\"query\":" + Json.Aspas(q) + ",\"params\":\"" + SoMusicas + "\""));
        List<Dictionary<string, object>> itens = new List<Dictionary<string, object>>();
        Json.Achar(o, "musicResponsiveListItemRenderer", itens);
        List<Faixa> r = new List<Faixa>();
        HashSet<string> ja = new HashSet<string>();
        foreach (Dictionary<string, object> it in itens)
        {
            Faixa f = new Faixa();
            f.Id = Json.Ir(it, "playlistItemData.videoId") as string
                ?? Json.Ir(it, "flexColumns.0.musicResponsiveListItemFlexColumnRenderer.text.runs.0.navigationEndpoint.watchEndpoint.videoId") as string;
            f.Titulo = Json.Runs(Json.Ir(it, "flexColumns.0.musicResponsiveListItemFlexColumnRenderer.text.runs"));
            f.LerLinha(Json.Runs(Json.Ir(it, "flexColumns.1.musicResponsiveListItemFlexColumnRenderer.text.runs")));
            f.Capa = Capa(Json.Ir(it, "thumbnail.musicThumbnailRenderer.thumbnail.thumbnails"));
            Juntar(r, ja, f);
        }
        return r;
    }

    // v2.7.1 (10/12/2026): video do YouTube com trava de idade (+18) so toca com
    // login. A faixa oficial da mesma musica no YouTube Music costuma nao ter a
    // trava (ex.: "XXXTENTACION - Fuck Love (Audio)" travado, "Fuck Love" livre).
    // Acha essa faixa: titulo limpo contido na busca e duracao parecida.
    public static Faixa MesmaMusica(Faixa f)
    {
        string titulo = LimparTitulo(f.Titulo);
        string q = titulo;
        if (f.Artista.Length > 0 && Normal(titulo).IndexOf(Normal(f.Artista)) < 0) q = f.Artista + " " + titulo;
        return Escolher(Normal(q), f.Segundos, Buscar(q), f.Id);
    }

    // Separado da busca para o teste conferir sem internet
    public static Faixa Escolher(string alvo, int segundos, List<Faixa> candidatas, string idOriginal)
    {
        Faixa melhor = null;
        int maior = 0;
        foreach (Faixa c in candidatas)
        {
            if (c.Id == idOriginal) continue;
            string t = Normal(LimparTitulo(c.Titulo));
            if (t.Length < 3 || (" " + alvo + " ").IndexOf(" " + t + " ") < 0) continue;   // palavra inteira
            int s = c.Segundos;
            if (segundos > 0 && s > 0 && Math.Abs(segundos - s) > 25) continue;   // outra versao
            if (t.Length > maior) { maior = t.Length; melhor = c; }
        }
        return melhor;
    }

    // "XXXTENTACION - Fuck Love (Audio) (feat. Trippie Redd) [Official]" -> "XXXTENTACION - Fuck Love"
    public static string LimparTitulo(string t)
    {
        t = System.Text.RegularExpressions.Regex.Replace(t ?? "", @"\s*[\(\[][^\)\]]*[\)\]]", " ");
        t = System.Text.RegularExpressions.Regex.Replace(t, @"\s+(feat\.?|ft\.?|part\.?)\s.*$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return t.Trim();
    }

    // minusculas, sem acento, so letras e numeros separados por um espaco
    public static string Normal(string s)
    {
        StringBuilder b = new StringBuilder();
        foreach (char c in (s ?? "").Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) b.Append(char.ToLowerInvariant(c));
            else if (b.Length > 0 && b[b.Length - 1] != ' ') b.Append(' ');
        }
        return b.ToString().Trim();
    }

    // Busca no YouTube normal (versoes ao vivo, covers, remixes, mixes de
    // funk...), so videos com duracao: transmissao ao vivo nunca termina de baixar
    public static List<Faixa> BuscarYoutube(string q)
    {
        object o = Json.Ler(Chamar("www.youtube.com", "WEB", VersaoYoutube, "search", "\"query\":" + Json.Aspas(q) + ",\"params\":\"" + SoVideos + "\""));
        List<Dictionary<string, object>> itens = new List<Dictionary<string, object>>();
        Json.Achar(o, "videoRenderer", itens);
        List<Faixa> r = new List<Faixa>();
        HashSet<string> ja = new HashSet<string>();
        foreach (Dictionary<string, object> it in itens)
        {
            string d = Json.Ir(it, "lengthText.simpleText") as string ?? "";
            if (Faixa.LerTempo(d) <= 0) continue;
            Faixa f = new Faixa();
            f.Id = Json.Ir(it, "videoId") as string;
            f.Titulo = Json.Runs(Json.Ir(it, "title.runs"));
            string canal = Json.Runs(Json.Ir(it, "ownerText.runs"));
            if (canal.Length == 0) canal = Json.Runs(Json.Ir(it, "longBylineText.runs"));
            foreach (string fim in new[] { " - Topic", " - Tópico" })
                if (canal.EndsWith(fim)) canal = canal.Substring(0, canal.Length - fim.Length);
            f.Artista = canal;
            f.Duracao = d;
            if (Faixa.IdValido(f.Id)) f.Capa = "https://i.ytimg.com/vi/" + f.Id + "/mqdefault.jpg";
            Juntar(r, ja, f);
        }
        return r;
    }

    // Fila do "next": o mix de uma musica (RDAMVM + id) ou uma playlist
    public static List<Faixa> Proximas(string video, string lista)
    {
        string corpo = "\"isAudioOnly\":true";
        if (video != null) corpo += ",\"videoId\":" + Json.Aspas(video);
        if (lista != null) corpo += ",\"playlistId\":" + Json.Aspas(lista);
        object o = Json.Ler(Chamar("next", corpo));
        List<Dictionary<string, object>> itens = new List<Dictionary<string, object>>();
        Json.Achar(o, "playlistPanelVideoRenderer", itens);
        List<Faixa> r = new List<Faixa>();
        HashSet<string> ja = new HashSet<string>();
        foreach (Dictionary<string, object> it in itens)
        {
            Faixa f = new Faixa();
            f.Id = Json.Ir(it, "videoId") as string;
            f.Titulo = Json.Runs(Json.Ir(it, "title.runs"));
            f.LerLinha(Json.Runs(Json.Ir(it, "longBylineText.runs")));
            string d = Json.Runs(Json.Ir(it, "lengthText.runs"));
            if (Faixa.LerTempo(d) > 0) f.Duracao = d;
            f.Capa = Capa(Json.Ir(it, "thumbnail.thumbnails"));
            Juntar(r, ja, f);
        }
        return r;
    }

    public static List<Faixa> Mix(string id) { return Proximas(id, "RDAMVM" + id); }

    // Link do YouTube ou do YouTube Music colado na busca
    public static bool LerLink(string t, out string video, out string lista)
    {
        video = null; lista = null;
        if (t.IndexOf("youtu", StringComparison.OrdinalIgnoreCase) < 0) return false;
        System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(t, "(?:[?&]v=|youtu\\.be/|/shorts/|/embed/)([A-Za-z0-9_-]{11})");
        if (m.Success) video = m.Groups[1].Value;
        System.Text.RegularExpressions.Match l = System.Text.RegularExpressions.Regex.Match(t, "[?&]list=([A-Za-z0-9_-]+)");
        if (l.Success) lista = l.Groups[1].Value;
        return video != null || lista != null;
    }
}

// O yt-dlp (programa livre que baixa o audio do YouTube), na versao em pasta:
// abre em 0,4 s, contra varios segundos do .exe unico, que se descompacta toda vez
static class YtDlp
{
    public static string Pasta = Path.Combine(ConfigClipe.Local, "yt-dlp");
    const string Repo = "https://github.com/yt-dlp/yt-dlp/releases";
    public static volatile int Progresso = -1;   // instalando: 0 a 100
    static readonly object trava = new object();
    static int rodando;                          // processos abertos (nao troca a pasta com eles abertos)

    public static string Caminho
    {
        get
        {
            string p = Path.Combine(Pasta, "yt-dlp.exe");
            if (File.Exists(p)) return p;
            foreach (string d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                if (d.Trim().Length > 0)
                    try { string c = Path.Combine(d.Trim().Trim('"'), "yt-dlp.exe"); if (File.Exists(c)) return c; } catch { }
            return null;
        }
    }

    // O YouTube pede um motor de JavaScript para alguns formatos. Sem ele o
    // yt-dlp ainda acha o audio (testado em 02/12/2026); com falha, tenta com ele.
    static string MotorJs()
    {
        List<string> c = new List<string>();
        foreach (string d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            if (d.Trim().Length > 0)
                try { c.Add(Path.Combine(d.Trim().Trim('"'), "deno.exe")); c.Add(Path.Combine(d.Trim().Trim('"'), "node.exe")); } catch { }
        c.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "ferramentas", "node", "node.exe"));
        foreach (string f in c)
            if (File.Exists(f)) return (f.EndsWith("deno.exe", StringComparison.OrdinalIgnoreCase) ? "deno:" : "node:") + f;
        return null;
    }

    // Codigo de saida; -1 = passou do tempo, -2 = sem yt-dlp, -3 = cancelado
    public static int Rodar(string args, int msMax, Func<bool> cancelar, out string saida, out string erro)
    {
        saida = ""; erro = "";
        string exe = Caminho;
        if (exe == null) { erro = "o yt-dlp não está instalado"; return -2; }
        StringBuilder so = new StringBuilder(), se = new StringBuilder();
        using (Process p = new Process())
        {
            p.StartInfo = new ProcessStartInfo(exe, args);
            p.StartInfo.UseShellExecute = false;
            p.StartInfo.CreateNoWindow = true;
            p.StartInfo.RedirectStandardOutput = true;
            p.StartInfo.RedirectStandardError = true;
            p.StartInfo.StandardOutputEncoding = Encoding.UTF8;
            p.StartInfo.StandardErrorEncoding = Encoding.UTF8;
            p.StartInfo.EnvironmentVariables["PYTHONUTF8"] = "1";
            p.StartInfo.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (so) if (so.Length < 200000) so.AppendLine(e.Data); };
            p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (se) if (se.Length < 20000) se.AppendLine(e.Data); };
            lock (trava) { p.Start(); rodando++; }
            try
            {
                Trabalho.Prender(p);
                try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                Stopwatch relogio = Stopwatch.StartNew();
                bool terminou, cancelou = false;
                while (!(terminou = p.WaitForExit(150)))
                {
                    if (cancelar != null && cancelar()) { cancelou = true; break; }
                    if (relogio.ElapsedMilliseconds > msMax) break;
                }
                if (!terminou) try { p.Kill(); } catch { }
                p.WaitForExit(3000);
                lock (so) saida = so.ToString();
                lock (se) erro = Resumo(se.ToString());
                if (cancelou) return -3;
                return terminou ? p.ExitCode : -1;
            }
            finally { lock (trava) rodando--; }
        }
    }

    // "ERROR: [youtube] abc: Video unavailable" -> "Video unavailable"
    static string Resumo(string s)
    {
        string achado = null;
        foreach (string l0 in s.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string l = l0.Trim();
            if (l.StartsWith("ERROR:")) achado = l.Substring(6).Trim();
            else if (achado == null && l.Length > 0 && !l.StartsWith("WARNING")) achado = l;
        }
        if (achado == null) return "";
        while (achado.StartsWith("[") && achado.IndexOf(']') > 0) achado = achado.Substring(achado.IndexOf(']') + 1).Trim();
        int dois = achado.IndexOf(": ");
        if (dois == 11 && Faixa.IdValido(achado.Substring(0, 11))) achado = achado.Substring(13);
        return achado.Length > 160 ? achado.Substring(0, 160) + "..." : achado;
    }

    // Arquivo ja baixado (sem os .part de download pela metade)
    public static string NoCache(string pasta, string id)
    {
        try
        {
            if (!Directory.Exists(pasta)) return null;
            foreach (string f in Directory.GetFiles(pasta, id + ".*"))
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext == ".part" || ext == ".ytdl" || ext == ".temp" || ext == ".tmp") continue;
                if (Path.GetFileNameWithoutExtension(f) != id) continue;
                FileInfo fi = new FileInfo(f);
                if (fi.Length < 10000) continue;
                try { fi.LastWriteTimeUtc = DateTime.UtcNow; } catch { }   // usado agora: fica no cache
                return f;
            }
        }
        catch { }
        return null;
    }

    public static string BaixarAudio(Faixa f, string pasta, Func<bool> cancelar, out string erro)
    {
        erro = null;
        if (!Faixa.IdValido(f.Id)) { erro = "música inválida"; return null; }
        string pronto = NoCache(pasta, f.Id);
        if (pronto != null) return pronto;
        Directory.CreateDirectory(pasta);
        string args = "-f bestaudio/best --no-playlist --no-mtime --no-progress --no-warnings " +
                      "--cache-dir " + Ffmpeg.Aspas(Path.Combine(ConfigClipe.Local, "yt-dlp-cache")) + " " +
                      "-o " + Ffmpeg.Aspas(Path.Combine(pasta, "%(id)s.%(ext)s")) + " --print after_move:filepath ";
        string url = " https://www.youtube.com/watch?v=" + f.Id;   // serve para musica e para video comum
        string saida, err;
        int r = Rodar(args + url, 120000, cancelar, out saida, out err);
        if (r == -3) { erro = "cancelado"; return null; }
        if (r != 0 && r != -2)
        {
            string js = MotorJs();
            if (js != null)
            {
                string err2;
                r = Rodar(args + "--js-runtimes " + Ffmpeg.Aspas(js) + url, 120000, cancelar, out saida, out err2);
                if (r == -3) { erro = "cancelado"; return null; }
                if (err2.Length > 0) err = err2;
            }
        }
        pronto = NoCache(pasta, f.Id);
        if (pronto != null) return pronto;
        erro = err.Length > 0 ? err : "o yt-dlp saiu com erro " + r;
        return null;
    }

    // "Sign in to confirm your age" / "age-restricted": o video e +18 no YouTube
    public static bool TravaDeIdade(string erro)
    {
        if (string.IsNullOrEmpty(erro)) return false;
        string e = erro.ToLowerInvariant();
        return e.Contains("confirm your age") || e.Contains("age-restricted") || e.Contains("age restricted") || e.Contains("inappropriate for some users");
    }

    // Reserva da busca, se a API do YouTube Music mudar
    public static List<Faixa> Buscar(string q)
    {
        string limpo = q.Replace("\"", " ").Replace("\\", " ").Trim();
        string saida, erro;
        int r = Rodar("--flat-playlist --no-warnings --print \"%(id)s\t%(title)s\t%(duration)s\t%(channel)s\" " +
                      Ffmpeg.Aspas("ytsearch15:" + limpo), 40000, null, out saida, out erro);
        if (r != 0) throw new Exception(erro.Length > 0 ? erro : "a busca do yt-dlp falhou (" + r + ")");
        List<Faixa> l = new List<Faixa>();
        foreach (string linha in saida.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string[] p = linha.Split('\t');
            if (p.Length < 4 || !Faixa.IdValido(p[0])) continue;
            Faixa f = new Faixa();
            f.Id = p[0]; f.Titulo = p[1];
            double s;
            if (double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out s) && s > 0) f.Duracao = Faixa.Tempo(s);
            if (p[3] != "NA") f.Artista = p[3];
            f.Capa = "https://i.ytimg.com/vi/" + f.Id + "/mqdefault.jpg";
            l.Add(f);
        }
        return l;
    }

    // ---- Instalar e atualizar (pacote oficial do GitHub, com o hash conferido) ----
    static string ArqVersao { get { return Path.Combine(Pasta, "versao.txt"); } }

    public static string VersaoInstalada()
    {
        try { if (File.Exists(ArqVersao)) return File.ReadAllText(ArqVersao).Trim(); } catch { }
        if (Caminho == null) return null;
        string saida, erro;
        if (Rodar("--version", 15000, null, out saida, out erro) != 0) return null;
        string v = saida.Trim();
        try { if (v.Length > 0 && File.Exists(Path.Combine(Pasta, "yt-dlp.exe"))) File.WriteAllText(ArqVersao, v); } catch { }
        return v;
    }

    // "2026.11.23": o GitHub redireciona /latest para /tag/<versao>
    public static string UltimaVersao()
    {
        System.Net.HttpWebRequest r = Rede.Pedido(Repo + "/latest");
        r.Method = "HEAD";
        r.AllowAutoRedirect = false;
        System.Net.HttpWebResponse resp;
        try { resp = (System.Net.HttpWebResponse)r.GetResponse(); }
        catch (System.Net.WebException ex) { resp = ex.Response as System.Net.HttpWebResponse; if (resp == null) throw; }
        using (resp)
        {
            string loc = resp.Headers["Location"] ?? "";
            int i = loc.LastIndexOf("/tag/");
            if (i < 0) throw new Exception("não achei a versão nova do yt-dlp");
            return loc.Substring(i + 5).Trim();
        }
    }

    public static void Instalar(Action<int> progresso, Action<string> fim)
    {
        if (Progresso >= 0) return;
        Progresso = 0;
        Thread t = new Thread(delegate()
        {
            string zip = Path.Combine(Path.GetTempPath(), "TrajadoTools-yt-dlp.zip");
            string novo = Pasta + ".novo";
            string erro = null;
            try
            {
                string versao = UltimaVersao();
                string baseUrl = Repo + "/download/" + versao + "/";
                using (System.Net.WebResponse resp = Rede.Pedido(baseUrl + "yt-dlp_win.zip").GetResponse())
                using (Stream s = resp.GetResponseStream())
                using (FileStream fz = File.Create(zip))
                {
                    long total = resp.ContentLength, lido = 0;
                    byte[] buf = new byte[81920];
                    int n, ultimo = -1;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        fz.Write(buf, 0, n);
                        lido += n;
                        int pct = total > 0 ? (int)(lido * 95 / total) : 0;
                        if (pct != ultimo) { ultimo = pct; Progresso = pct; if (progresso != null) progresso(pct); }
                    }
                }

                string somas = Rede.Texto(baseUrl + "SHA2-256SUMS");
                string esperado = null;
                foreach (string l in somas.Split('\n'))
                    if (l.Trim().EndsWith(" yt-dlp_win.zip")) esperado = l.Trim().Split(' ')[0].ToLowerInvariant();
                string real;
                using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                using (FileStream fz = File.OpenRead(zip))
                    real = BitConverter.ToString(sha.ComputeHash(fz)).Replace("-", "").ToLowerInvariant();
                if (esperado == null || esperado != real) throw new Exception("o pacote baixado não confere com o do site oficial");

                if (Directory.Exists(novo)) Directory.Delete(novo, true);
                Directory.CreateDirectory(novo);
                string raiz = Path.GetFullPath(novo) + Path.DirectorySeparatorChar;
                using (FileStream fz = File.OpenRead(zip))
                using (ZipArchive z = new ZipArchive(fz, ZipArchiveMode.Read))
                    foreach (ZipArchiveEntry e in z.Entries)
                    {
                        string destino = Path.GetFullPath(Path.Combine(novo, e.FullName));
                        if (!destino.StartsWith(raiz, StringComparison.OrdinalIgnoreCase)) continue;   // nunca fora da pasta
                        if (e.FullName.EndsWith("/") || e.Name.Length == 0) { Directory.CreateDirectory(destino); continue; }
                        Directory.CreateDirectory(Path.GetDirectoryName(destino));
                        using (Stream es = e.Open())
                        using (FileStream fo = File.Create(destino))
                            es.CopyTo(fo);
                    }
                if (!File.Exists(Path.Combine(novo, "yt-dlp.exe"))) throw new Exception("o yt-dlp.exe não veio no pacote");
                File.WriteAllText(Path.Combine(novo, "versao.txt"), versao);

                // Troca a pasta quando nenhum yt-dlp estiver aberto
                Stopwatch espera = Stopwatch.StartNew();
                while (true)
                {
                    lock (trava)
                    {
                        if (rodando == 0)
                        {
                            string velha = Pasta + ".velha";
                            if (Directory.Exists(velha)) try { Directory.Delete(velha, true); } catch { velha = Pasta + ".velha" + DateTime.Now.Ticks; }
                            if (Directory.Exists(Pasta)) Directory.Move(Pasta, velha);
                            Directory.Move(novo, Pasta);
                            try { if (Directory.Exists(velha)) Directory.Delete(velha, true); } catch { }
                            break;
                        }
                    }
                    if (espera.ElapsedMilliseconds > 120000) throw new Exception("o yt-dlp ficou ocupado");
                    Thread.Sleep(300);
                }
                if (progresso != null) progresso(100);
            }
            catch (Exception ex)
            {
                erro = ex.Message;
                App.Log("Erro ao instalar o yt-dlp: " + ex.Message);
                try { if (Directory.Exists(novo)) Directory.Delete(novo, true); } catch { }
            }
            finally { try { File.Delete(zip); } catch { } Progresso = -1; }
            if (fim != null) try { fim(erro); } catch { }
        });
        t.IsBackground = true;
        t.Start();
    }

    // O YouTube muda e o yt-dlp acompanha: confere a versao no maximo a cada 2 dias
    public static void VerificarAtualizacao(Action<string> atualizou)
    {
        if (Caminho == null || Progresso >= 0) return;
        if ((DateTime.Now - Musica.VerificadoYtDlp).TotalDays < 2) return;
        Musica.VerificadoYtDlp = DateTime.Now;
        Musica.SalvarEstado();
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                string tem = VersaoInstalada(), nova = UltimaVersao();
                if (tem == null || tem == nova || !File.Exists(Path.Combine(Pasta, "yt-dlp.exe"))) return;
                Instalar(null, delegate(string erro) { if (erro == null && atualizou != null) atualizou(nova); });
            }
            catch (Exception ex) { App.Log("Verificar yt-dlp: " + ex.Message); }
        });
    }
}

// Toca um arquivo de audio: ffmpeg decodifica para PCM e o waveOut toca.
// Uma por faixa (pular para outro ponto = fecha e abre outra).
class Reproducao
{
    public const int Taxa = 48000, PorSegundo = Taxa * 4, Pedaco = PorSegundo / 25;   // pedacos de 40 ms
    const int Buffers = 8;                                                             // 320 ms na placa
    const int Reserva = 100;                                                           // 4 s ja decodificados

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct FormatoOnda { public short wFormatTag, nChannels; public int nSamplesPerSec, nAvgBytesPerSec; public short nBlockAlign, wBitsPerSample, cbSize; }
    [StructLayout(LayoutKind.Sequential)]
    struct CabecalhoOnda { public IntPtr lpData; public int dwBufferLength, dwBytesRecorded; public IntPtr dwUser; public int dwFlags, dwLoops; public IntPtr lpNext, reserved; }
    [StructLayout(LayoutKind.Sequential)]
    struct TempoMm { public int wType, u, extra; }

    [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr h, uint device, ref FormatoOnda f, IntPtr callback, IntPtr instance, int flags);
    [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr h, IntPtr hdr, int tam);
    [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr hdr, int tam);
    [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr h, IntPtr hdr, int tam);
    [DllImport("winmm.dll")] static extern int waveOutPause(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveOutRestart(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveOutGetPosition(IntPtr h, ref TempoMm t, int tam);

    readonly string arquivo;
    readonly double inicio;
    volatile bool parar;
    public volatile bool Pausado;
    public volatile int Volume;       // 0 a 100
    public volatile int DuracaoMs;    // lida do ffmpeg (0 = ainda nao sabe)
    volatile int tocadosMs;
    public volatile string ErroFfmpeg = "";
    Thread thread;
    Process ff;

    public event Action Terminou;         // thread de fundo
    public event Action<string> Falhou;   // thread de fundo

    public string Arquivo { get { return arquivo; } }
    public double Posicao { get { return inicio + tocadosMs / 1000.0; } }

    public Reproducao(string arquivo, double inicio, int volume, bool pausado)
    {
        this.arquivo = arquivo;
        this.inicio = Math.Max(0, inicio);
        Volume = volume;
        Pausado = pausado;
    }

    public void Iniciar()
    {
        thread = new Thread(Laco, 256 * 1024);
        thread.IsBackground = true;
        thread.Priority = ThreadPriority.Highest;   // so copia memoria: nunca deixa o som picotar
        thread.Name = "musica";
        thread.Start();
    }

    public void Parar()
    {
        parar = true;
        try { if (ff != null && !ff.HasExited) ff.Kill(); } catch { }
        if (thread != null && thread != Thread.CurrentThread) thread.Join(2000);
    }

    public volatile bool SaidaAberta;   // falso enquanto pausado (o teste confere)

    static IntPtr AbrirSaida(AutoResetEvent evento, IntPtr[] hdrs, IntPtr[] dados, int tamHdr)
    {
        FormatoOnda fmt = new FormatoOnda();
        fmt.wFormatTag = 1; fmt.nChannels = 2; fmt.nSamplesPerSec = Taxa; fmt.nAvgBytesPerSec = PorSegundo;
        fmt.nBlockAlign = 4; fmt.wBitsPerSample = 16;
        IntPtr wo;
        int mm = waveOutOpen(out wo, 0xFFFFFFFF, ref fmt, evento.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0x50000);   // CALLBACK_EVENT
        if (mm != 0) throw new Exception("a saída de som não abriu (erro " + mm + ")");
        for (int i = 0; i < hdrs.Length; i++)
        {
            CabecalhoOnda h = new CabecalhoOnda();
            h.lpData = dados[i];
            h.dwBufferLength = Pedaco;
            Marshal.StructureToPtr(h, hdrs[i], false);
            waveOutPrepareHeader(wo, hdrs[i], tamHdr);
        }
        return wo;
    }

    static void FecharSaida(IntPtr wo, IntPtr[] hdrs, int tamHdr)
    {
        waveOutReset(wo);
        for (int i = 0; i < hdrs.Length; i++) if (hdrs[i] != IntPtr.Zero) waveOutUnprepareHeader(wo, hdrs[i], tamHdr);
        waveOutClose(wo);
    }

    static long PosicaoBytes(IntPtr wo)
    {
        TempoMm t = new TempoMm();
        t.wType = 4;   // TIME_BYTES
        if (waveOutGetPosition(wo, ref t, Marshal.SizeOf(typeof(TempoMm))) == 0 && t.wType == 4) return (uint)t.u;
        return -1;
    }

    void AplicarVolume(byte[] b)
    {
        int v = Volume;
        if (v >= 100) return;
        int g = v * v * 65536 / 10000;   // curva: o meio da barra soa como metade
        for (int i = 0; i + 1 < b.Length; i += 2)
        {
            int s = (short)(b[i] | (b[i + 1] << 8));
            s = (s * g) >> 16;
            b[i] = (byte)s;
            b[i + 1] = (byte)(s >> 8);
        }
    }

    void Laco()
    {
        IntPtr wo = IntPtr.Zero;
        IntPtr[] hdrs = new IntPtr[Buffers], dados = new IntPtr[Buffers];
        int tamHdr = Marshal.SizeOf(typeof(CabecalhoOnda));
        int offFlags = Marshal.OffsetOf(typeof(CabecalhoOnda), "dwFlags").ToInt32();
        int offTam = Marshal.OffsetOf(typeof(CabecalhoOnda), "dwBufferLength").ToInt32();
        System.Collections.Concurrent.BlockingCollection<byte[]> fila = new System.Collections.Concurrent.BlockingCollection<byte[]>(Reserva);
        AutoResetEvent evento = new AutoResetEvent(false);
        string falha = null;
        bool chegouAoFim = false;
        long recebidos = 0;
        StringBuilder err = new StringBuilder();
        try
        {
            if (Ffmpeg.Caminho == null) throw new Exception("o ffmpeg não foi encontrado (baixe pela galeria, Alt+Z)");
            ff = new Process();
            ff.StartInfo = Ffmpeg.Info("-hide_banner -nostdin -nostats -ss " + inicio.ToString("0.###", CultureInfo.InvariantCulture) +
                " -i " + Ffmpeg.Aspas(arquivo) + " -vn -map 0:a:0 -ac 2 -ar " + Taxa + " -f s16le pipe:1", null);
            ff.StartInfo.RedirectStandardOutput = true;
            ff.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
            {
                if (e.Data == null) return;
                if (DuracaoMs == 0)
                {
                    int i = e.Data.IndexOf("Duration: ");
                    TimeSpan t;
                    if (i >= 0 && e.Data.Length >= i + 21 && TimeSpan.TryParse(e.Data.Substring(i + 10, 11), CultureInfo.InvariantCulture, out t))
                        DuracaoMs = (int)t.TotalMilliseconds;
                }
                lock (err) if (err.Length < 4000) err.AppendLine(e.Data);
            };
            ff.Start();
            Trabalho.Prender(ff);
            // Decodificar e leve (menos de 1% de um nucleo): acima do normal, para
            // nao engasgar com o BlueStacks em prioridade alta no modo jogo
            try { ff.PriorityClass = ProcessPriorityClass.AboveNormal; } catch { }
            ff.BeginErrorReadLine();
            Stream saida = ff.StandardOutput.BaseStream;

            Thread leitor = new Thread(delegate()
            {
                try
                {
                    while (!parar)
                    {
                        byte[] b = new byte[Pedaco];
                        int n = 0, r;
                        while (n < b.Length && (r = saida.Read(b, n, b.Length - n)) > 0) n += r;
                        n -= n % 4;
                        if (n <= 0) break;
                        if (n < b.Length) Array.Resize(ref b, n);
                        Interlocked.Add(ref recebidos, n);
                        while (!parar && !fila.TryAdd(b, 100)) { }
                        if (n < Pedaco) break;
                    }
                }
                catch { }
                finally { fila.CompleteAdding(); }
            }, 128 * 1024);
            leitor.IsBackground = true;
            leitor.Priority = ThreadPriority.AboveNormal;
            leitor.Start();

            for (int i = 0; i < Buffers; i++)
            {
                dados[i] = Marshal.AllocHGlobal(Pedaco);
                hdrs[i] = Marshal.AllocHGlobal(tamHdr);
            }

            // Pausado = saida de som FECHADA. Antes o waveOutPause deixava a saida aberta com
            // 320 ms na placa, e trocar o dispositivo de saida no Windows migrava o som e
            // voltava a tocar sozinho (o mapeador ignora a pausa). Fechada, nao ha o que migrar,
            // e o fone fica livre enquanto pausa.
            long jaTocados = 0;        // bytes tocados nas aberturas anteriores
            long escritos = 0;         // bytes entregues a placa nesta abertura
            List<byte[]> ultimos = new List<byte[]>();      // os ultimos pedacos entregues (na ordem)
            Queue<byte[]> antes = new Queue<byte[]>();      // o que ficou na placa ao pausar: toca primeiro ao voltar
            bool semDados = false;
            while (!parar)
            {
                bool pausar = Pausado;
                if (pausar && wo != IntPtr.Zero)
                {
                    long tocou = PosicaoBytes(wo);
                    if (tocou < 0) tocou = escritos;
                    // o que estava na placa e nao tocou volta para a frente da fila, ja com volume
                    long falta = Math.Max(0, escritos - tocou);
                    List<byte[]> volta = new List<byte[]>();
                    for (int k = ultimos.Count - 1; k >= 0 && falta > 0; k--)
                    {
                        byte[] u = ultimos[k];
                        if (u.Length <= falta) { volta.Insert(0, u); falta -= u.Length; }
                        else { byte[] parte = new byte[falta]; Array.Copy(u, u.Length - falta, parte, 0, falta); volta.Insert(0, parte); falta = 0; }
                    }
                    foreach (byte[] a in antes) volta.Add(a);
                    antes = new Queue<byte[]>(volta);
                    jaTocados += Math.Min(tocou, escritos);
                    FecharSaida(wo, hdrs, tamHdr);
                    wo = IntPtr.Zero;
                    SaidaAberta = false;
                    escritos = 0;
                    ultimos.Clear();
                }
                if (pausar) { tocadosMs = (int)(jaTocados / (PorSegundo / 1000)); Thread.Sleep(30); continue; }
                if (wo == IntPtr.Zero)
                {
                    wo = AbrirSaida(evento, hdrs, dados, tamHdr);
                    SaidaAberta = true;
                }
                bool algumNaFila = false;
                for (int i = 0; i < Buffers; i++)
                {
                    if ((Marshal.ReadInt32(hdrs[i], offFlags) & 0x10) != 0) { algumNaFila = true; continue; }   // WHDR_INQUEUE
                    byte[] b;
                    if (antes.Count > 0) b = antes.Dequeue();
                    else
                    {
                        if (semDados) continue;
                        if (!fila.TryTake(out b)) { if (fila.IsCompleted) semDados = true; continue; }
                        AplicarVolume(b);
                    }
                    Marshal.Copy(b, 0, dados[i], b.Length);
                    Marshal.WriteInt32(hdrs[i], offTam, b.Length);
                    int mm = waveOutWrite(wo, hdrs[i], tamHdr);
                    if (mm != 0) throw new Exception("a saída de som parou (erro " + mm + ")");
                    escritos += b.Length;
                    ultimos.Add(b);
                    if (ultimos.Count > Buffers + 1) ultimos.RemoveAt(0);
                    algumNaFila = true;
                }
                long pos = PosicaoBytes(wo);
                if (pos >= 0) tocadosMs = (int)((jaTocados + pos) / (PorSegundo / 1000));
                if (semDados && !algumNaFila && antes.Count == 0) { chegouAoFim = true; break; }
                evento.WaitOne(20);
            }
        }
        catch (Exception ex) { falha = ex.Message; }
        finally
        {
            if (wo != IntPtr.Zero) FecharSaida(wo, hdrs, tamHdr);
            SaidaAberta = false;
            for (int i = 0; i < Buffers; i++)
            {
                if (hdrs[i] != IntPtr.Zero) Marshal.FreeHGlobal(hdrs[i]);
                if (dados[i] != IntPtr.Zero) Marshal.FreeHGlobal(dados[i]);
            }
            try { if (ff != null && !ff.HasExited) ff.Kill(); } catch { }
            try { if (ff != null) ff.WaitForExit(1000); } catch { }
            evento.Close();
        }
        lock (err) ErroFfmpeg = Ffmpeg.Resumo(err.ToString()) ?? "";
        if (parar) return;
        // O ffmpeg nao leu nada: arquivo estragado (o Musica apaga e baixa de novo)
        if (falha == null && Interlocked.Read(ref recebidos) == 0 && inicio < 1)
            falha = "o arquivo de áudio não abriu" + (ErroFfmpeg.Length > 0 ? " (" + ErroFfmpeg + ")" : "");
        try
        {
            if (falha != null) { if (Falhou != null) Falhou(falha); }
            else if (chegouAoFim && Terminou != null) Terminou();
        }
        catch { }
    }
}

// Playlist do usuario (nome + musicas na ordem); gravada em musica-playlists.txt
class Playlist
{
    public string Nome = "";
    public readonly List<Faixa> Faixas = new List<Faixa>();

    public bool Tem(string id) { return Faixas.Exists(f => f.Id == id); }

    // "12 músicas • 43 min"
    public string Resumo
    {
        get
        {
            if (Faixas.Count == 0) return "vazia";
            int s = 0;
            foreach (Faixa f in Faixas) s += f.Segundos;
            string r = Faixas.Count == 1 ? "1 música" : Faixas.Count + " músicas";
            if (s >= 3600) r += " • " + (s / 3600) + " h " + (s / 60 % 60) + " min";
            else if (s >= 60) r += " • " + (s / 60) + " min";
            return r;
        }
    }
}

// Lido pelo gancho do teclado (outra thread): as teclas de midia vem para o
// player enquanto ele toca e ate 15 minutos depois de pausar. Fora disso,
// elas continuam indo para o Chrome e os outros programas.
static class TeclasMidia
{
    public static volatile bool Usado, Tocando;
    public static int PausouEm;

    public static bool Pegar()
    {
        if (!Usado) return false;
        if (Tocando) return true;
        return unchecked(Environment.TickCount - Thread.VolatileRead(ref PausouEm)) < 15 * 60 * 1000;
    }
}

// Fila, favoritas e o que esta tocando. Os metodos publicos sao chamados na
// thread da janela; downloads e buscas rodam em fundo e voltam por NaJanela.
static class Musica
{
    public static string Pasta = Path.Combine(ConfigClipe.Local, "musica");
    public static string PastaDados = Config.PastaDados;
    public const long LimiteCache = 400L * 1024 * 1024;   // ~80 musicas
    const int MaxTocadas = 30;                            // a fila guarda as 30 ultimas tocadas

    public static readonly List<Faixa> Fila = new List<Faixa>();
    public static readonly List<Faixa> Favoritas = new List<Faixa>();
    public static readonly List<Playlist> Playlists = new List<Playlist>();
    public static int Indice = -1;
    public static int Volume = 70;
    public static bool Continuar = true;   // fila acabou: segue com musicas parecidas
    public static bool BuscaYoutube;       // busca no YouTube normal em vez do YouTube Music
    public static string Status = "";
    public static bool Carregando, BuscandoMix;
    public static DateTime VerificadoYtDlp = DateTime.MinValue;
    public static event Action Mudou;          // thread da janela
    public static event Action<Faixa> Comecou;  // a faixa comecou a tocar

    static Reproducao rep;
    static double posicaoGuardada;
    static int geracao, falhasSeguidas;
    static SynchronizationContext ui;
    static volatile string idAtual = "", idProxima = "";
    static readonly Dictionary<string, ManualResetEvent> baixando = new Dictionary<string, ManualResetEvent>();
    static System.Windows.Forms.Timer pular;

    public static string PastaCache { get { return Path.Combine(Pasta, "cache"); } }
    static string ArqEstado { get { return Path.Combine(PastaDados, "musica.ini"); } }
    static string ArqFila { get { return Path.Combine(PastaDados, "musica-fila.txt"); } }
    static string ArqFavoritas { get { return Path.Combine(PastaDados, "musica-favoritas.txt"); } }
    static string ArqPlaylists { get { return Path.Combine(PastaDados, "musica-playlists.txt"); } }

    public static Faixa Atual { get { return Indice >= 0 && Indice < Fila.Count ? Fila[Indice] : null; } }
    static Faixa Proxima_ { get { return Indice >= 0 && Indice + 1 < Fila.Count ? Fila[Indice + 1] : null; } }
    public static bool Tocando { get { return rep != null && !rep.Pausado; } }
    public static bool Aberta { get { return rep != null; } }
    public static double Posicao { get { return rep != null ? rep.Posicao : posicaoGuardada; } }
    public static double Duracao
    {
        get
        {
            if (rep != null && rep.DuracaoMs > 0) return rep.DuracaoMs / 1000.0;
            Faixa f = Atual;
            return f != null ? f.Segundos : 0;
        }
    }

    public static void Iniciar(SynchronizationContext c)
    {
        ui = c;
        Carregar();
    }

    static void NaJanela(SendOrPostCallback f) { if (ui != null) try { ui.Post(f, null); } catch { } }

    static void Avisar()
    {
        Faixa a = Atual, p = Proxima_;
        idAtual = a != null ? a.Id : "";
        idProxima = p != null ? p.Id : "";
        bool tocava = TeclasMidia.Tocando;
        TeclasMidia.Tocando = Tocando || Carregando;
        if (tocava && !TeclasMidia.Tocando) Thread.VolatileWrite(ref TeclasMidia.PausouEm, Environment.TickCount);
        if (Mudou != null) try { Mudou(); } catch (Exception ex) { App.Log("musica (tela): " + ex); }
    }

    // ---- Tocar ----
    public static void Tocar(int i) { Tocar(i, 0); }

    static void Tocar(int i, double desde)
    {
        if (i < 0 || i >= Fila.Count) return;
        PararSom();
        if (pular != null) pular.Stop();
        TeclasMidia.Usado = true;
        Indice = i;
        posicaoGuardada = desde;
        int g = ++geracao;
        Faixa f = Fila[i];
        Carregando = true;
        Status = "";
        Avisar();
        SalvarFila();
        Thread t = new Thread(delegate()
        {
            string erro = null, arq = null;
            try { arq = Obter(f, delegate { return Thread.VolatileRead(ref geracao) != g; }, out erro); }
            catch (Exception ex) { erro = ex.Message; }
            NaJanela(delegate
            {
                if (g != geracao) return;
                Carregando = false;
                if (arq == null)
                {
                    Status = "Não deu para tocar “" + f.Titulo + "”: " + erro;
                    App.Log("musica: " + Status);
                    Avisar();
                    if (++falhasSeguidas < 3 && Indice + 1 < Fila.Count) PularDepois(g);
                    return;
                }
                falhasSeguidas = 0;
                Comecar(arq, desde, false);
                Avisar();
                if (Comecou != null) try { Comecou(f); } catch { }
                PrepararProxima();
            });
        });
        t.IsBackground = true;
        t.Start();
    }

    // Musica que nao toca: espera 1,5 s (para dar tempo de ler o erro) e vai para a proxima
    static void PularDepois(int g)
    {
        if (pular == null)
        {
            pular = new System.Windows.Forms.Timer();
            pular.Interval = 1500;
        }
        pular.Stop();
        pular.Tag = g;
        pular.Tick -= PularTick;
        pular.Tick += PularTick;
        pular.Start();
    }

    static void PularTick(object s, EventArgs e)
    {
        pular.Stop();
        if ((int)pular.Tag == geracao) Proxima();
    }

    static void Comecar(string arq, double desde, bool pausado)
    {
        Reproducao r = new Reproducao(arq, desde, Volume, pausado);
        r.Terminou += delegate
        {
            NaJanela(delegate
            {
                if (rep != r) return;
                rep = null;
                posicaoGuardada = 0;
                Proxima();
            });
        };
        r.Falhou += delegate(string erro)
        {
            NaJanela(delegate
            {
                if (rep != r) return;
                rep = null;
                Status = "Erro ao tocar: " + erro;
                App.Log("musica: " + Status);
                if (erro.StartsWith("o arquivo de áudio não abriu")) try { File.Delete(arq); } catch { }
                Avisar();
            });
        };
        rep = r;
        r.Iniciar();
    }

    // Fecha o som em fundo: o waveOut leva alguns ms e a janela nao espera
    static void PararSom()
    {
        Reproducao r = rep;
        if (r == null) return;
        posicaoGuardada = r.Posicao;
        rep = null;
        ThreadPool.QueueUserWorkItem(delegate { r.Parar(); });
    }

    // Baixa (ou acha no cache). Dois pedidos da mesma musica viram um download so.
    static string Obter(Faixa f, Func<bool> cancelar, out string erro)
    {
        erro = null;
        while (true)
        {
            string pronto = YtDlp.NoCache(PastaCache, f.Id);
            if (pronto != null) return pronto;
            string trocada;
            lock (semTrava) semTrava.TryGetValue(f.Id, out trocada);
            if (trocada != null && (pronto = YtDlp.NoCache(PastaCache, trocada)) != null) return pronto;
            ManualResetEvent ev;
            bool meu = false;
            lock (baixando)
            {
                if (!baixando.TryGetValue(f.Id, out ev)) { ev = new ManualResetEvent(false); baixando[f.Id] = ev; meu = true; }
            }
            if (meu)
            {
                try
                {
                    string arq = YtDlp.BaixarAudio(f, PastaCache, cancelar, out erro);
                    if (arq == null && YtDlp.TravaDeIdade(erro) && !cancelar()) arq = VersaoSemTrava(f, cancelar, ref erro);
                    return arq;
                }
                finally
                {
                    lock (baixando) baixando.Remove(f.Id);
                    ev.Set();
                    LimparCache();
                }
            }
            while (!ev.WaitOne(150)) if (cancelar()) { erro = "cancelado"; return null; }
            if (cancelar()) { erro = "cancelado"; return null; }
            // o outro download terminou: confere o cache de novo (e baixa se ele falhou)
        }
    }

    // id do video +18 -> id da faixa do YouTube Music que tocou no lugar (so nesta sessao)
    static readonly Dictionary<string, string> semTrava = new Dictionary<string, string>();

    // Nao tenta furar a trava: toca a faixa oficial da mesma musica, que nao tem trava.
    static string VersaoSemTrava(Faixa f, Func<bool> cancelar, ref string erro)
    {
        try
        {
            Faixa alt = YtMusica.MesmaMusica(f);
            if (alt != null && !cancelar())
            {
                string e2;
                string arq = YtDlp.BaixarAudio(alt, PastaCache, cancelar, out e2);
                if (arq != null)
                {
                    lock (semTrava) semTrava[f.Id] = alt.Id;
                    App.Log("musica: “" + f.Titulo + "” é +18 no YouTube; tocando a faixa do YouTube Music “" + alt.Titulo + "” (" + alt.Id + ")");
                    return arq;
                }
            }
        }
        catch (Exception ex) { App.Log("musica: procurar versão sem trava falhou: " + ex.Message); }
        if (cancelar()) { erro = "cancelado"; return null; }
        erro = "essa versão é +18 no YouTube e só toca com login. Procure a música na aba Músicas.";
        return null;
    }

    // Deixa a proxima musica baixada: a troca de faixa fica instantanea
    static void PrepararProxima()
    {
        if (Continuar && Indice >= 0 && Indice >= Fila.Count - 2) BuscarMix(false);
        Faixa p = Proxima_;
        if (p == null) return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            string e;
            try { Obter(p, delegate { return p.Id != idAtual && p.Id != idProxima; }, out e); } catch { }
        });
    }

    static void BuscarMix(bool tocarDepois)
    {
        Faixa base0 = Atual ?? (Fila.Count > 0 ? Fila[Fila.Count - 1] : null);
        if (base0 == null || BuscandoMix) return;
        BuscandoMix = true;
        int g = geracao;
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<Faixa> mix = null;
            string erro = null;
            try { mix = YtMusica.Mix(base0.Id); } catch (Exception ex) { erro = ex.Message; }
            NaJanela(delegate
            {
                BuscandoMix = false;
                if (mix == null)
                {
                    Status = "Não deu para buscar músicas parecidas: " + erro;
                    Avisar();
                    return;
                }
                HashSet<string> ja = new HashSet<string>();
                foreach (Faixa f in Fila) ja.Add(f.Id);
                Faixa primeira = null;
                foreach (Faixa f in mix)
                    if (ja.Add(f.Id)) { Fila.Add(f); if (primeira == null) primeira = f; }
                AparaFila();
                SalvarFila();
                if (Status.StartsWith("Buscando")) Status = "";
                Avisar();
                if (primeira == null) return;
                if (tocarDepois && g == geracao) Tocar(Fila.IndexOf(primeira));
                else if (rep != null && Proxima_ != null) PrepararProxima();
            });
        });
    }

    static void AparaFila()
    {
        while (Indice > MaxTocadas) { Fila.RemoveAt(0); Indice--; }
    }

    // ---- Controles ----
    public static void PausarOuContinuar()
    {
        if (rep != null) { rep.Pausado = !rep.Pausado; Avisar(); return; }
        if (Carregando) return;
        if (Atual != null) Tocar(Indice, posicaoGuardada);
        else if (Fila.Count > 0) Tocar(0);
    }

    public static void Proxima()
    {
        if (Indice + 1 < Fila.Count) { Tocar(Indice + 1); return; }
        if (Continuar && Atual != null)
        {
            PararSom();
            posicaoGuardada = 0;
            Status = "Buscando músicas parecidas…";
            BuscarMix(true);
            Avisar();
            return;
        }
        PararSom();
        posicaoGuardada = 0;
        Avisar();
    }

    public static void Anterior()
    {
        if (Posicao > 4 || Indice <= 0) Ir(0);
        else Tocar(Indice - 1);
    }

    public static void Ir(double s)
    {
        s = Math.Max(0, s);
        double d = Duracao;
        if (d > 2 && s > d - 1) s = d - 1;
        if (rep == null)
        {
            posicaoGuardada = s;
            if (!Carregando && Atual != null && s == 0) { Avisar(); return; }
            Avisar();
            return;
        }
        bool pausado = rep.Pausado;
        string arq = rep.Arquivo;
        int durMs = rep.DuracaoMs;
        PararSom();
        Comecar(arq, s, pausado);
        if (durMs > 0) rep.DuracaoMs = durMs;
        Avisar();
    }

    public static void DefinirVolume(int v)
    {
        Volume = Math.Max(0, Math.Min(100, v));
        if (rep != null) rep.Volume = Volume;
    }

    public static void AlternarContinuar()
    {
        Continuar = !Continuar;
        SalvarEstado();
        if (Continuar && rep != null) PrepararProxima();
        Avisar();
    }

    // ---- Fila ----
    // Clicar numa musica da busca: ela toca e o mix dela vem depois (como uma radio)
    public static void TocarAgora(Faixa f)
    {
        Fila.Clear();
        Fila.Add(f.Copia());
        Tocar(0);
    }

    public static void TocarLista(List<Faixa> lista, int i)
    {
        if (i < 0 || i >= lista.Count) return;
        Fila.Clear();
        foreach (Faixa f in lista) Fila.Add(f.Copia());
        Tocar(i);
    }

    public static void TocarEmSeguida(Faixa f)
    {
        if (Atual == null) { TocarAgora(f); return; }
        Fila.Insert(Indice + 1, f.Copia());
        SalvarFila();
        Avisar();
        if (rep != null) PrepararProxima();
    }

    public static void Adicionar(Faixa f)
    {
        if (Atual == null && Fila.Count == 0) { TocarAgora(f); return; }
        Fila.Add(f.Copia());
        SalvarFila();
        Avisar();
        if (rep != null && Indice == Fila.Count - 2) PrepararProxima();
    }

    public static void Remover(int i)
    {
        if (i < 0 || i >= Fila.Count) return;
        if (i < Indice) { Fila.RemoveAt(i); Indice--; }
        else if (i > Indice) Fila.RemoveAt(i);
        else
        {
            bool tocava = Tocando || Carregando;   // pausada: a proxima fica esperando o play
            PararSom();
            geracao++;
            Carregando = false;
            Fila.RemoveAt(i);
            posicaoGuardada = 0;
            if (i >= Fila.Count) Indice = Fila.Count - 1;
            if (tocava && i < Fila.Count) { Tocar(i); return; }
        }
        SalvarFila();
        Avisar();
    }

    public static void LimparFila()
    {
        PararSom();
        geracao++;
        Carregando = false;
        Fila.Clear();
        Indice = -1;
        posicaoGuardada = 0;
        Status = "";
        TeclasMidia.Usado = false;
        SalvarFila();
        Avisar();
    }

    // ---- Favoritas ----
    public static bool EhFavorita(string id)
    {
        foreach (Faixa f in Favoritas) if (f.Id == id) return true;
        return false;
    }

    public static void AlternarFavorita(Faixa f)
    {
        if (f == null) return;
        int i = Favoritas.FindIndex(x => x.Id == f.Id);
        if (i >= 0) Favoritas.RemoveAt(i);
        else Favoritas.Insert(0, f.Copia());
        Gravar(ArqFavoritas, Favoritas);
        Avisar();
    }

    // ---- Playlists (v2.7) ----
    // Um arquivo so: "#<tab>Nome" abre uma playlist e as linhas seguintes sao as musicas dela
    static string NomeLimpo(string n)
    {
        n = (n ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
        while (n.Contains("  ")) n = n.Replace("  ", " ");
        return n.Length > 60 ? n.Substring(0, 60).Trim() : n;
    }

    public static Playlist AcharPlaylist(string nome)
    {
        nome = NomeLimpo(nome);
        foreach (Playlist p in Playlists) if (string.Equals(p.Nome, nome, StringComparison.CurrentCultureIgnoreCase)) return p;
        return null;
    }

    public static Playlist CriarPlaylist(string nome, out string erro)
    {
        erro = null;
        nome = NomeLimpo(nome);
        if (nome.Length == 0) { erro = "Dê um nome para a playlist."; return null; }
        if (AcharPlaylist(nome) != null) { erro = "Já existe uma playlist chamada “" + nome + "”."; return null; }
        Playlist p = new Playlist();
        p.Nome = nome;
        Playlists.Add(p);
        SalvarPlaylists();
        Avisar();
        return p;
    }

    public static bool RenomearPlaylist(Playlist p, string nome, out string erro)
    {
        erro = null;
        nome = NomeLimpo(nome);
        if (nome.Length == 0) { erro = "Dê um nome para a playlist."; return false; }
        Playlist outra = AcharPlaylist(nome);
        if (outra != null && outra != p) { erro = "Já existe uma playlist chamada “" + nome + "”."; return false; }
        p.Nome = nome;
        SalvarPlaylists();
        Avisar();
        return true;
    }

    public static void ApagarPlaylist(Playlist p)
    {
        if (!Playlists.Remove(p)) return;
        SalvarPlaylists();
        Avisar();
    }

    // Musica que ja esta na playlist nao entra de novo; devolve quantas entraram
    public static int AdicionarNaPlaylist(Playlist p, IEnumerable<Faixa> faixas)
    {
        if (p == null) return 0;
        int n = 0;
        foreach (Faixa f in faixas)
            if (f != null && Faixa.IdValido(f.Id) && !p.Tem(f.Id)) { p.Faixas.Add(f.Copia()); n++; }
        if (n > 0) { SalvarPlaylists(); Avisar(); }
        return n;
    }

    public static bool AdicionarNaPlaylist(Playlist p, Faixa f) { return AdicionarNaPlaylist(p, new[] { f }) == 1; }

    public static void TirarDaPlaylist(Playlist p, string id)
    {
        if (p == null || p.Faixas.RemoveAll(x => x.Id == id) == 0) return;
        SalvarPlaylists();
        Avisar();
    }

    public static void MoverNaPlaylist(Playlist p, int de, int para)
    {
        if (p == null || de < 0 || de >= p.Faixas.Count || para < 0 || para >= p.Faixas.Count || de == para) return;
        Faixa f = p.Faixas[de];
        p.Faixas.RemoveAt(de);
        p.Faixas.Insert(para, f);
        SalvarPlaylists();
        Avisar();
    }

    // Toca a playlist inteira como fila, a partir da musica i (aleatorio: embaralha e comeca do inicio)
    public static void TocarPlaylist(Playlist p, int i, bool aleatorio)
    {
        if (p == null || p.Faixas.Count == 0) return;
        List<Faixa> l = new List<Faixa>(p.Faixas);
        if (aleatorio)
        {
            Random r = new Random();
            for (int k = l.Count - 1; k > 0; k--) { int j = r.Next(k + 1); Faixa t = l[k]; l[k] = l[j]; l[j] = t; }
            i = 0;
        }
        TocarLista(l, Math.Max(0, Math.Min(i, l.Count - 1)));
    }

    static void SalvarPlaylists()
    {
        StringBuilder sb = new StringBuilder();
        foreach (Playlist p in Playlists)
        {
            sb.Append("#\t").AppendLine(p.Nome);
            foreach (Faixa f in p.Faixas) sb.AppendLine(f.Linha());
        }
        GravarTexto(ArqPlaylists, sb.ToString());
    }

    static void LerPlaylists()
    {
        Playlists.Clear();
        try
        {
            if (!File.Exists(ArqPlaylists)) return;
            Playlist atual = null;
            foreach (string linha in File.ReadAllLines(ArqPlaylists, Encoding.UTF8))
            {
                if (linha.StartsWith("#\t"))
                {
                    atual = new Playlist();
                    atual.Nome = NomeLimpo(linha.Substring(2));
                    if (atual.Nome.Length == 0) atual.Nome = "Playlist " + (Playlists.Count + 1);
                    Playlists.Add(atual);
                    continue;
                }
                Faixa f = atual != null ? Faixa.DaLinha(linha) : null;
                if (f != null && !atual.Tem(f.Id)) atual.Faixas.Add(f);
            }
        }
        catch (Exception ex) { App.Log("Erro ao ler " + Path.GetFileName(ArqPlaylists) + ": " + ex.Message); }
    }

    // ---- Disco ----
    static void Gravar(string arq, List<Faixa> l)
    {
        StringBuilder sb = new StringBuilder();
        foreach (Faixa f in l) sb.AppendLine(f.Linha());
        GravarTexto(arq, sb.ToString());
    }

    static void GravarTexto(string arq, string texto)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(arq));
            File.WriteAllText(arq + ".tmp", texto, Encoding.UTF8);
            if (File.Exists(arq)) File.Delete(arq);
            File.Move(arq + ".tmp", arq);
        }
        catch (Exception ex) { App.Log("Erro ao gravar " + Path.GetFileName(arq) + ": " + ex.Message); }
    }

    static void Ler(string arq, List<Faixa> l)
    {
        l.Clear();
        try
        {
            if (!File.Exists(arq)) return;
            foreach (string linha in File.ReadAllLines(arq, Encoding.UTF8))
            {
                Faixa f = Faixa.DaLinha(linha);
                if (f != null) l.Add(f);
            }
        }
        catch (Exception ex) { App.Log("Erro ao ler " + Path.GetFileName(arq) + ": " + ex.Message); }
    }

    static void SalvarFila()
    {
        Gravar(ArqFila, Fila);
        SalvarEstado();
    }

    public static void SalvarEstado()
    {
        try
        {
            Directory.CreateDirectory(PastaDados);
            File.WriteAllText(ArqEstado,
                "Volume=" + Volume + "\r\nContinuar=" + (Continuar ? "1" : "0") + "\r\nBusca=" + (BuscaYoutube ? "youtube" : "music") + "\r\nIndice=" + Indice +
                "\r\nPosicao=" + ((int)Posicao) + "\r\nYtDlpVerificado=" + VerificadoYtDlp.ToString("yyyyMMddHHmm") + "\r\n");
        }
        catch (Exception ex) { App.Log("Erro ao salvar musica.ini: " + ex.Message); }
    }

    static void Carregar()
    {
        Ler(ArqFila, Fila);
        Ler(ArqFavoritas, Favoritas);
        LerPlaylists();
        try
        {
            if (!File.Exists(ArqEstado)) return;
            foreach (string l in File.ReadAllLines(ArqEstado))
            {
                int igual = l.IndexOf('=');
                if (igual <= 0) continue;
                string k = l.Substring(0, igual).Trim(), v = l.Substring(igual + 1).Trim();
                int n;
                if (k == "Volume" && int.TryParse(v, out n)) Volume = Math.Max(0, Math.Min(100, n));
                else if (k == "Continuar") Continuar = v == "1";
                else if (k == "Busca") BuscaYoutube = v == "youtube";
                else if (k == "Indice" && int.TryParse(v, out n)) Indice = n;
                else if (k == "Posicao" && int.TryParse(v, out n)) posicaoGuardada = Math.Max(0, n);
                else if (k == "YtDlpVerificado")
                {
                    DateTime d;
                    if (DateTime.TryParseExact(v, "yyyyMMddHHmm", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) VerificadoYtDlp = d;
                }
            }
        }
        catch (Exception ex) { App.Log("Erro ao ler musica.ini: " + ex.Message); }
        if (Indice >= Fila.Count) Indice = Fila.Count - 1;
        if (Indice < 0 && Fila.Count > 0) Indice = 0;
        if (Atual == null) posicaoGuardada = 0;
    }

    // Programa fechando: lembra onde parou
    public static void Encerrar()
    {
        if (rep != null) posicaoGuardada = rep.Posicao;
        SalvarEstado();
        Reproducao r = rep;
        rep = null;
        if (r != null) r.Parar();
    }

    static void LimparCache()
    {
        try
        {
            DirectoryInfo d = new DirectoryInfo(PastaCache);
            if (!d.Exists) return;
            FileInfo[] fs = d.GetFiles();
            long total = 0;
            foreach (FileInfo f in fs) total += f.Length;
            Array.Sort(fs, (a, b) => a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc));
            foreach (FileInfo f in fs)
            {
                string ext = f.Extension.ToLowerInvariant();
                bool parte = ext == ".part" || ext == ".ytdl";
                string id = parte ? Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(f.Name)) : Path.GetFileNameWithoutExtension(f.Name);
                bool emUso = id == idAtual || id == idProxima;
                lock (baixando) if (baixando.ContainsKey(id)) emUso = true;
                if (emUso) continue;
                if (parte) { if ((DateTime.UtcNow - f.LastWriteTimeUtc).TotalMinutes > 10) try { long l = f.Length; f.Delete(); total -= l; } catch { } continue; }
                if (total <= LimiteCache) continue;
                try { long l = f.Length; f.Delete(); total -= l; } catch { }
            }
        }
        catch { }
    }
}

// Capas das musicas: baixadas na hora, so na memoria (cerca de 30 KB cada)
static class Capas
{
    const int Lado = 96;
    static readonly Dictionary<string, Bitmap> prontas = new Dictionary<string, Bitmap>();
    static readonly HashSet<string> pedidas = new HashSet<string>();
    static readonly Semaphore vagas = new Semaphore(4, 4);

    public static Bitmap Pegar(string url, Control alvo)
    {
        if (string.IsNullOrEmpty(url) || !url.StartsWith("https://")) return null;
        lock (prontas)
        {
            Bitmap b;
            if (prontas.TryGetValue(url, out b)) return b;
            if (!pedidas.Add(url)) return null;
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            Bitmap b = null;
            vagas.WaitOne();
            try { b = Baixar(url); } catch { } finally { vagas.Release(); }
            if (b == null) return;
            lock (prontas) prontas[url] = b;
            try
            {
                if (alvo != null && alvo.IsHandleCreated && !alvo.IsDisposed)
                    alvo.BeginInvoke((MethodInvoker)delegate { if (!alvo.IsDisposed) alvo.Invalidate(); });
            }
            catch { }
        });
        return null;
    }

    static Bitmap Baixar(string url)
    {
        System.Net.HttpWebRequest r = Rede.Pedido(url);
        r.Timeout = 10000;
        using (System.Net.WebResponse resp = r.GetResponse())
        using (Stream s = resp.GetResponseStream())
        using (MemoryStream ms = new MemoryStream())
        {
            byte[] buf = new byte[16384];
            int n;
            while ((n = s.Read(buf, 0, buf.Length)) > 0) { ms.Write(buf, 0, n); if (ms.Length > 3 * 1024 * 1024) return null; }
            ms.Position = 0;
            using (Image img = Image.FromStream(ms))
            {
                int lado = Math.Min(img.Width, img.Height);   // corta no meio (as capas de video sao 16:9)
                Bitmap b = new Bitmap(Lado, Lado, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(img, new Rectangle(0, 0, Lado, Lado),
                        new Rectangle((img.Width - lado) / 2, (img.Height - lado) / 2, lado, lado), GraphicsUnit.Pixel);
                }
                return b;
            }
        }
    }

    public static void Limpar()
    {
        lock (prontas)
        {
            foreach (Bitmap b in prontas.Values) b.Dispose();
            prontas.Clear();
            pedidas.Clear();
        }
    }
}

// Lista de musicas desenhada (resultados, fila e favoritas)
class ListaFaixas : ListBox
{
    public List<Faixa> Faixas = new List<Faixa>();
    public int Destaque = -1;   // a que esta tocando

    public ListaFaixas()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = 56;
        IntegralHeight = false;
        BorderStyle = BorderStyle.None;
        Dock = DockStyle.Fill;
        BackColor = Tema.Fundo;
        ForeColor = Tema.Texto;
    }

    // Recarrega sem perder a rolagem nem a selecao
    public void Definir(List<Faixa> l, int destaque)
    {
        bool igual = l.Count == Faixas.Count;
        for (int i = 0; igual && i < l.Count; i++) if (l[i].Id != Faixas[i].Id) igual = false;
        Faixas = new List<Faixa>(l);
        Destaque = destaque;
        if (igual && Items.Count == l.Count) { Invalidate(); return; }
        int topo = TopIndex, sel = SelectedIndex;
        BeginUpdate();
        Items.Clear();
        object[] v = new object[l.Count];
        for (int i = 0; i < v.Length; i++) v[i] = "";
        Items.AddRange(v);
        if (l.Count > 0)
        {
            if (sel >= 0 && sel < l.Count) SelectedIndex = sel;
            TopIndex = Math.Min(topo, l.Count - 1);
        }
        EndUpdate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Nativo.TemaEscuro(Handle);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right)
        {
            int i = IndexFromPoint(e.Location);
            if (i >= 0) SelectedIndex = i;
        }
        base.OnMouseDown(e);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Faixas.Count) return;
        Faixa f = Faixas[e.Index];
        Graphics g = e.Graphics;
        Rectangle r = e.Bounds;
        bool sel = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        bool toca = e.Index == Destaque;
        g.FillRectangle(Tema.Pincel(sel ? Tema.Selecao : Tema.Fundo), r);
        if (toca) g.FillRectangle(Tema.Pincel(Tema.Destaque), r.X, r.Y + 12, 3, r.Height - 24);

        g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle caixa = new Rectangle(r.X + 14, r.Y + 8, 40, 40);
        using (GraphicsPath forma = Tema.Arredondado(caixa, 6))
        {
            g.FillPath(Tema.Pincel(Tema.Campo), forma);
            Bitmap b = Capas.Pegar(f.Capa, this);
            if (b != null)
            {
                g.SetClip(forma);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(b, caixa);
                g.ResetClip();
            }
            else TextRenderer.DrawText(g, f.Id.StartsWith(JanelaMusica.IdPlaylist) ? "\uE8FD" : "\uE8D6", JanelaMusica.Glifo, caixa, Tema.Suave, Tema.Centro);
        }

        int x = caixa.Right + 12;
        int direita = Musica.EhFavorita(f.Id) ? 34 : 12;
        int largura = r.Right - x - direita;
        TextRenderer.DrawText(g, f.Titulo, toca ? Tema.Negrito : Tema.Normal, new Rectangle(x, r.Y + 8, largura, 22),
            toca ? Color.FromArgb(196, 170, 255) : Tema.Texto, Tema.Linha);
        TextRenderer.DrawText(g, f.Info, Tema.Pequena, new Rectangle(x, r.Y + 30, largura, 18), Tema.Suave, Tema.Linha);
        if (direita > 12)
            TextRenderer.DrawText(g, "", JanelaMusica.GlifoPequeno, new Rectangle(r.Right - 32, r.Y, 22, r.Height), Tema.Destaque, Tema.Centro);
    }
}

// Chave de dois lados: "Músicas | YouTube"
class ChaveFonte : Control
{
    static readonly Font Fonte = new Font("Segoe UI Semibold", 9f);
    bool direita;
    public event EventHandler Mudou;

    public bool Direita { get { return direita; } set { direita = value; Invalidate(); } }

    public ChaveFonte()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        Cursor = Cursors.Hand;
        BackColor = Tema.Fundo;
    }

    public void Escolher(bool d)
    {
        if (d == direita) return;
        Direita = d;
        if (Mudou != null) Mudou(this, EventArgs.Empty);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) Escolher(e.X >= Width / 2);
        base.OnMouseDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Parent != null ? Parent.BackColor : BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (GraphicsPath p = Tema.Arredondado(r, 6)) g.FillPath(Tema.Pincel(Tema.Campo), p);
        int meio = Width / 2;
        Rectangle esq = new Rectangle(3, 3, meio - 4, Height - 7), dir = new Rectangle(meio + 1, 3, Width - meio - 5, Height - 7);
        using (GraphicsPath p = Tema.Arredondado(direita ? dir : esq, 5)) g.FillPath(Tema.Pincel(Tema.Selecao), p);
        TextRenderer.DrawText(g, "Músicas", Fonte, esq, direita ? Tema.Suave : Tema.Texto, Tema.Centro);
        TextRenderer.DrawText(g, "YouTube", Fonte, dir, direita ? Tema.Texto : Tema.Suave, Tema.Centro);
    }
}

// Capa grande da musica tocando
class CapaGrande : Control
{
    public string Url;

    public CapaGrande()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Parent != null ? Parent.BackColor : Tema.Painel);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (GraphicsPath p = Tema.Arredondado(r, 8))
        {
            g.FillPath(Tema.Pincel(Tema.Campo), p);
            Bitmap b = Capas.Pegar(Url, this);
            if (b != null)
            {
                g.SetClip(p);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(b, r);
                g.ResetClip();
            }
            else TextRenderer.DrawText(g, "", JanelaMusica.GlifoGrande, r, Tema.Suave, Tema.Centro);
        }
    }
}

// Caixinha escura para digitar um nome (nova playlist, renomear). Enter confirma, Esc cancela.
class PedirNome : Form
{
    readonly TextBox caixa;

    protected override CreateParams CreateParams
    {
        get { CreateParams cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; }   // sombra
    }

    PedirNome(string titulo, string inicial, string botao, string erro)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        KeyPreview = true;
        BackColor = Tema.Borda;
        Padding = new Padding(1);
        Size = new Size(380, erro != null ? 178 : 156);
        Text = titulo;

        Panel raiz = new Panel();
        raiz.Dock = DockStyle.Fill;
        raiz.BackColor = Tema.Fundo;
        Label t = Rotulo(titulo, Tema.Titulo, Tema.Texto);
        t.Bounds = new Rectangle(18, 14, 340, 26);
        Panel campo = new Panel();
        campo.BackColor = Tema.Campo;
        campo.Bounds = new Rectangle(18, 50, 342, 36);
        campo.Padding = new Padding(10, 9, 10, 0);
        caixa = new TextBox();
        caixa.BorderStyle = BorderStyle.None;
        caixa.Dock = DockStyle.Fill;
        caixa.BackColor = Tema.Campo;
        caixa.ForeColor = Tema.Texto;
        caixa.Font = Tema.Normal;
        caixa.MaxLength = 60;
        caixa.Text = inicial ?? "";
        campo.Controls.Add(caixa);
        raiz.Controls.Add(t);
        raiz.Controls.Add(campo);
        int y = 100;
        if (erro != null)
        {
            Label e = Rotulo(erro, Tema.Pequena, Tema.Perigo);
            e.Bounds = new Rectangle(18, 92, 342, 20);
            e.AutoEllipsis = true;
            raiz.Controls.Add(e);
            y = 122;
        }
        Label ok = Botao(botao, Tema.Destaque, Color.FromArgb(160, 120, 250));
        ok.Bounds = new Rectangle(250, y, 110, 36);
        ok.MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Confirmar(); };
        Label cancelar = Botao("Cancelar", Tema.Campo, Tema.CampoSob);
        cancelar.Bounds = new Rectangle(132, y, 110, 36);
        cancelar.MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) DialogResult = DialogResult.Cancel; };
        raiz.Controls.Add(ok);
        raiz.Controls.Add(cancelar);
        Controls.Add(raiz);
        MouseEventHandler arrastar = delegate(object s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            Nativo.ReleaseCapture();
            Nativo.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
        };
        raiz.MouseDown += arrastar;
        t.MouseDown += arrastar;
    }

    static Label Rotulo(string texto, Font f, Color cor)
    {
        Label l = new Label();
        l.Text = texto;
        l.Font = f;
        l.ForeColor = cor;
        l.BackColor = Color.Transparent;
        l.UseMnemonic = false;
        return l;
    }

    static Label Botao(string texto, Color fundo, Color sob)
    {
        Label l = Rotulo(texto, Tema.Negrito, Tema.Texto);
        l.BackColor = fundo;
        l.TextAlign = ContentAlignment.MiddleCenter;
        l.Cursor = Cursors.Hand;
        l.MouseEnter += delegate { l.BackColor = sob; };
        l.MouseLeave += delegate { l.BackColor = fundo; };
        return l;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        caixa.Focus();
        caixa.SelectAll();
    }

    void Confirmar()
    {
        if (caixa.Text.Trim().Length == 0) { caixa.Focus(); return; }
        DialogResult = DialogResult.OK;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys k)
    {
        if (k == Keys.Enter) { Confirmar(); return true; }
        if (k == Keys.Escape) { DialogResult = DialogResult.Cancel; return true; }
        return base.ProcessCmdKey(ref msg, k);
    }

    // Para os testes: responde sozinho (null = cancela) em vez de abrir a caixa
    public static Func<string, string> Resposta;

    // Devolve o nome digitado, ou null se cancelou
    public static string Pedir(IWin32Window dono, string titulo, string inicial, string botao, string erro)
    {
        if (Resposta != null) return Resposta(erro == null ? titulo : titulo + " | " + erro);
        using (PedirNome p = new PedirNome(titulo, inicial, botao, erro))
            return p.ShowDialog(dono) == DialogResult.OK ? p.caixa.Text.Trim() : null;
    }
}

// Janela do player (Ctrl + Alt + M). Fechar a janela NAO para a musica.
class JanelaMusica : Form
{
    public static JanelaMusica Atual;
    public static readonly Font Glifo = new Font("Segoe MDL2 Assets", 13f);
    public static readonly Font GlifoPequeno = new Font("Segoe MDL2 Assets", 10f);
    public static readonly Font GlifoGrande = new Font("Segoe MDL2 Assets", 22f);
    const string GAnterior = "", GProxima = "", GTocar = "", GPausar = "",
                 GCoracao = "", GCoracaoCheio = "", GVolume = "", GMudo = "", GContinuar = "";
    public const int AbaResultados = 0, AbaFila = 1, AbaFavoritas = 2, AbaPlaylists = 3;
    public const string IdPlaylist = "playlist:";   // linhas da aba Playlists (nao sao musicas)
    const string GMais = "", GVoltar = "", GAleatorio = "", GTocarPequeno = "";

    readonly ToolTip dicas = new ToolTip();
    readonly TextBox busca;
    readonly Label status, vazio, titulo, info, tempo, total;
    readonly Label bTocar, bAnterior, bProxima, bFavorita, bPlaylist, bContinuar, bVolume;
    // Barra em cima da lista na aba Playlists: "Nova playlist" ou "< Nome   Aleatório  Tocar"
    readonly Panel barraPlaylist;
    readonly Label plVoltar, plNome, plNova, plAleatorio, plTocar;
    Playlist aberta;   // playlist aberta na aba (null = mostra todas)
    readonly BotaoAba[] abas;
    readonly ListaFaixas lista;
    readonly ChaveFonte fonte;
    readonly CapaGrande capa;
    readonly Deslizador progresso, volume;
    readonly Timer relogio;
    readonly Icon icone;
    int aba = AbaResultados;
    List<Faixa> resultados = new List<Faixa>();
    bool resultadosSaoLista;   // link de playlist colado: toca na ordem
    int geracaoBusca, volumeAntesDoMudo = 70;
    string textoStatus = "";
    bool statusErro;

    public int Aba { get { return aba; } }
    public ListaFaixas Lista { get { return lista; } }
    public string TextoStatus { get { return status.Text; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ClassStyle |= 0x20000;   // sombra
            return cp;
        }
    }

    public JanelaMusica()
    {
        Atual = this;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Rectangle tela = Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea;
        Size = new Size(500, Math.Min(740, tela.Height - 40));
        Location = new Point(tela.X + (tela.Width - Width) / 2, tela.Y + (tela.Height - Height) / 2);
        BackColor = Tema.Borda;
        Padding = new Padding(1);
        ShowInTaskbar = true;
        Text = "Música " + Tema.Ponto.Trim() + " " + Config.Nome;
        KeyPreview = true;
        icone = Tema.CriarIcone(32);
        Icon = icone;

        Panel raiz = Painel(DockStyle.Fill, Tema.Fundo);

        // ---- Cabecalho ----
        Panel cab = Painel(DockStyle.Top, Tema.Fundo);
        cab.Height = 46;
        Label nome = Rotulo("♪  Música", Tema.Titulo, Tema.Texto, Tema.Fundo);
        nome.Location = new Point(14, 0);
        nome.Size = new Size(220, 46);
        nome.TextAlign = ContentAlignment.MiddleLeft;
        Label fechar = BotaoTopo("r");
        fechar.MouseEnter += delegate { fechar.BackColor = Tema.Fechar; fechar.ForeColor = Color.White; };
        fechar.MouseLeave += delegate { fechar.BackColor = Tema.Fundo; fechar.ForeColor = Tema.Suave; };
        fechar.MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Close(); };
        dicas.SetToolTip(fechar, "Fechar (Esc). A música continua tocando.");
        Label minimizar = BotaoTopo("0");
        minimizar.MouseEnter += delegate { minimizar.BackColor = Tema.Campo; };
        minimizar.MouseLeave += delegate { minimizar.BackColor = Tema.Fundo; };
        minimizar.MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) WindowState = FormWindowState.Minimized; };
        dicas.SetToolTip(minimizar, "Minimizar");
        MouseEventHandler arrastar = delegate(object s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            Nativo.ReleaseCapture();
            Nativo.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
        };
        cab.MouseDown += arrastar;
        nome.MouseDown += arrastar;
        cab.Controls.AddRange(new Control[] { nome, minimizar, fechar });

        // ---- Busca ----
        Panel barraBusca = Painel(DockStyle.Top, Tema.Fundo);
        barraBusca.Height = 48;
        barraBusca.Padding = new Padding(14, 2, 14, 8);
        Panel caixa = Painel(DockStyle.Fill, Tema.Campo);
        caixa.Padding = new Padding(12, 9, 12, 0);
        busca = new TextBox();
        busca.BorderStyle = BorderStyle.None;
        busca.Dock = DockStyle.Fill;
        busca.BackColor = Tema.Campo;
        busca.ForeColor = Tema.Texto;
        busca.Font = Tema.Normal;
        busca.HandleCreated += delegate { DicaDaBusca(); };
        caixa.Controls.Add(busca);
        // Onde buscar: catalogo do YouTube Music ou o YouTube normal
        fonte = new ChaveFonte();
        fonte.Dock = DockStyle.Right;
        fonte.Width = 168;
        fonte.Direita = Musica.BuscaYoutube;
        fonte.Mudou += delegate
        {
            Musica.BuscaYoutube = fonte.Direita;
            Musica.SalvarEstado();
            DicaDaBusca();
            string v0, l0;
            if (busca.Text.Trim().Length > 0 && !YtMusica.LerLink(busca.Text, out v0, out l0)) Buscar();
            busca.Focus();
        };
        dicas.SetToolTip(fonte, "Músicas: catálogo do YouTube Music (versões oficiais)\nYouTube: todos os vídeos (ao vivo, covers, remixes, mixes)");
        Panel espaco = Painel(DockStyle.Right, Tema.Fundo);
        espaco.Width = 8;
        barraBusca.Controls.Add(caixa);
        barraBusca.Controls.Add(espaco);
        barraBusca.Controls.Add(fonte);

        status = Rotulo("", Tema.Pequena, Tema.Suave, Tema.Fundo);
        status.Dock = DockStyle.Top;
        status.Height = 22;
        status.Padding = new Padding(16, 0, 12, 0);
        status.TextAlign = ContentAlignment.MiddleLeft;
        status.AutoEllipsis = true;
        status.MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) CliqueStatus(); };

        // ---- Abas ----
        Panel barraAbas = Painel(DockStyle.Top, Tema.Fundo);
        barraAbas.Height = 42;
        string[] nomes = { "Resultados", "Fila", "Favoritas", "Playlists" };
        abas = new BotaoAba[nomes.Length];
        int x = 6;
        for (int i = 0; i < nomes.Length; i++)
        {
            BotaoAba a = new BotaoAba(nomes[i]);
            a.Height = 42;
            a.Location = new Point(x, 0);
            x += a.Width;
            int qual = i;
            a.MouseDown += delegate { MostrarAba(qual); };
            abas[i] = a;
        }
        barraAbas.Controls.AddRange(abas);

        // ---- Lista ----
        Panel meio = Painel(DockStyle.Fill, Tema.Fundo);
        lista = new ListaFaixas();
        lista.DoubleClick += delegate { if (lista.SelectedIndex >= 0) TocarItem(lista.SelectedIndex); };
        lista.ContextMenuStrip = CoresMenu.NovoMenu();
        lista.ContextMenuStrip.Opening += MenuDaLista;
        vazio = Rotulo("", Tema.Normal, Tema.Suave, Tema.Fundo);
        vazio.Dock = DockStyle.Fill;
        vazio.TextAlign = ContentAlignment.MiddleCenter;
        vazio.Padding = new Padding(30, 0, 30, 40);
        meio.Controls.Add(lista);
        meio.Controls.Add(vazio);

        barraPlaylist = Painel(DockStyle.Top, Tema.Fundo);
        barraPlaylist.Height = 44;
        barraPlaylist.Visible = false;
        plVoltar = BotaoBarra(GVoltar, GlifoPequeno, "Voltar para as playlists (Backspace)", delegate { AbrirPlaylist(null); });
        plVoltar.Dock = DockStyle.Left;
        plVoltar.Width = 40;
        plNome = Rotulo("", Tema.Negrito, Tema.Texto, Tema.Fundo);
        plNome.Dock = DockStyle.Fill;
        plNome.TextAlign = ContentAlignment.MiddleLeft;
        plNome.Padding = new Padding(10, 0, 0, 0);
        plNome.AutoEllipsis = true;
        plNova = BotaoBarra("+  Nova playlist", Tema.Negrito, "Criar uma playlist", delegate { NovaPlaylist(null); });
        plNova.Dock = DockStyle.Right;
        plNova.Width = 140;
        plAleatorio = BotaoBarra(GAleatorio, GlifoPequeno, "Tocar a playlist em ordem aleatória", delegate { if (aberta != null) Musica.TocarPlaylist(aberta, 0, true); });
        plAleatorio.Dock = DockStyle.Right;
        plAleatorio.Width = 44;
        plTocar = BotaoBarra(GTocarPequeno, GlifoPequeno, "Tocar a playlist do começo", delegate { if (aberta != null) Musica.TocarPlaylist(aberta, 0, false); });
        plTocar.Dock = DockStyle.Right;
        plTocar.Width = 44;
        Panel margemBarra = Painel(DockStyle.Right, Tema.Fundo);
        margemBarra.Width = 8;
        barraPlaylist.Controls.AddRange(new Control[] { plNome, plVoltar, plAleatorio, plTocar, plNova, margemBarra });
        barraPlaylist.Padding = new Padding(8, 4, 0, 4);
        meio.Controls.Add(barraPlaylist);   // por ultimo: encaixa em cima antes da lista

        // ---- Player ----
        Panel player = Painel(DockStyle.Bottom, Tema.Painel);
        player.Height = 172;
        int w = Width - 2;
        capa = new CapaGrande();
        capa.Bounds = new Rectangle(16, 16, 64, 64);
        titulo = Rotulo("", Tema.Negrito, Tema.Texto, Tema.Painel);
        titulo.Bounds = new Rectangle(92, 20, w - 92 - 100, 24);
        titulo.AutoEllipsis = true;
        info = Rotulo("", Tema.Pequena, Tema.Suave, Tema.Painel);
        info.Bounds = new Rectangle(92, 46, w - 92 - 100, 20);
        info.AutoEllipsis = true;
        bFavorita = Botao(GCoracao, Glifo, "Favoritar", delegate { Musica.AlternarFavorita(Musica.Atual); });
        bFavorita.Bounds = new Rectangle(w - 56, 26, 40, 40);
        bPlaylist = Botao(GMais, Glifo, "Adicionar a uma playlist", delegate
        {
            Faixa f = Musica.Atual;
            if (f == null) return;
            ContextMenuStrip m = CoresMenu.NovoMenu();
            PreencherPlaylists(m.Items, f);
            m.Show(bPlaylist, new Point(0, bPlaylist.Height));
        });
        bPlaylist.Bounds = new Rectangle(w - 96, 26, 40, 40);

        tempo = Rotulo("0:00", Tema.Pequena, Tema.Suave, Tema.Painel);
        tempo.Bounds = new Rectangle(8, 94, 50, 24);
        tempo.TextAlign = ContentAlignment.MiddleRight;
        progresso = new Deslizador();
        progresso.BackColor = Tema.Painel;
        progresso.Bounds = new Rectangle(60, 91, w - 120, 30);
        progresso.Mexeu += delegate { tempo.Text = Faixa.Tempo(progresso.Valor); };
        progresso.Soltou += delegate { Musica.Ir(progresso.Valor); };
        total = Rotulo("0:00", Tema.Pequena, Tema.Suave, Tema.Painel);
        total.Bounds = new Rectangle(w - 58, 94, 50, 24);
        total.TextAlign = ContentAlignment.MiddleLeft;

        int meioX = w / 2;
        bContinuar = Botao(GContinuar, GlifoPequeno, "", delegate { Musica.AlternarContinuar(); });
        bContinuar.Bounds = new Rectangle(16, 128, 40, 36);
        bAnterior = Botao(GAnterior, Glifo, "Anterior (Ctrl + Esquerda)", delegate { Musica.Anterior(); });
        bAnterior.Bounds = new Rectangle(meioX - 84, 126, 44, 40);
        bTocar = Botao(GTocar, GlifoGrande, "Tocar ou pausar (Espaço)", delegate { Musica.PausarOuContinuar(); });
        bTocar.Bounds = new Rectangle(meioX - 28, 122, 56, 48);
        bProxima = Botao(GProxima, Glifo, "Próxima (Ctrl + Direita)", delegate { Musica.Proxima(); });
        bProxima.Bounds = new Rectangle(meioX + 40, 126, 44, 40);
        bVolume = Botao(GVolume, GlifoPequeno, "Volume (clique para mudo)", delegate
        {
            if (Musica.Volume > 0) { volumeAntesDoMudo = Musica.Volume; Musica.DefinirVolume(0); }
            else Musica.DefinirVolume(Math.Max(10, volumeAntesDoMudo));
            volume.Valor = Musica.Volume;
            AtualizarVolume();
            Musica.SalvarEstado();
        });
        bVolume.Bounds = new Rectangle(w - 150, 128, 34, 36);
        volume = new Deslizador();
        volume.BackColor = Tema.Painel;
        volume.Bounds = new Rectangle(w - 118, 131, 106, 30);
        volume.Valor = Musica.Volume;
        volume.Mexeu += delegate { Musica.DefinirVolume(volume.Valor); AtualizarVolume(); };
        volume.Soltou += delegate { Musica.SalvarEstado(); };
        MouseEventHandler roda = delegate(object s, MouseEventArgs e)
        {
            Musica.DefinirVolume(Musica.Volume + (e.Delta > 0 ? 5 : -5));
            volume.Valor = Musica.Volume;
            AtualizarVolume();
            Musica.SalvarEstado();
        };
        volume.MouseWheel += roda;
        bVolume.MouseWheel += roda;
        player.Controls.AddRange(new Control[] { capa, titulo, info, bPlaylist, bFavorita, tempo, progresso, total,
                                                 bContinuar, bAnterior, bTocar, bProxima, bVolume, volume });

        raiz.Controls.AddRange(new Control[] { meio, player, barraAbas, status, barraBusca, cab });
        Controls.Add(raiz);

        relogio = new Timer();
        relogio.Interval = 333;
        relogio.Tick += delegate { AtualizarTempo(); };
        relogio.Start();

        Musica.Mudou += Atualizar;
        aba = Musica.Fila.Count > 0 ? AbaFila : AbaResultados;
        MostrarAba(aba);
        Atualizar();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        busca.Focus();
    }

    // ---- Montagem ----
    static Panel Painel(DockStyle d, Color c)
    {
        Panel p = new Panel();
        p.Dock = d;
        p.BackColor = c;
        return p;
    }

    static Label Rotulo(string t, Font f, Color cor, Color fundo)
    {
        Label l = new Label();
        l.Text = t;
        l.Font = f;
        l.ForeColor = cor;
        l.BackColor = fundo;
        l.UseMnemonic = false;
        return l;
    }

    static Label BotaoTopo(string simbolo)
    {
        Label l = Rotulo(simbolo, Tema.Simbolo, Tema.Suave, Tema.Fundo);
        l.Dock = DockStyle.Right;
        l.Width = 46;
        l.TextAlign = ContentAlignment.MiddleCenter;
        l.Cursor = Cursors.Hand;
        return l;
    }

    Label Botao(string glifo, Font f, string dica, EventHandler clique)
    {
        Label l = Rotulo(glifo, f, Tema.Texto, Tema.Painel);
        l.TextAlign = ContentAlignment.MiddleCenter;
        l.Cursor = Cursors.Hand;
        l.MouseEnter += delegate { l.BackColor = Tema.CampoSob; };
        l.MouseLeave += delegate { l.BackColor = Tema.Painel; };
        l.MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) clique(l, EventArgs.Empty); };
        if (dica.Length > 0) dicas.SetToolTip(l, dica);
        return l;
    }

    Label BotaoBarra(string texto, Font f, string dica, EventHandler clique)
    {
        Label l = Rotulo(texto, f, Tema.Texto, Tema.Fundo);
        l.TextAlign = ContentAlignment.MiddleCenter;
        l.Cursor = Cursors.Hand;
        l.MouseEnter += delegate { l.BackColor = Tema.Campo; };
        l.MouseLeave += delegate { l.BackColor = Tema.Fundo; };
        l.MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) clique(l, EventArgs.Empty); };
        if (dica.Length > 0) dicas.SetToolTip(l, dica);
        return l;
    }

    // ---- Abas e lista ----
    bool VendoPlaylists { get { return aba == AbaPlaylists && aberta == null; } }

    List<Faixa> ListaDaAba()
    {
        if (aba == AbaFila) return Musica.Fila;
        if (aba == AbaFavoritas) return Musica.Favoritas;
        if (aba == AbaPlaylists)
        {
            if (aberta != null && !Musica.Playlists.Contains(aberta)) aberta = null;   // foi apagada
            if (aberta != null) return aberta.Faixas;
            // cada playlist vira uma linha: nome, resumo e a capa da primeira musica
            List<Faixa> linhas = new List<Faixa>();
            for (int i = 0; i < Musica.Playlists.Count; i++)
            {
                Playlist p = Musica.Playlists[i];
                Faixa l = new Faixa();
                l.Id = IdPlaylist + i;
                l.Titulo = p.Nome;
                l.Artista = p.Resumo;
                l.Capa = p.Faixas.Count > 0 ? p.Faixas[0].Capa : "";
                linhas.Add(l);
            }
            return linhas;
        }
        return resultados;
    }

    public void MostrarAba(int i)
    {
        aba = i;
        for (int k = 0; k < abas.Length; k++) abas[k].Ativa = k == i;
        RecarregarLista();
    }

    // null = volta para a lista de playlists
    public void AbrirPlaylist(Playlist p)
    {
        aberta = p;
        if (aba != AbaPlaylists) MostrarAba(AbaPlaylists); else RecarregarLista();
        lista.ClearSelected();
        if (lista.Items.Count > 0) lista.TopIndex = 0;
    }

    public Playlist PlaylistAberta { get { return aberta; } }

    public Playlist NovaPlaylist(Faixa adicionar)
    {
        string erro = null;
        string nome = "";
        while (true)
        {
            nome = PedirNome.Pedir(this, "Nova playlist", nome, "Criar", erro);
            if (nome == null) return null;
            Playlist p = Musica.CriarPlaylist(nome, out erro);
            if (p == null) continue;
            if (adicionar != null) { Musica.AdicionarNaPlaylist(p, adicionar); Mensagem("Adicionada à playlist “" + p.Nome + "”"); }
            else Mensagem("Playlist “" + p.Nome + "” criada" + Tema.Ponto + "botão direito numa música → Adicionar à playlist");
            return p;
        }
    }

    void RenomearPlaylist(Playlist p)
    {
        string erro = null, nome = p.Nome;
        while (true)
        {
            nome = PedirNome.Pedir(this, "Renomear playlist", nome, "Salvar", erro);
            if (nome == null) return;
            if (Musica.RenomearPlaylist(p, nome, out erro)) return;
        }
    }

    void ApagarPlaylist(Playlist p)
    {
        string q = p.Faixas.Count == 0 ? "" : " (" + (p.Faixas.Count == 1 ? "1 música" : p.Faixas.Count + " músicas") + ")";
        if (MessageBox.Show(this, "Apagar a playlist “" + p.Nome + "”" + q + "?\n\nAs músicas continuam nas favoritas e no cache; só a lista some.",
                "Apagar playlist", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        if (aberta == p) aberta = null;
        Musica.ApagarPlaylist(p);
        Mensagem("Playlist “" + p.Nome + "” apagada");
    }

    public void SalvarFilaComoPlaylist()
    {
        if (Musica.Fila.Count == 0) return;
        Playlist p = NovaPlaylist(null);
        if (p == null) return;
        int n = Musica.AdicionarNaPlaylist(p, Musica.Fila);
        Mensagem("A fila virou a playlist “" + p.Nome + "” (" + (n == 1 ? "1 música" : n + " músicas") + ")");
    }

    // As playlists como itens de menu: marcada = a musica ja esta nela (clicar tira)
    void PreencherPlaylists(ToolStripItemCollection itens, Faixa f)
    {
        foreach (Playlist p in Musica.Playlists)
        {
            Playlist pp = p;
            bool tem = p.Tem(f.Id);
            ToolStripMenuItem it = new ToolStripMenuItem(p.Nome.Replace("&", "&&"));
            it.Checked = tem;
            it.Click += delegate
            {
                if (tem) { Musica.TirarDaPlaylist(pp, f.Id); Mensagem("Tirada da playlist “" + pp.Nome + "”"); }
                else { Musica.AdicionarNaPlaylist(pp, f); Mensagem("Adicionada à playlist “" + pp.Nome + "”"); }
            };
            itens.Add(it);
        }
        if (Musica.Playlists.Count > 0) itens.Add(new ToolStripSeparator());
        itens.Add("Nova playlist…", null, delegate { NovaPlaylist(f); });
    }

    ToolStripMenuItem SubmenuPlaylists(Faixa f, ToolStrip pai)
    {
        ToolStripMenuItem m = new ToolStripMenuItem("Adicionar à playlist");
        m.DropDown.Renderer = pai.Renderer;   // o submenu nao herda o tema escuro sozinho
        m.DropDown.BackColor = Tema.Painel;
        m.DropDown.ForeColor = Tema.Texto;
        m.DropDown.Font = Tema.Normal;
        PreencherPlaylists(m.DropDownItems, f);
        return m;
    }

    void Mensagem(string t)
    {
        textoStatus = t;
        statusErro = false;
        MostrarStatus();
    }

    void RecarregarLista()
    {
        List<Faixa> l = ListaDaAba();
        int destaque = -1;
        Faixa a = Musica.Atual;
        if (aba == AbaFila) destaque = Musica.Indice;
        else if (a != null && !VendoPlaylists) destaque = l.FindIndex(f => f.Id == a.Id);
        lista.Definir(l, destaque);
        string atalho = Config.Atalhos[Config.AbrirMusica].ToString();
        if (l.Count == 0)
        {
            vazio.Text = aba == AbaFila ? "A fila está vazia.\n\nDê dois cliques numa música para tocar. Quando a fila acabar, o player segue com músicas parecidas."
                       : aba == AbaFavoritas ? "Nenhuma favorita ainda.\n\nClique no coração da música que está tocando, ou com o botão direito numa música."
                       : aba == AbaPlaylists && aberta == null ? "Nenhuma playlist ainda.\n\nClique em “Nova playlist” aqui em cima, ou com o botão direito numa música → Adicionar à playlist."
                       : aba == AbaPlaylists ? "Esta playlist está vazia.\n\nBotão direito em qualquer música (busca, fila ou favoritas) → Adicionar à playlist → " + aberta.Nome + "."
                       : "Busque uma música, artista ou álbum lá em cima, ou cole um link do YouTube.\n\nEnter busca" + Tema.Ponto + "Espaço pausa" +
                         Tema.Ponto + atalho + " abre e fecha\nAs teclas de mídia do teclado também funcionam.";
            vazio.Visible = true;
            lista.Visible = false;
        }
        else { vazio.Visible = false; lista.Visible = true; }

        // Barra da aba Playlists
        barraPlaylist.Visible = aba == AbaPlaylists;
        if (aba == AbaPlaylists)
        {
            bool dentro = aberta != null;
            plVoltar.Visible = plAleatorio.Visible = plTocar.Visible = dentro;
            plNova.Visible = !dentro;
            plNome.Text = dentro ? aberta.Nome + "   " + aberta.Resumo
                        : Musica.Playlists.Count == 0 ? "" : Musica.Playlists.Count == 1 ? "1 playlist" : Musica.Playlists.Count + " playlists";
            plNome.ForeColor = dentro ? Tema.Texto : Tema.Suave;
            plNome.Font = dentro ? Tema.Negrito : Tema.Normal;
            plAleatorio.Enabled = plTocar.Enabled = dentro && aberta.Faixas.Count > 0;
        }

        abas[AbaFila].Text = Musica.Fila.Count > 0 ? "Fila (" + Musica.Fila.Count + ")" : "Fila";
        int x = abas[0].Left;
        foreach (BotaoAba b in abas)
        {
            b.Width = TextRenderer.MeasureText(b.Text, Tema.Aba).Width + 28;
            b.Left = x;
            x += b.Width;
        }
    }

    void TocarItem(int i)
    {
        List<Faixa> l = ListaDaAba();
        if (i < 0 || i >= l.Count) return;
        if (aba == AbaFila) Musica.Tocar(i);
        else if (aba == AbaFavoritas) Musica.TocarLista(Musica.Favoritas, i);
        else if (VendoPlaylists) AbrirPlaylist(Musica.Playlists[i]);
        else if (aba == AbaPlaylists) Musica.TocarPlaylist(aberta, i, false);
        else if (resultadosSaoLista) Musica.TocarLista(resultados, i);
        else Musica.TocarAgora(resultados[i]);
    }

    void MenuDaLista(object sender, System.ComponentModel.CancelEventArgs e)
    {
        ContextMenuStrip m = (ContextMenuStrip)sender;
        m.Items.Clear();
        int i = lista.SelectedIndex;
        List<Faixa> l = ListaDaAba();
        if (i < 0 || i >= l.Count) { e.Cancel = true; return; }
        if (VendoPlaylists) { MenuDaPlaylist(m, Musica.Playlists[i]); return; }
        Faixa f = l[i];
        ToolStripMenuItem tocar = new ToolStripMenuItem("Tocar agora");
        tocar.Font = Tema.Negrito;
        tocar.Click += delegate { TocarItem(i); };
        m.Items.Add(tocar);
        if (aba != AbaFila)
        {
            m.Items.Add("Tocar em seguida", null, delegate { Musica.TocarEmSeguida(f); });
            m.Items.Add("Adicionar à fila", null, delegate { Musica.Adicionar(f); });
        }
        m.Items.Add("Tocar o mix desta música", null, delegate { Musica.TocarAgora(f); });
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(Musica.EhFavorita(f.Id) ? "Tirar das favoritas" : "Favoritar", null, delegate { Musica.AlternarFavorita(f); });
        m.Items.Add(SubmenuPlaylists(f, m));
        m.Items.Add("Copiar link", null, delegate { try { Clipboard.SetText(f.Link); } catch { } });
        if (aba == AbaFila)
        {
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Tirar da fila (Delete)", null, delegate { Musica.Remover(i); });
            m.Items.Add("Salvar a fila como playlist…", null, delegate { SalvarFilaComoPlaylist(); });
            m.Items.Add("Limpar a fila", null, delegate { Musica.LimparFila(); });
        }
        if (aba == AbaPlaylists && aberta != null)
        {
            Playlist p = aberta;
            m.Items.Add(new ToolStripSeparator());
            ToolStripItem subir = m.Items.Add("Subir", null, delegate { Musica.MoverNaPlaylist(p, i, i - 1); lista.SelectedIndex = i - 1; });
            subir.Enabled = i > 0;
            ToolStripItem descer = m.Items.Add("Descer", null, delegate { Musica.MoverNaPlaylist(p, i, i + 1); lista.SelectedIndex = i + 1; });
            descer.Enabled = i < p.Faixas.Count - 1;
            m.Items.Add("Tirar da playlist (Delete)", null, delegate { Musica.TirarDaPlaylist(p, f.Id); });
        }
    }

    void MenuDaPlaylist(ContextMenuStrip m, Playlist p)
    {
        bool tem = p.Faixas.Count > 0;
        ToolStripMenuItem abrir = new ToolStripMenuItem("Abrir");
        abrir.Font = Tema.Negrito;
        abrir.Click += delegate { AbrirPlaylist(p); };
        m.Items.Add(abrir);
        m.Items.Add("Tocar", null, delegate { Musica.TocarPlaylist(p, 0, false); }).Enabled = tem;
        m.Items.Add("Tocar em ordem aleatória", null, delegate { Musica.TocarPlaylist(p, 0, true); }).Enabled = tem;
        m.Items.Add("Adicionar tudo à fila", null, delegate
        {
            foreach (Faixa f in p.Faixas) Musica.Adicionar(f);
            Mensagem((p.Faixas.Count == 1 ? "1 música" : p.Faixas.Count + " músicas") + " de “" + p.Nome + "” na fila");
        }).Enabled = tem;
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("Renomear…", null, delegate { RenomearPlaylist(p); });
        m.Items.Add("Apagar playlist…", null, delegate { ApagarPlaylist(p); });
    }

    // ---- Busca ----
    void DicaDaBusca()
    {
        if (!busca.IsHandleCreated) return;
        Nativo.SendMessageTexto(busca.Handle, 0x1501, new IntPtr(1), Musica.BuscaYoutube   // EM_SETCUEBANNER
            ? "Buscar no YouTube (ao vivo, covers, remixes...) ou colar um link"
            : "Buscar música ou artista, ou colar um link do YouTube");
    }

    void Buscar()
    {
        string q = busca.Text.Trim();
        if (q.Length == 0) return;
        int g = ++geracaoBusca;
        bool noYoutube = Musica.BuscaYoutube;
        textoStatus = noYoutube ? "Buscando no YouTube…" : "Buscando…";
        statusErro = false;
        MostrarStatus();
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<Faixa> r = null;
            string erro = null, v, li;
            bool link = YtMusica.LerLink(q, out v, out li);
            try
            {
                if (link) r = YtMusica.Proximas(v, li ?? (v != null ? "RDAMVM" + v : null));
                else r = noYoutube ? YtMusica.BuscarYoutube(q) : YtMusica.Buscar(q);
            }
            catch (Exception ex) { erro = ex.Message; App.Log("Busca de música: " + ex.Message); }
            if (!link && (r == null || r.Count == 0) && YtDlp.Caminho != null)
                try { r = YtDlp.Buscar(q); erro = null; } catch (Exception ex2) { if (erro == null) erro = ex2.Message; }
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (g != geracaoBusca || IsDisposed) return;
                    resultados = r ?? new List<Faixa>();
                    resultadosSaoLista = link && li != null;
                    statusErro = r == null;
                    textoStatus = r == null ? "A busca falhou: " + erro
                                : r.Count == 0 ? "Nada encontrado para “" + q + "”"
                                : r.Count + (link ? " músicas no link" : noYoutube ? " vídeos do YouTube" : " músicas") + Tema.Ponto + "dois cliques tocam" + Tema.Ponto + "botão direito tem mais opções";
                    MostrarAba(AbaResultados);
                    lista.TopIndex = 0;
                    MostrarStatus();
                });
            }
            catch { }
        });
    }

    // ---- Estado ----
    void MostrarStatus()
    {
        string t;
        bool erro = false, clicavel = false;
        if (YtDlp.Progresso >= 0) t = "Instalando o yt-dlp… " + YtDlp.Progresso + "%";
        else if (YtDlp.Caminho == null) { t = "Falta o yt-dlp, o programa que baixa o áudio. Clique aqui para instalar (24 MB, site oficial)."; erro = true; clicavel = true; }
        else if (Musica.Status.Length > 0) { t = Musica.Status; erro = !Musica.Status.StartsWith("Buscando"); }
        else { t = textoStatus; erro = statusErro; }
        status.Text = t;
        status.ForeColor = clicavel ? Color.FromArgb(196, 170, 255) : erro ? Tema.Perigo : Tema.Suave;
        status.Cursor = clicavel ? Cursors.Hand : Cursors.Default;
        dicas.SetToolTip(status, t.Length > 60 ? t : "");
    }

    void CliqueStatus()
    {
        if (YtDlp.Caminho != null || YtDlp.Progresso >= 0) return;
        YtDlp.Instalar(
            delegate(int p) { try { BeginInvoke((MethodInvoker)MostrarStatus); } catch { } },
            delegate(string erro)
            {
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        textoStatus = erro == null ? "yt-dlp instalado. Já pode tocar." : "Não deu para instalar o yt-dlp: " + erro;
                        statusErro = erro != null;
                        MostrarStatus();
                    });
                }
                catch { }
            });
        MostrarStatus();
    }

    void AtualizarVolume()
    {
        bVolume.Text = Musica.Volume == 0 ? GMudo : GVolume;
    }

    // O volume mudou por fora (botao que gira no teclado): a barra acompanha
    public void SincronizarVolume()
    {
        volume.Valor = Musica.Volume;
        AtualizarVolume();
    }

    void Atualizar()
    {
        if (IsDisposed) return;
        Faixa f = Musica.Atual;
        titulo.Text = f != null ? f.Titulo : "Nada tocando";
        info.Text = f == null ? "Busque uma música para começar"
                  : Musica.Carregando ? "Carregando…" + (f.Artista.Length > 0 ? "  " + f.Artista : "")
                  : f.Info;
        bTocar.Text = Musica.Tocando || Musica.Carregando ? GPausar : GTocar;
        bool fav = f != null && Musica.EhFavorita(f.Id);
        bFavorita.Text = fav ? GCoracaoCheio : GCoracao;
        bFavorita.ForeColor = fav ? Tema.Destaque : Tema.Texto;
        dicas.SetToolTip(bFavorita, fav ? "Tirar das favoritas" : "Favoritar");
        bContinuar.ForeColor = Musica.Continuar ? Tema.Destaque : Tema.Suave;
        dicas.SetToolTip(bContinuar, Musica.Continuar ? "Quando a fila acabar, segue com músicas parecidas (ligado)"
                                                      : "Quando a fila acabar, para (clique para seguir com músicas parecidas)");
        if (capa.Url != (f != null ? f.Capa : null)) { capa.Url = f != null ? f.Capa : null; capa.Invalidate(); }
        if (!volume.Arrastando) volume.Valor = Musica.Volume;
        AtualizarVolume();
        MostrarStatus();
        RecarregarLista();
        AtualizarTempo();
    }

    void AtualizarTempo()
    {
        if (progresso.Arrastando) return;
        double d = Musica.Duracao, p = Musica.Posicao;
        progresso.Maximo = Math.Max(1, (int)d);
        progresso.Valor = (int)p;
        tempo.Text = Faixa.Tempo(p);
        total.Text = d > 0 ? Faixa.Tempo(d) : "-:--";
    }

    // ---- Teclas ----
    protected override bool ProcessCmdKey(ref Message msg, Keys k)
    {
        if (k == Keys.Escape) { Close(); return true; }
        if (k == (Keys.Control | Keys.F) || k == (Keys.Control | Keys.L)) { busca.Focus(); busca.SelectAll(); return true; }
        if (k == Keys.Enter && busca.Focused) { Buscar(); return true; }
        if (k == Keys.Enter && lista.Focused && lista.SelectedIndex >= 0) { TocarItem(lista.SelectedIndex); return true; }
        if (k == Keys.Space && !busca.Focused) { Musica.PausarOuContinuar(); return true; }
        if (k == Keys.Delete && lista.Focused && aba == AbaFila && lista.SelectedIndex >= 0) { Musica.Remover(lista.SelectedIndex); return true; }
        if (k == Keys.Delete && lista.Focused && aba == AbaPlaylists && aberta != null && lista.SelectedIndex >= 0 && lista.SelectedIndex < aberta.Faixas.Count)
        { Musica.TirarDaPlaylist(aberta, aberta.Faixas[lista.SelectedIndex].Id); return true; }
        if (k == Keys.Back && !busca.Focused && aba == AbaPlaylists && aberta != null) { AbrirPlaylist(null); return true; }
        if (k == (Keys.Control | Keys.Right)) { Musica.Proxima(); return true; }
        if (k == (Keys.Control | Keys.Left)) { Musica.Anterior(); return true; }
        if (k == (Keys.Control | Keys.Up)) { Musica.DefinirVolume(Musica.Volume + 5); Atualizar(); Musica.SalvarEstado(); return true; }
        if (k == (Keys.Control | Keys.Down)) { Musica.DefinirVolume(Musica.Volume - 5); Atualizar(); Musica.SalvarEstado(); return true; }
        if (k == Keys.Down && busca.Focused && lista.Items.Count > 0)
        {
            lista.Focus();
            if (lista.SelectedIndex < 0) lista.SelectedIndex = 0;
            return true;
        }
        if (k == (Keys.Control | Keys.Tab)) { MostrarAba((aba + 1) % abas.Length); return true; }
        return base.ProcessCmdKey(ref msg, k);
    }

    // Para os testes
    public void BuscarTexto(string q) { busca.Text = q; Buscar(); }
    public void EscolherYoutube(bool sim) { fonte.Escolher(sim); }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (Atual == this) Atual = null;
        Musica.Mudou -= Atualizar;
        relogio.Dispose();
        dicas.Dispose();
        base.OnFormClosed(e);
        Capas.Limpar();
        icone.Dispose();
        App.Aparar();
    }
}


// Atividade no perfil do Discord (Rich Presence): enquanto o player toca,
// aparece "Ouvindo Trajado Tools" com a musica, o artista, a capa e o tempo.
// Fala com o Discord aberto no PC pelo canal local \\.\pipe\discord-ipc-N
// (o mesmo que o Spotify e os jogos usam). Nada passa pela internet aqui.
static class DiscordPresenca
{
    // Aplicativo "Trajado Tools" criado pelo dono no portal do Discord (o nome
    // dele e o que aparece em "Ouvindo ..."). config.ini DiscordAppId troca.
    public const string AppIdPadrao = "1578448380089335980";

    static readonly object trava = new object(), escrita = new object();
    static readonly AutoResetEvent acordar = new AutoResetEvent(false);
    static Thread laco;
    static Faixa faixa;
    static bool tocando;
    static long inicioMs, fimMs;
    static volatile System.IO.Pipes.NamedPipeClientStream pipe;
    static volatile bool semExtras, reenviar;
    public static volatile string Estado = "parado";

    public static string AppId { get { return Config.DiscordAppId.Length > 0 ? Config.DiscordAppId : AppIdPadrao; } }

    static long Agora() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; }

    // Chamado a cada mudanca do player (thread da janela; nao espera nada)
    public static void Atualizar(Faixa f, bool toca, double posicao, double duracao)
    {
        lock (trava)
        {
            faixa = toca ? f : null;
            tocando = toca && f != null;
            inicioMs = Agora() - (long)(Math.Max(0, posicao) * 1000);
            fimMs = duracao > 1 ? inicioMs + (long)(duracao * 1000) : 0;
        }
        if (laco == null && (toca || pipe != null))
        {
            laco = new Thread(Laco);
            laco.IsBackground = true;
            laco.Name = "discord";
            laco.Start();
        }
        acordar.Set();
    }

    public static void MudouConfig() { reenviar = true; acordar.Set(); }

    static void Laco()
    {
        string enviado = null;   // id da musica mostrada; null = nada; "?" = reenviar
        long enviadoInicio = 0;
        DateTime ultimoEnvio = DateTime.MinValue;
        while (true)
        {
            acordar.WaitOne(15000);
            try
            {
                Faixa f;
                bool toca;
                long ini, fim;
                lock (trava) { f = faixa; toca = tocando; ini = inicioMs; fim = fimMs; }
                bool mostrar = toca && Config.DiscordAtividade && AppId.Length > 0;
                string id = mostrar ? f.Id : null;
                if (reenviar) { reenviar = false; enviado = "?"; }

                System.IO.Pipes.NamedPipeClientStream p = pipe;
                if (p == null || !p.IsConnected)
                {
                    Fechar();
                    if (id == null) { enviado = null; Estado = "parado"; continue; }   // nada para mostrar nem limpar
                    enviado = "?";
                    if (!Conectar()) continue;                                         // Discord fechado: tenta em 15 s
                }
                // So o relogio andou (alguns ms entre os avisos): nao reenvia
                if (id == enviado && (id == null || Math.Abs(ini - enviadoInicio) < 3000)) continue;

                // O Discord aceita poucas atualizacoes seguidas: no maximo uma a cada 4 s
                double espera = 4000 - (DateTime.Now - ultimoEnvio).TotalMilliseconds;
                if (espera > 0) { Thread.Sleep((int)espera); acordar.Set(); continue; }

                Enviar(1, Comando(f, ini, fim, mostrar));
                ultimoEnvio = DateTime.Now;
                enviado = id;
                enviadoInicio = ini;
                Estado = id != null ? "mostrando " + f.Titulo : "limpo";
            }
            catch (Exception ex)
            {
                Estado = "erro: " + ex.Message;
                Fechar();
                enviado = "?";
            }
        }
    }

    static bool Conectar()
    {
        for (int i = 0; i < 10; i++)
        {
            System.IO.Pipes.NamedPipeClientStream p = new System.IO.Pipes.NamedPipeClientStream(".", "discord-ipc-" + i,
                System.IO.Pipes.PipeDirection.InOut, System.IO.Pipes.PipeOptions.Asynchronous);
            try { p.Connect(300); }
            catch { p.Dispose(); continue; }
            pipe = p;
            try
            {
                Enviar(0, "{\"v\":1,\"client_id\":" + Json.Aspas(AppId) + "}");
                int op;
                string resp = Ler(p, out op, 5000);
                if (op != 1 || resp.IndexOf("\"READY\"") < 0)
                {
                    Estado = "recusado: " + resp;
                    App.Log("Discord recusou a atividade: " + resp);
                    Fechar();
                    return false;
                }
                Estado = "conectado";
                Thread leitor = new Thread(LerSempre, 64 * 1024);
                leitor.IsBackground = true;
                leitor.Name = "discord-leitor";
                leitor.Start(p);
                return true;
            }
            catch (Exception ex) { Estado = "erro: " + ex.Message; Fechar(); }
        }
        if (!Estado.StartsWith("recusado") && !Estado.StartsWith("erro")) Estado = "Discord fechado";
        return false;
    }

    // Respostas do Discord: responde o ping e percebe quando ele fecha
    static void LerSempre(object o)
    {
        System.IO.Pipes.NamedPipeClientStream p = (System.IO.Pipes.NamedPipeClientStream)o;
        try
        {
            while (true)
            {
                int op;
                string j = Ler(p, out op, 0);
                if (op == 3) { Enviar(4, j); continue; }   // ping -> pong
                if (op == 2) break;                        // o Discord fechou a conversa
                if (j.IndexOf("\"evt\":\"ERROR\"") >= 0)
                {
                    App.Log("Discord recusou a atividade: " + j);
                    // Discord antigo: tenta de novo sem o status na lista de membros e sem o botao
                    if (!semExtras) { semExtras = true; reenviar = true; acordar.Set(); }
                }
            }
        }
        catch { }
        if (pipe == p) { Fechar(); acordar.Set(); }
    }

    static void LerExato(Stream s, byte[] b, int ms)
    {
        int n = 0;
        while (n < b.Length)
        {
            IAsyncResult ar = s.BeginRead(b, n, b.Length - n, null, null);
            if (ms > 0 && !ar.AsyncWaitHandle.WaitOne(ms)) throw new TimeoutException("o Discord não respondeu");
            int r = s.EndRead(ar);
            if (r <= 0) throw new EndOfStreamException();
            n += r;
        }
    }

    static string Ler(Stream s, out int op, int ms)
    {
        byte[] cab = new byte[8];
        LerExato(s, cab, ms);
        op = BitConverter.ToInt32(cab, 0);
        int tam = BitConverter.ToInt32(cab, 4);
        if (tam < 0 || tam > 1024 * 1024) throw new InvalidDataException("resposta estranha do Discord");
        byte[] d = new byte[tam];
        LerExato(s, d, ms);
        return Encoding.UTF8.GetString(d);
    }

    static void Enviar(int op, string json)
    {
        System.IO.Pipes.NamedPipeClientStream p = pipe;
        if (p == null) throw new IOException("sem conexão com o Discord");
        byte[] d = Encoding.UTF8.GetBytes(json);
        byte[] b = new byte[8 + d.Length];
        BitConverter.GetBytes(op).CopyTo(b, 0);
        BitConverter.GetBytes(d.Length).CopyTo(b, 4);
        d.CopyTo(b, 8);
        lock (escrita) { p.Write(b, 0, b.Length); p.Flush(); }
    }

    static void Fechar()
    {
        System.IO.Pipes.NamedPipeClientStream p = pipe;
        pipe = null;
        if (p != null) try { p.Dispose(); } catch { }
    }

    // O Discord pede de 2 a 128 caracteres
    static string Campo(string s)
    {
        s = (s ?? "").Trim();
        if (s.Length > 128) s = s.Substring(0, 127) + "\u2026";
        if (s.Length < 2) s = "\u266A " + s;
        return s;
    }

    // Capa maior para o Discord (a da lista e pequena)
    static string CapaGrande(Faixa f)
    {
        string url = f.Capa;
        // O proxy de imagens do Discord devolve 404 para i.ytimg.com/vi/<id>/hqdefault.jpg e mqdefault.jpg
        // (aparece um "?" no perfil), mas entrega a mesma capa pelo caminho vi_webp (testado em 04/12/2026).
        if (Faixa.IdValido(f.Id) && (string.IsNullOrEmpty(url) || url.Contains("ytimg.com/")))
            return "https://i.ytimg.com/vi_webp/" + f.Id + "/hqdefault.webp";
        if (string.IsNullOrEmpty(url) || !url.StartsWith("https://")) return null;
        url = System.Text.RegularExpressions.Regex.Replace(url, "=w\\d+-h\\d+", "=w544-h544");
        return url.Length <= 256 ? url : null;
    }

    public static string Comando(Faixa f, long ini, long fim, bool mostrar)
    {
        string inicio = "{\"cmd\":\"SET_ACTIVITY\",\"nonce\":\"" + Guid.NewGuid().ToString("N") + "\",\"args\":{\"pid\":" + Process.GetCurrentProcess().Id;
        if (!mostrar) return inicio + "}}";   // sem "activity": limpa o perfil
        StringBuilder a = new StringBuilder("{\"type\":2");   // 2 = "Ouvindo"
        if (!semExtras) a.Append(",\"status_display_type\":2");   // lista de membros: "Ouvindo <musica>"
        a.Append(",\"details\":").Append(Json.Aspas(Campo(f.Titulo)));
        bool link = !semExtras && Config.DiscordLink.Length > 0;   // clicar no nome da musica abre o Instagram do dono
        if (link) a.Append(",\"details_url\":").Append(Json.Aspas(Config.DiscordLink));
        a.Append(",\"state\":").Append(Json.Aspas(Campo(f.Artista.Length > 0 ? f.Artista : Config.Nome)));
        a.Append(",\"timestamps\":{\"start\":").Append(ini);
        if (fim > ini) a.Append(",\"end\":").Append(fim);
        a.Append("},\"assets\":{");
        string capa = CapaGrande(f);
        if (capa != null) a.Append("\"large_image\":").Append(Json.Aspas(capa)).Append(",");
        if (capa != null && link) a.Append("\"large_url\":").Append(Json.Aspas(Config.DiscordLink)).Append(",");   // e clicar na capa tambem
        a.Append("\"large_text\":").Append(Json.Aspas(Campo(f.Album.Length > 0 ? f.Album : f.Titulo))).Append("}");
        if (!semExtras && Faixa.IdValido(f.Id))
            a.Append(",\"buttons\":[{\"label\":\"Ouvir no YouTube\",\"url\":").Append(Json.Aspas(f.Link)).Append("}]");
        a.Append("}");
        return inicio + ",\"activity\":" + a + "}}";
    }

    // Para o teste: conecta com um id e diz o que o Discord respondeu
    public static string TestarConexao(string id)
    {
        string antes = Config.DiscordAppId;
        Config.DiscordAppId = id;
        try
        {
            Fechar();
            bool ok = Conectar();
            string e = Estado;
            Fechar();
            return (ok ? "ok " : "") + e;
        }
        finally { Config.DiscordAppId = antes; }
    }
}


// ---------------------------------------------------------------------
// 10. INICIO
// ---------------------------------------------------------------------
static class Programa
{
    [STAThread]
    static void Main(string[] args)
    {
#if TESTE
        Teste.Rodar(args);
        return;
#else
        // Acao de administrador (o proprio programa, aberto elevado pelo UAC)
        if (args.Length > 1 && args[0] == "--admin") { Environment.Exit(Otimizacao.ExecutarAdmin(args)); return; }
        // Pedido do menu do botao direito
        string acao = args.Length > 1 && args[0] == "--acao" ? args[1] : null;

        bool primeiro;
        using (System.Threading.Mutex unico = new System.Threading.Mutex(true, "ClipHistoricoExe", out primeiro))
        {
            if (!primeiro)   // ja esta aberto: quem faz e ele
            {
                if (acao != null) CanalAcoes.Enviar(acao);
                return;
            }
            App.AcaoInicial = acao;

            System.Threading.Mutex antigo;
            if (System.Threading.Mutex.TryOpenExisting("ClipHistoricoPS", out antigo))
            {
                antigo.Dispose();
                MessageBox.Show(
                    "A vers\u00e3o antiga (PowerShell) ainda est\u00e1 aberta.\n\n" +
                    "Clique com o bot\u00e3o direito no \u00edcone dela perto do rel\u00f3gio, escolha Sair e abra este programa de novo.",
                    "\u00c1rea de transfer\u00eancia", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e)
            {
                App.Log(e.Exception.ToString());
            };

            Application.Run(new App());
            GC.KeepAlive(unico);
        }
#endif
    }
}
