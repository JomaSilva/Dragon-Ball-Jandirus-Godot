using Godot;
using Jandirus.Core.World;

namespace Jandirus.Client;

/// <summary>
/// ============================ A LAVA ILUMINA EM VOLTA (o pedido 275, 2026-12-01) ============================
/// O dono: *"a luz da lava poderia ter o mesmo efeito de iluminacao das tochas e fogo, iluminando a regiao em volta usando o proprio
/// node de iluminacao do godot"*. O pedido 273 deixou a LAVA acesa (`LavaAcesa`: o tile nao escurece); isto acende o que esta EM VOLTA dela
/// -- o chao e quem passa perto --, com o node de luz do motor, como a fogueira.
///
/// UMA LUZ POR BLOCO DE 64x64 CELULAS, E NAO UMA POR CELULA NEM UMA POR ZONA. O Inferno tem 84.427 celulas de lava (o Makyo 34.151; o
/// Vulcanico de 980x980 da `--diaglava` teve 153.812, medido em 2026-12-01): um `Fogo` por celula seriam dezenas de milhares de nodes de
/// luz, e o motor soma no maximo 15 luzes por item desenhado (o shader de canvas: `light_count = flags &amp; 15u`) -- e o item do chao e o
/// quadrante de 16x16 celulas da camada. Uma luz do tamanho do mapa gastaria
/// uma dessas vagas em TODO quadrante da zona: no Inferno o quadrante (16,64) ja recebe 14 tochas e nao tem lava a 4 tiles. Entao a
/// mascara e calculada UMA vez pra zona e FATIADA em blocos alinhados a grade (o lado do `.pedacos`, multiplo de 16: cada quadrante cai
/// num bloco so); nasce um `Fogo` por bloco cuja fatia tem algum texel aceso, do tamanho EXATO do bloco. Bloco sem lava ao alcance nao tem
/// luz e nao gasta vaga. Contado nos mapas (2026-12-01): Inferno 44 blocos acesos, Makyo 38, Vegeta_Cave 7, Earth_Cave 4, Vegeta 2.
/// Sem emenda: a mascara e uma so, e cada luz cobre so o seu bloco.
///
/// A MASCARA E O PERFIL DO FOGO PELA LAVA MAIS PERTO. A radial do `Fogo` (`Fogo.MontarRadial`) vai de branco opaco no centro a branco
/// transparente na borda, linear: a luz que ela soma cai como `1 - d / raio`. Cada texel daqui guarda `1 - d / raio`, com `d` a distancia
/// do CENTRO do texel ao centro da celula de lava mais perto -- o MAXIMO das luzes que um `Fogo` por celula daria, e nao a soma: uma
/// faixa de claridade igual em volta de um lago grande ou pequeno. Zero alem do alcance.
///
/// A SUAVIDADE E ASSADA NA TEXTURA: o motor le a textura da luz 2D com o filtro do ITEM iluminado, e o projeto e todo `Nearest`
/// (`project.godot`, `default_texture_filter=0`) -- um texel por tile sairia em degraus de 32 px. Por isso 4 texels por tile quando o
/// maior lado da zona tem ate 512 celulas (todo mapa pre-feito, e os gerados ate la), e 2 nos maiores: degraus de 8 e de 16 px.
///
/// O NUMERO DA LAVA E O DO `LightCatalog` (`Tools/AssetPipeline/LightCatalog.cs:42`, a regra do `/turf/Other/Lava` do original, que nenhum
/// mapa usa -- os mapas sao `/turf/HDTurfs/LavaHD`): cor `ff5a1e`, raio 128 px (4 tiles), forca 0,85. E a luz e como a do `Fogo`: acesa
/// de dia e de noite (ele nao pergunta a escuridao), somando por cima do ambiente.
///
/// DUAS DIFERENCAS DAS TOCHAS, declaradas: (1) SEM SOMBRA -- a sombra do motor sai do CENTRO da luz, e o centro de um bloco nao e de onde a
/// claridade vem; sem ela a claridade vaza ate o alcance por tras de parede. (2) SEM TREMOR -- com fase sorteada por bloco as divisas
/// entre blocos apareceriam (+-9,5% de cada lado), e com uma fase so a borda de toda a lava do mapa pulsaria junta, o estrobo que o
/// `Fogo` evita sorteando a fase.
///
/// ONDE A LAVA ESTA, pelo que o cliente ja leu ao entrar na zona: nos PRE-FEITOS, as celulas da camada `Chao` do `.pedacos` cujas fontes sao
/// as folhas que o `LavaAcesa.FolhasDeLava` nomeia (o estado "7" da `Waters__anim` nao tem celula em mapa nenhum -- contado no pedido 273);
/// nos GERADOS, a classe `Agua` do terreno quando a paleta diz `LiquidoEhLava` (o Vulcanico). Montada na entrada da zona, todas as texturas
/// no mesmo quadro (o atlas das luzes do motor se remonta uma vez so), apagada na saida (o `World.CarregarZona` chama <see cref="Apagar"/>
/// antes de todo caminho e um dos `Acender` nos dois que tem lava).
///
/// LIMITE DECLARADO (2026-12-01, o pedido 275), o mesmo das tochas do `.luz`, que tambem so nascem na entrada da zona: a celula de lava que
/// um golpe racha (`RacharChao` -> `DerrubarCelula` no servidor; o cliente poe terra no lugar, `World.AplicarEstrago`) continua na mascara
/// ate a zona ser montada de novo -- e nem ai sai, porque a mascara le o `.pedacos` ou o terreno sorteado, e nao o cenario caido. Dito ao
/// dono.
/// =============================================================================================================
/// </summary>
public static class LuzDaLava
{
	private const int T = ZoneCollision.TileSize;

	/// <summary>A cor, o raio e a forca da lava no `LightCatalog` (`Tools/AssetPipeline/LightCatalog.cs:42-43`); o tremor, desligado (ver o cabecalho).</summary>
	public static readonly Color Cor = new("ff5a1e");
	public const int Raio = 128;
	public const float Forca = 0.85f;
	public const bool Tremula = false;

	/// <summary>O lado do bloco de uma luz, em celulas: o do pedaco do `.pedacos` (`PedacosDoMapa.LadoPadrao`), multiplo do quadrante de 16.</summary>
	public const int LadoDoBloco = 64;

	/// <summary>
	/// Ate este lado de zona (em celulas) a mascara sai a 4 texels por tile; acima, a 2. Assim a mascara inteira nunca passa de 2048 texels
	/// de lado (8 blocos a 4, 16 a 2), e a fatia de um bloco e 256x256 (64 KB em L8) ou 128x128.
	/// </summary>
	public const int LadoDaZonaFina = 512;

	private static readonly List<Fogo> _vivas = [];
	private static readonly List<Vector2I> _blocos = [];

	/// <summary>Quantas luzes de lava a zona de agora tem (uma por bloco aceso). Zero sem lava (ou sem janela).</summary>
	public static int Luzes => _vivas.Count;

	/// <summary>Os blocos acesos, em coordenada de bloco (a celula dividida por <see cref="LadoDoBloco"/>).</summary>
	public static IReadOnlyList<Vector2I> Blocos => _blocos;

	/// <summary>Quanto levou a ultima montagem (das celulas as luzes na arvore), em ms. Pro robo e pro log; zero sem luz.</summary>
	public static double MontagemMs { get; private set; }

	/// <summary>Quantas celulas de lava a mascara da zona de agora leva. Zero sem luz.</summary>
	public static int Celulas { get; private set; }

	/// <summary>Texels por tile da mascara de agora (4 ou 2). Zero sem luz.</summary>
	public static int TexelsPorTile { get; private set; }

	private static bool _apagada;

	/// <summary>
	/// DEFEITO INJETADO (robo `--diaglava`): a luz da lava some -- o jogo do pedido 273, a lava acesa e o chao em volta escuro. Esconde os
	/// `Fogo` (a luz e filha de cada um e some junto, como as luzes do teto somem com o ambiente: `Iluminacao.cs`, "ELAS SAO FILHAS DO
	/// AMBIENTE"), sem remontar nada. Falso em jogo.
	/// </summary>
	public static bool ApagadaDeTeste
	{
		get => _apagada;
		set
		{
			_apagada = value;
			foreach (Fogo f in _vivas)
				if (GodotObject.IsInstanceValid(f)) f.Visible = !value;
		}
	}

	/// <summary>
	/// TIRA AS LUZES DA ZONA QUE SAIU, e zera a conta delas: numa zona sem lava o robo le zero em tudo (a regua Z da `--diaglava`, na Terra
	/// depois das zonas de lava).
	/// </summary>
	public static void Apagar()
	{
		foreach (Fogo f in _vivas)
			if (GodotObject.IsInstanceValid(f)) f.QueueFree();
		_vivas.Clear();
		_blocos.Clear();
		MontagemMs = 0;
		Celulas = 0;
		TexelsPorTile = 0;
	}

	/// <summary>
	/// OS VETORES DA CONTA SAO REAPROVEITADOS entre entradas de zona (o molde do `TetoDaZona.Montar`): a mascara do Inferno passa de 4 MB, e
	/// alocada a cada entrada iria direto pro monte de objetos grandes do .NET -- lixo que so sai numa coleta cheia. So crescem.
	/// </summary>
	private static bool[] _lava = [];
	private static float[] _horiz = [];
	private static byte[] _mascara = [];
	private static byte[] _fatia = [];
	private static int[] _esq = [], _dir = [], _v = [];
	private static double[] _z = [];

	private static TV[] Reservar<TV>(ref TV[] vetor, int n)
	{
		if (vetor.Length < n) vetor = new TV[n];
		return vetor;
	}

	/// <summary>
	/// A LAVA DE UM MAPA PRE-FEITO: as celulas da camada `Chao` pintadas com as folhas de lava. O tamanho da zona (o do `manifest.json`)
	/// decide a resolucao e corta os blocos na borda do mapa.
	/// </summary>
	public static void Acender(Node pai, PedacosDoMapa? mapa, CatalogoDeTiles? indice, int largura, int altura)
	{
		ulong t0 = Time.GetTicksUsec();
		if (mapa == null || indice == null || SemTela) return;
		// (sem a camada `Chao`, o -1 nao acha pedaco nenhum; sem as folhas no indice, nenhuma celula casa: as duas saem pelo "sem lava" abaixo)
		int iChao = Array.IndexOf(mapa.Camadas, "Chao");
		var folhas = new HashSet<int>();
		foreach (string nome in LavaAcesa.FolhasDeLava)
			if (indice.Atlas(nome) is { } folha) folhas.Add(folha.Fonte);

		bool[] lava = Reservar(ref _lava, largura * altura);
		Array.Clear(lava, 0, largura * altura);
		int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1, n = 0;
		for (int py = mapa.Cy0; py < mapa.Cy1; py++)
			for (int px = mapa.Cx0; px < mapa.Cx1; px++)
			{
				if (!mapa.Achar(px, py, iChao, out int inicio, out int celulas)) continue;
				for (int i = 0; i < celulas; i++)
				{
					CelulaDePedaco c = mapa.Celula(inicio, i);
					// (a guarda do indice: celula fora do mapa nao entra -- nenhuma nos 5 mapas com lava, contado em 2026-12-01)
					if (c.X < 0 || c.Y < 0 || c.X >= largura || c.Y >= altura || !folhas.Contains(c.Fonte)) continue;
					lava[c.Y * largura + c.X] = true;
					n++;
					x0 = Math.Min(x0, c.X);
					x1 = Math.Max(x1, c.X);
					y0 = Math.Min(y0, c.Y);
					y1 = Math.Max(y1, c.Y);
				}
			}
		if (n == 0) return;
		Plantar(pai, lava, largura, altura, new Rect2I(x0, y0, x1 - x0 + 1, y1 - y0 + 1), n, t0);
	}

	/// <summary>A LAVA DE UM MUNDO GERADO: a classe `Agua` do terreno, quando a paleta diz que o liquido e lava.</summary>
	public static void Acender(Node pai, TerrenoGerado? t)
	{
		ulong t0 = Time.GetTicksUsec();
		if (t is not { Paleta.LiquidoEhLava: true } || SemTela) return;
		const byte Agua = (byte)ClasseDeTerreno.Agua;
		int largura = t.Largura, total = largura * t.Altura;
		bool[] lava = Reservar(ref _lava, total);
		int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1, n = 0;
		for (int i = 0; i < total; i++)
		{
			lava[i] = t.Chao[i] == Agua;
			if (!lava[i]) continue;
			int x = i % largura, y = i / largura;
			n++;
			x0 = Math.Min(x0, x);
			x1 = Math.Max(x1, x);
			y0 = Math.Min(y0, y);
			y1 = Math.Max(y1, y);
		}
		if (n == 0) return;
		Plantar(pai, lava, largura, t.Altura, new Rect2I(x0, y0, x1 - x0 + 1, y1 - y0 + 1), n, t0);
	}

	/// <summary>
	/// AS LUZES: os blocos que a caixa da lava mais o alcance toca (cortados na borda do mapa), a mascara deles numa conta so, e um `Fogo`
	/// por bloco cuja fatia acende algum texel -- no centro do bloco, a textura de `64 x s` texels esticada por `32 / s` (o molde do
	/// `Iluminacao.AssentarNoPlano`): cada texel em cima do seu pedaco de tile.
	/// </summary>
	private static void Plantar(Node pai, bool[] lava, int largura, int altura, Rect2I caixa, int celulas, ulong t0)
	{
		const int L = LadoDoBloco;
		int s = Math.Max(largura, altura) <= LadoDaZonaFina ? 4 : 2;
		int alcance = Raio / T;
		// (2026-12-01, o pedido 275) sem `Math.Max(0, ...)`: a caixa comeca em 0 ou mais, e o -4..-1 da lava rente a borda dividido por 64
		// trunca pra zero no C# -- o bloco 0, o mesmo que o `Max` dava. Os `Math.Min` abaixo cortam a regiao no ultimo bloco do mapa: so pesam
		// em zona de lado com resto 61, 62, 63 ou 0 por 64 e lava a menos de 4 tiles dessa borda (nenhuma zona da `--diaglava`: 223, 980 e 500
		// dao 31, 20 e 52) -- guarda DECLARADA, sem mutante.
		int bx0 = (caixa.Position.X - alcance) / L, by0 = (caixa.Position.Y - alcance) / L;
		int bx1 = Math.Min((largura - 1) / L, (caixa.End.X - 1 + alcance) / L) + 1;
		int by1 = Math.Min((altura - 1) / L, (caixa.End.Y - 1 + alcance) / L) + 1;
		int wt = (bx1 - bx0) * L * s;
		byte[] dados = Mascara(lava, largura, altura, bx0 * L, by0 * L, (bx1 - bx0) * L, (by1 - by0) * L, s);

		int lado = L * s;
		if (_fatia.Length != lado * lado) _fatia = new byte[lado * lado];
		for (int by = by0; by < by1; by++)
			for (int bx = bx0; bx < bx1; bx++)
			{
				bool acesa = false;
				for (int t = 0; t < lado; t++)
				{
					int de = ((by - by0) * lado + t) * wt + (bx - bx0) * lado;
					Array.Copy(dados, de, _fatia, t * lado, lado);
					for (int u = 0; u < lado && !acesa; u++) acesa = _fatia[t * lado + u] != 0;
				}
				if (!acesa) continue;

				// (o `CreateFromData` copia o vetor pra imagem: a mesma fatia serve o proximo bloco)
				var luz = new Fogo
				{
					Name = $"LuzDaLava{bx}_{by}",
					Position = new Vector2((bx * L + L / 2f) * T, (by * L + L / 2f) * T),
					Cor = Cor,
					Forca = Forca,
					Tremula = Tremula,
					Mascara = ImageTexture.CreateFromImage(Image.CreateFromData(lado, lado, false, Image.Format.L8, _fatia)),
					Escala = (float)T / s,
					Sombra = false,
					Visible = !_apagada,
				};
				pai.AddChild(luz);
				_vivas.Add(luz);
				_blocos.Add(new Vector2I(bx, by));
			}
		Celulas = celulas;
		TexelsPorTile = s;
		MontagemMs = (Time.GetTicksUsec() - t0) / 1000.0;
		GD.Print($"[perf] lava: {celulas} celula(s), {_vivas.Count} luz(es) de bloco {L}x{L} ({_vivas.Count * lado * lado} texels, {s} por tile; "
				 + $"mascara {wt}x{(by1 - by0) * lado}), montada em {MontagemMs:0.0} ms");
	}

	/// <summary>
	/// ============================ A MASCARA, EM DUAS PASSADAS (a transformada de distancia de Felzenszwalb) ============================
	/// A regiao dos blocos, de `rw x rh` celulas a partir de (`ox`, `oy`), a `s` texels por tile. Perguntar a cada texel pela lava mais perto
	/// seria texel x celula -- 4 milhoes x 84 mil no Inferno. A distancia ao quadrado separa em dx^2 + dy^2, entao:
	///   1. POR LINHA DE TILES: em cada linha, a celula de lava mais perto a esquerda e a direita de cada coluna (duas varreduras), e dali o
	///      dx^2 de cada coluna de TEXELS ate o centro dela -- CORTADO no alcance (alem dele vira infinito: um dx^2 que ja passa do alcance
	///      nao acende texel nenhum, e cortado ele cabe num `float` sem perder nada: e multiplo de 1/64 abaixo de 16);
	///   2. POR COLUNA DE TEXELS: o menor `dx^2(linha) + (y - linha)^2` sobre as linhas e o envelope inferior de parabolas, uma por linha de
	///      tiles com vertice no centro dela -- montado e lido numa passada so (o algoritmo de Felzenszwalb e Huttenlocher), linear.
	/// Contados num porte em Python (com o fatiamento): ~11 milhoes de passos no Inferno (2048 x 2048 texels a 4), ~14 milhoes num mundo de
	/// 1000 com 8% de lava espalhada (2048 x 2048 a 2) -- a conta, nao medida: quem mede e o robo (`MontagemMs`). O porte bate com a forca
	/// bruta texel a texel (diferenca 0).
	/// ====================================================================================================================================
	/// </summary>
	private static byte[] Mascara(bool[] lava, int largura, int altura, int ox, int oy, int rw, int rh, int s)
	{
		int wt = rw * s, ht = rh * s;
		double alcance = Raio / (double)T, a2 = alcance * alcance;

		// 1. dx^2 (em tiles) de cada coluna de texels ate a lava mais perto NA LINHA de tiles; infinito = sem lava ao alcance na linha
		float[] horiz = Reservar(ref _horiz, rh * wt);
		Array.Fill(horiz, float.PositiveInfinity, 0, rh * wt);
		int[] esq = Reservar(ref _esq, rw), dir = Reservar(ref _dir, rw);
		for (int ly = 0; ly < rh && oy + ly < altura; ly++)
		{
			int linhaDaLava = (oy + ly) * largura;
			int ultima = -1;
			for (int lx = 0; lx < rw; lx++) { if (ox + lx < largura && lava[linhaDaLava + ox + lx]) ultima = lx; esq[lx] = ultima; }
			if (ultima < 0) continue;
			ultima = -1;
			for (int lx = rw - 1; lx >= 0; lx--) { if (ox + lx < largura && lava[linhaDaLava + ox + lx]) ultima = lx; dir[lx] = ultima; }

			int linha = ly * wt;
			for (int u = 0; u < wt; u++)
			{
				// o centro do texel, em tiles da regiao (o centro da celula `lx` e `lx + 0,5`)
				double x = (u + 0.5) / s;
				int lx = (int)x;
				double d2 = double.PositiveInfinity;
				if (esq[lx] >= 0) d2 = Quadrado(x - esq[lx] - 0.5);
				if (dir[lx] >= 0) d2 = Math.Min(d2, Quadrado(dir[lx] + 0.5 - x));
				if (d2 < a2) horiz[linha + u] = (float)d2;
			}
		}

		// 2. por coluna de texels, o envelope das parabolas das linhas (vertice da linha `q` em `q`, medindo do centro da linha 0)
		byte[] dados = Reservar(ref _mascara, wt * ht);
		Array.Clear(dados, 0, wt * ht);
		int[] v = Reservar(ref _v, rh);
		double[] z = Reservar(ref _z, rh + 1);
		for (int u = 0; u < wt; u++)
		{
			int k = -1;
			for (int q = 0; q < rh; q++)
			{
				float fq = horiz[q * wt + u];
				if (float.IsPositiveInfinity(fq)) continue;
				if (k < 0) { k = 0; v[0] = q; z[0] = double.NegativeInfinity; z[1] = double.PositiveInfinity; continue; }
				double cruza = Cruzamento(fq, q, horiz[v[k] * wt + u], v[k]);
				while (cruza <= z[k]) { k--; cruza = Cruzamento(fq, q, horiz[v[k] * wt + u], v[k]); }
				k++;
				v[k] = q;
				z[k] = cruza;
				z[k + 1] = double.PositiveInfinity;
			}
			if (k < 0) continue;

			int j = 0;
			for (int t = 0; t < ht; t++)
			{
				double y = (t + 0.5) / s - 0.5;
				while (z[j + 1] < y) j++;
				double d2 = Quadrado(y - v[j]) + horiz[v[j] * wt + u];
				if (d2 < a2) dados[t * wt + u] = (byte)Math.Round(255 * (1 - Math.Sqrt(d2) / alcance));
			}
		}
		return dados;
	}

	/// <summary>Onde a parabola da linha `q` passa a ficar abaixo da da linha `r` (r &lt; q), na forma que nao soma quadrados grandes.</summary>
	private static double Cruzamento(double fq, int q, double fr, int r) => (fq - fr) / (2.0 * (q - r)) + (q + r) / 2.0;

	private static double Quadrado(double v) => v * v;

	/// <summary>
	/// SEM JANELA NAO HA LUZ: o renderizador de mentira do `--headless` recusa criar a textura e escreve um ERROR a cada zona (a mesma
	/// guarda do `TetoDaZona.SemTela`, que achou isso na `--tetoteste`).
	/// </summary>
	private static bool SemTela => _semTela ??= DisplayServer.GetName() == "headless";

	private static bool? _semTela;
}
