using System.Collections;
using Godot;
using Jandirus.Core.World;
using Jandirus.Server;

namespace Jandirus.Client;

/// <summary>
/// O ROBO DAS FOTOS DOS PLANETAS (`--fotoplanetas`) -- o lado do JOGO da repintura dos mapas pre-feitos.
///
/// O dono (2026-10-09): *"os problemas de sprite q vc encontrou no planeta vegeta tb acontecem nos outros
/// planetas pre feitos, cheque eles e resolva tb"*. Quem cobra o `.pedacos` celula a celula contra o DM e o
/// pipeline (`repintar` + `censo` + `cidade` + o pintor pixel a pixel). Este robo confere a ponta que o
/// pipeline nao alcanca: leva o corpo ate cada lugar consertado, ve se a zona CARREGA e PINTA com o tileset que
/// o jogo tem, e fotografa -- o penhasco da Terra, o mar de Namek, a costa e os pinheiros de Icer.
///
/// As paradas de fabrica sao as da evidencia do conversor. `--fotoplanetasarg "Zona,cx,cy,nome;Zona,cx,cy,nome"`
/// troca a lista sem recompilar (o corpo vai pra celula dada; a foto sai como `planeta-NN-nome.png`).
///
/// Rode com janela (no segundo monitor), no modo host:
///   --host --rede 7987 --horateste 0.5 --fotoplanetas --raca Human --conta bancada_planetas --nome Viajante
/// </summary>
public partial class RoboDeFotoDosPlanetas : Node
{
	private const int T = ZoneCollision.TileSize;

	private static readonly (string Zona, int Cx, int Cy, string Nome)[] DeFabrica =
	[
		("Earth", 291, 97, "terra-o-penhasco"),
		("Namek", 122, 12, "namek-o-mar"),
		("Namek", 152, 214, "namek-as-casas"),
		("Icer", 434, 372, "icer-a-costa"),
		("Icer", 143, 275, "icer-os-pinheiros"),
	];

	private int _ok, _falhou;
	private IEnumerator? _roteiro;
	private double _espera = 3.0;
	private bool _acabou;

	private void Afirmar(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _ok++; GD.Print($"[fotoplanetas]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _falhou++; GD.PrintErr($"[fotoplanetas]   FALHA {nome}   [{detalhe}]"); }
	}

	public override void _Process(double delta)
	{
		if (_acabou) return;
		if (GameClient.Instance is not { Connected: true } || World.Instancia?.PosicaoLocal == null) return;

		_espera -= delta;
		if (_espera > 0) return;

		_roteiro ??= Roteiro().GetEnumerator();
		if (!_roteiro.MoveNext())
		{
			_acabou = true;
			GD.Print($"\n[fotoplanetas] ===== {_ok} OK, {_falhou} FALHA(S) =====");
			return;
		}
		_espera = _roteiro.Current is double d ? d : 0;
	}

	// (2026-12-20, o pedido 459) Ir ate a porta, cruzar meio planeta e voltar. O mesmo lote deve sair e voltar com o chao.
	private void ConferirIda459(string zona, CidadeProcedural bairro, PlanetaPreFeito planeta, TileMapLayer camada)
	{
		var mundo = World.Instancia!;
		var casa = bairro.Casas[0];
		var p = casa.Porta;
		bool terra = zona == "Earth";
		var rua = new Vector2I(p.X, p.Y + 1);
		var teto = new Vector2I(p.X, p.Y - 1);
		var perto = new Vector2(p.X + 0.5f, p.Y + 0.5f) * T;
		int lado = bairro.Largura;
		var longe = new Vector2((p.X + lado / 2) % lado + 0.5f, (p.Y + lado / 2) % lado + 0.5f) * T;

		bool Presente() => mundo.PortaDoMapaDeTeste(p.X, p.Y) != null && camada.GetCellSourceId(rua) >= 0
			&& (terra ? Fachada445(casa) && planeta.Perfis446.ContainsKey(p) : camada.GetCellSourceId(teto) >= 0);
		planeta.CentrarParaTeste459(perto);
		bool ida = Presente();
		int vivas = planeta.PortasVivas459.Count;
		int total = Bairros.De(zona).Sum(b => b.Casas.Count);
		planeta.CentrarParaTeste459(longe);
		bool saiu = mundo.PortaDoMapaDeTeste(p.X, p.Y) == null && camada.GetCellSourceId(rua) == -1 && camada.GetCellSourceId(teto) == -1
			&& mundo.CupulaDeTeste445(casa) == null && !planeta.Perfis446.ContainsKey(p);
		// (2026-12-20, o pedido 459) Uma abertura recebida enquanto o bairro esta longe vale na remontagem.
		var abertas = GameClient.Instance!.PortasAbertasNoMapa;
		bool acrescentei = abertas.Add(p);
		bool voltou;
		try
		{
			planeta.CentrarParaTeste459(perto);
			voltou = Presente();
			Afirmar($"CID459.3. {zona} remonta a porta ja aberta", mundo.PortaDoMapaDeTeste(p.X, p.Y)?.Animation.ToString() == "open");
		}
		finally
		{
			if (acrescentei)
			{
				abertas.Remove(p);
				mundo.PortaDoMapaDeTeste(p.X, p.Y)?.Definir(false, false);
			}
		}
		string teste = terra ? "CID459.1." : "CID459.2.";
		Afirmar($"{teste} rua, porta e fachada acompanham os pedacos", ida && saiu && voltou,
			$"{zona} {p}, ida {ida}, saiu {saiu}, voltou {voltou}, {vivas}/{total} portas montadas na ida");
	}

	// (2026-12-20, o pedido 459) A casa fica aberta enquanto so a parte da entrada esta montada.
	// Ao trazer a camera de volta a sala deve recompor o piso, sem criar outra fachada ou deixar uma porta por cima.
	private void ConferirDivisa459(CidadeProcedural.Casa[] casas, PlanetaPreFeito planeta, TileMapLayer camada, int lado)
	{
		var c = casas.FirstOrDefault(t => (t.Y + 1) / lado < t.Porta.Y / lado && t.Interior(t.PortaX, t.Y + 1));
		if (c.Largura == 0) { Afirmar("CID459.5. casa cortada pela divisa", false); return; }
		var olho = new Vector2I(c.PortaX, c.Y + 1);
		var porta = new Vector2I(c.PortaX, c.Porta.Y);
		var centro = camada.MapToLocal(olho);
		float zoom = GetViewport().GetCamera2D()?.Zoom.Y ?? 1f;
		float meiaTela = planeta.GetViewportRect().Size.Y / (2 * zoom);
		float sul = (porta.Y / lado * lado + 66) * T + meiaTela;
		planeta.CentrarParaTeste459(centro);
		var unica = planeta.Cupula445(c);
		bool aberta = planeta.VisitarCasa(olho) && planeta.EmCorte445(c) && camada.GetCellSourceId(olho) >= 0;
		planeta.CentrarParaTeste459(new Vector2(centro.X, sul));
		bool parcial = planeta.EmCorte445(c) && camada.GetCellSourceId(olho) < 0 && camada.GetCellSourceId(porta) >= 0;
		planeta.CentrarParaTeste459(centro);
		bool voltou = planeta.Cupula445(c) == unica && planeta.EmCorte445(c) && camada.GetCellSourceId(olho) >= 0;
		planeta.VisitarCasa(null);
		Afirmar("CID459.5. a mesma casa sobrevive a descarga parcial", aberta && parcial && voltou && Fachada445(c),
			$"porta {porta}, abriu {aberta}, parcial {parcial}, voltou {voltou}");
		Afirmar("CID459.6. sombra sem copia temporaria da folha em RAM", planeta.Perfis446.ContainsKey(c.Porta) && !planeta.TemCopiaDeTeste459);
	}

	// (2026-12-20, o pedido 459) Cada visita cobre os quatro pedacos da esquina. Ler o desenho real antes de sair.
	private void ConferirBairros459(string zona, IReadOnlyList<CidadeProcedural> cidades, TileMapLayer? camada)
	{
		if (camada?.GetParent() is not PlanetaPreFeito planeta || planeta.Pedacos == null || cidades.Count == 0)
		{
			Afirmar("CID459.0. camada de bairros e pedacos do mapa", false, zona);
			return;
		}
		int lado = planeta.Pedacos.Lado;
		Vector2I Grupo(int x, int y) => new(x / (2 * lado), y / (2 * lado));
		var visitas = new Dictionary<Vector2I, (int Fonte, Vector2I Quadro)>();
		var pintadas = new HashSet<Vector2I>();
		var casas = cidades.SelectMany(b => b.Casas).ToArray();
		var celulas = cidades.SelectMany(b => b.Celulas()).ToArray();
		bool atlas = true, cobertas = true;
		int completas = 0, conferidas = 0;
		try
		{
			ConferirIda459(zona, cidades[0], planeta, camada);
			if (zona == "Earth") ConferirDivisa459(casas, planeta, camada, lado);
			foreach (var g in celulas.Select(t => Grupo(t.X, t.Y)).Distinct())
			{
				planeta.CentrarParaTeste459(new Vector2(g.X * 2 + 1, g.Y * 2 + 1) * lado * T);
				foreach (var xy in camada.GetUsedCells())
				{
					pintadas.Add(xy);
					if (Grupo(xy.X, xy.Y) == g) visitas[xy] = (camada.GetCellSourceId(xy), camada.GetCellAtlasCoords(xy));
				}
				var lotes = casas.Where(c => Grupo(c.Porta.X, c.Porta.Y) == g).ToArray();
				conferidas += lotes.Length;
				foreach (var c in lotes) atlas &= World.Instancia!.PortaDoMapaDeTeste(c.Porta.X, c.Porta.Y) != null;
				if (zona != "Earth" || lotes.Length == 0) continue;
				completas += lotes.Count(Fachada445);
				cobertas &= Cobertura445(lotes);
			}
		}
		finally { planeta.CentrarParaTeste459(null); }
		atlas &= conferidas == casas.Length;
		ConferirVias455(zona, cidades, camada, visitas);
		int desenhadas = celulas.Count(t => visitas.ContainsKey(new Vector2I(t.X, t.Y)));
		int pedidas = celulas.Length;
		// (2026-12-18, o pedido 445) Na Terra a camada guarda so ruas e cada casa tem seu proprio desenho.
		if (zona == "Earth")
		{
			var ruas = cidades.SelectMany(b => b.Estradas.Select(i => new Vector2I(i % b.Largura, i / b.Largura))).ToHashSet();
			Afirmar("CID445.10. todos os centros ocupados tem desenho na folha", casas.Length == 205 && cobertas, $"{casas.Length} casas");
			pedidas = ruas.Count + casas.Length;
			desenhadas = ruas.Count(visitas.ContainsKey) + completas;
			Afirmar("CID445.4. quatro bairros com 205 cupulas e so as ruas na camada",
				cidades.Count == 4 && completas == 205 && casas.Length == completas && ruas.SetEquals(pintadas),
				$"{completas}/{casas.Length} cupulas, {pintadas.Count}/{ruas.Count} ruas");
		}
		Afirmar($"CID8. {zona} mostra todas as ruas e fachadas", pedidas > 0 && desenhadas == pedidas, $"{desenhadas}/{pedidas}");
		// (2026-12-15, o pedido 393) Conferir os atlas de todas as casas, incluindo as que a camera nao visita.
		foreach (var b in cidades)
			foreach (var casa in b.Casas)
			{
				atlas &= PlanetaProcedural.Resolver(Bairros.Piso(casa), out _, out _);
				for (int y = casa.Y; y < casa.Y + casa.Altura; y++)
					for (int x = casa.X; x < casa.X + casa.Largura; x++)
					{
						if (Bairros.Movel(casa, x, y) is { } m) atlas &= PlanetaProcedural.Resolver(m, out _, out _);
						if (!casa.Contem(x, y)) atlas &= !pintadas.Contains(new Vector2I(x, y));
					}
			}
		Afirmar($"CID20. {zona} portas animadas, recuos livres e sprites existentes", atlas);
	}

	// (2026-12-19, o pedido 455) Conferir a camada carregada, inclusive nos bairros longe da camera.
	private void ConferirVias455(string zona, IReadOnlyList<CidadeProcedural> cidades, TileMapLayer? camada,
		Dictionary<Vector2I, (int Fonte, Vector2I Quadro)> visitas)
	{
		int FonteEm(Vector2I xy) => visitas.TryGetValue(xy, out var t) ? t.Fonte : -1;
		Vector2I AtlasEm(Vector2I xy) => visitas.TryGetValue(xy, out var t) ? t.Quadro : new Vector2I(-1, -1);

		var chao = World.Instancia!.CamadasDoCenarioDeTeste.FirstOrDefault(l => l.Name == "Chao")?.TileSet;
		if (camada?.TileSet is not { } conjunto || chao == null) { Afirmar("CID455.0. camada de ruas", false, zona); return; }
		if (zona != "Earth")
		{
			// (2026-12-19, o pedido 455) Em Vegeta duas ligacoes dividem um tile. Na ordem da planta,
			// o bairro seguinte termina de pintar o encontro, como antes das ruas da Terra.
			var esperadas = new Dictionary<Vector2I, TileVisual>();
			foreach (var b in cidades)
				foreach (int i in b.Estradas)
					esperadas[new Vector2I(i % b.Largura, i / b.Largura)] = b.Desenho.Estrada;
			int iguais = esperadas.Count(p => PlanetaProcedural.Resolver(p.Value, out int fonte, out var quadro)
				&& FonteEm(p.Key) == fonte && AtlasEm(p.Key) == quadro);
			Afirmar("CID455.4. fora da Terra o piso continua local", conjunto == chao && iguais == esperadas.Count && iguais > 0,
				$"{zona}, {iguais}/{esperadas.Count} celulas");
			return;
		}
		int id = FonteEm(new Vector2I(cidades[0].CentroX, cidades[0].CentroY));
		bool local = id >= 0 && !chao.HasSource(id) && conjunto.GetSource(id) is TileSetAtlasSource { Texture: { } imagem }
			&& imagem.ResourcePath == "res://Assets/Sprites/Turfs/CityTurfs.png" && imagem.GetSize() == new Vector2(192, 192);
		int Quadro(int x, int y)
		{
			var xy = new Vector2I(x, y);
			if (FonteEm(xy) != id) return -1;
			var q = AtlasEm(xy);
			return q.Y * 6 + q.X;
		}
		int portas = 0, faixas = 0, pistas = 0;
		bool travessias = true;
		foreach (var b in cidades)
		{
			foreach (var casa in b.Casas)
			{
				var (x, y) = casa.Soleira;
				if (Quadro(x, y) == 3 && Quadro(x, y + 1) == 19) portas++;
			}
			foreach (int i in b.Estradas)
			{
				int x = i % b.Largura, y = i / b.Largura;
				int q = Quadro(x, y);
				local &= q is >= 0 and <= 8 or 13 or 16 or 17 or 19 or 21;
				if (q == 19) pistas++;
				if (q != 21) continue;
				faixas++;
				travessias &= Quadro(x, y - 1) is >= 0 and <= 8 && Quadro(x, y + 1) is >= 0 and <= 8;
			}
			travessias &= Quadro(b.CentroX, b.CentroY - 4) == 21 && Quadro(b.CentroX + 3, b.CentroY + 1) is >= 0 and <= 8;
		}
		Afirmar("CID455.1. atlas exclusivo cobre todas as vias", local && pistas > 0, $"{pistas} tracejados");
		Afirmar("CID455.2. calcada entre a porta e a pista", portas == 205, $"{portas}/205");
		Afirmar("CID455.3. travessias ligam caminhos e preservam as quatro pracas", travessias && faixas >= 4, $"{faixas} faixas");
	}

	private bool Fotografar(string nome)
	{
		Image? img = GetViewport()?.GetTexture()?.GetImage();
		if (img == null || img.IsEmpty()) { GD.Print("[fotoplanetas] sem foto (headless nao renderiza): rode com janela"); return false; }
		string caminho = ProjectSettings.GlobalizePath($"user://{nome}.png");
		img.SavePng(caminho);
		GD.Print($"[fotoplanetas] foto {caminho}");
		return true;
	}

	/// <summary>Quantas celulas do quadrado de lado `2r+1` em volta desta tem tile pintado nesta camada.</summary>
	private static int PintadasEmVolta(string camada, int cx, int cy, int r)
	{
		int n = 0;
		foreach (TileMapLayer l in World.Instancia!.CamadasDoCenarioDeTeste)
		{
			if (l.Name != camada) continue;
			for (int y = cy - r; y <= cy + r; y++)
				for (int x = cx - r; x <= cx + r; x++)
					if (l.GetCellSourceId(new Vector2I(x, y)) >= 0) n++;
		}
		return n;
	}

	private static List<(string Zona, int Cx, int Cy, string Nome)> Paradas()
	{
		string[] args = OS.GetCmdlineArgs();
		int i = Array.IndexOf(args, "--fotoplanetasarg");
		if (i < 0 || i + 1 >= args.Length) return [.. DeFabrica];

		var lista = new List<(string, int, int, string)>();
		foreach (string parada in args[i + 1].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
		{
			string[] p = parada.Split(',');
			if (p.Length == 4 && int.TryParse(p[1], out int cx) && int.TryParse(p[2], out int cy))
				lista.Add((p[0].Trim(), cx, cy, p[3].Trim()));
		}
		return lista;
	}

	// (2026-12-18, o pedido 445) Conferir a folha que esta em cena, incluindo os lotes longe da camera.
	private static bool Cobertura445(CidadeProcedural.Casa[] casas)
	{
		// (2026-12-18, o pedido 445) Medir na folha importada. Uma parede invisivel tambem barra os pes.
		var mundo = World.Instancia!;
		using var imagem = mundo.CupulaDeTeste445(casas[0])?.Texture?.GetImage();
		if (imagem == null) return false;
		foreach (var c in casas)
		{
			if (mundo.CupulaDeTeste445(c) is not { } s) return false;
			for (int y = c.Y; y < c.Y + c.Altura; y++)
				for (int x = c.X; x < c.X + c.Largura; x++)
				{
					if (!c.Contem(x, y)) continue;
					var pixel = s.ToLocal(new Vector2(x + 0.5f, y + 0.5f) * T) - s.Offset;
					if (pixel.X < 0 || pixel.Y < 0 || pixel.X >= 224 || pixel.Y >= 192) return false;
					var xy = (Vector2I)(pixel + s.RegionRect.Position);
					if (imagem.GetPixel(xy.X, xy.Y).A < 0.5f) return false;
				}
		}
		return true;
	}

	private static bool Perfil445(CidadeProcedural.Casa c, TileMapLayer? camada)
	{
		// (2026-12-18, o pedido 445) Nos centros das celulas o recorte real precisa bater com a colisao do servidor.
		if (camada?.Material is not ShaderMaterial material) return false;
		var centro = material.GetShaderParameter("centro").AsVector2();
		var raio = material.GetShaderParameter("raio").AsVector2();
		var externo = material.GetShaderParameter("externo").AsVector2();
		for (int y = 0; y < c.Altura; y++)
			for (int x = 0; x < c.Largura; x++)
			{
				var delta = new Vector2(x + 0.5f, y + 0.5f) * T - centro;
				bool vao = (c.X + x, c.Y + y) == c.Porta;
				bool piso = (delta / raio).LengthSquared() <= 1 || (delta.Y > 0 && Math.Abs(delta.X) < 16);
				bool parte = (delta / externo).LengthSquared() <= 1 || (delta.Y > 0 && Math.Abs(delta.X) < 23);
				if (piso != (vao || c.Interior(c.X + x, c.Y + y)) || parte != c.Contem(c.X + x, c.Y + y)) return false;
			}
		return true;
	}

	private static bool Fachada445(CidadeProcedural.Casa c)
	{
		var mundo = World.Instancia!;
		int i = c.Cupula445 - 1;
		return i is >= 0 and < 28 && mundo.CupulaDeTeste445(c) is { RegionEnabled: true, ZIndex: 0, Texture: { } folha } s
			&& s.IsVisibleInTree() && !s.IsQueuedForDeletion() && s.Scale.X > 0 && s.Scale.X == s.Scale.Y
			&& folha.GetWidth() == 5 * 224 && folha.GetHeight() == 6 * 192
			&& s.RegionRect == new Rect2(i % 5 * 224, i / 5 * 192, 224, 192)
			&& s.Position == new Vector2((c.Porta.X + 0.5f) * T, c.Soleira.Y * T)
			&& mundo.PortaDoMapaDeTeste(c.Porta.X, c.Porta.Y) is { Visible: false } && !mundo.CorteDeTeste445(c);
	}

	// (2026-12-18, o pedido 446) Medir o quadro de dia na camera da foto, com o veu ligado.
	// Cada amostra cobre nove pixels. Se ficar fora da tela, nenhuma das comparacoes passa.
	private void ConferirLuz446(CidadeProcedural.Casa c, Camera2D foto, string etapa)
	{
		using var imagem = GetViewport().GetTexture().GetImage();
		var casa = World.Instancia!.CupulaDeTeste445(c)!;
		var soleira = (Vector2)imagem.GetSize() * 0.5f + (casa.Position - foto.Position) * foto.Zoom;
		float Luz(Vector2 detalhe)
		{
			var xy = (Vector2I)(soleira + detalhe * foto.Zoom).Round();
			if (xy.X < 1 || xy.Y < 1 || xy.X >= imagem.GetWidth() - 1 || xy.Y >= imagem.GetHeight() - 1) return float.NaN;
			float total = 0;
			for (int y = xy.Y - 1; y <= xy.Y + 1; y++)
				for (int x = xy.X - 1; x <= xy.X + 1; x++)
				{
					var cor = imagem.GetPixel(x, y);
					total += Math.Max(cor.R, Math.Max(cor.G, cor.B));
				}
			return total / 9;
		}
		if (etapa == "interior")
		{
			// (2026-12-18, o pedido 446) Dois pontos na parte curva que antes caiam em quadrados escuros.
			float x = c.Largura == 5 ? 53 : 67;
			float a = Luz(new Vector2(-x, -131)), b = Luz(new Vector2(x, -131));
			Afirmar("CID446.3. os dois arcos da parede recebem luz", a > 0.28f && b > 0.28f, $"{c.Porta}, arcos {a:F2}/{b:F2}");
			return;
		}
		float NaFolha(int x, int y) => Luz((casa.Offset + new Vector2(x, y)) * casa.Scale);
		float parede = NaFolha(112, 88), teto = NaFolha(114, 38);
		float torre = c.Cupula445 is >= 5 and <= 12 ? NaFolha(41, 20) : teto;
		Afirmar("CID446.1. a frente, o teto e a torre ficam claros na rua",
			parede > 0.40f && teto > 0.25f && torre > 0.25f, $"{etapa} {c.Porta}, frente {parede:F2}, teto {teto:F2}, torre {torre:F2}");
		if (etapa != "exterior") return;
		float fundo = Luz(new Vector2(0, -183));
		Afirmar("CID446.2. a sombra continua atras da cupula", fundo < 0.20f, $"{c.Porta}, fundo {fundo:F2}");

		// (2026-12-18, o pedido 446) Dos pes na soleira ate a calcada lateral, as inclinacoes sao 1,23 e 2,37.
		// A tangente do sprite fica entre as duas. Com os degraus da planta antiga era 1 na pequena e 3 na grande.
		float dentroE = Luz(new Vector2(-128, -88)), dentroD = Luz(new Vector2(128, -88));
		float foraE = Luz(new Vector2(-128, -38)), foraD = Luz(new Vector2(128, -38));
		Afirmar("CID446.4. as duas bordas da sombra na calcada acompanham o sprite",
			dentroE < 0.20f && dentroD < 0.20f && foraE > 0.28f && foraD > 0.28f,
			$"{c.Porta}, dentro {dentroE:F2}/{dentroD:F2}, fora {foraE:F2}/{foraD:F2}");
	}

	// (2026-12-18, o pedido 445) Mesmo enquadramento da rua ao centro da sala, com o veu e o jogador presentes.
	private IEnumerable Foto445(CidadeProcedural.Casa c, int n, string etapa)
	{
		var anterior = GetViewport().GetCamera2D();
		var foto = World.NovaCamera(3);
		foto.Position = new Vector2((c.Porta.X + 0.5f) * T, (c.Y + 2.9f) * T);
		World.Instancia!.AddChild(foto);
		try
		{
			foto.MakeCurrent();
			yield return 0.35;
			// (2026-12-18, o pedido 446) Conferir os mesmos pixels que serao salvos.
			if (etapa is "exterior" or "saida" or "interior") ConferirLuz446(c, foto, etapa);
			if (Fotografar($"planeta-{n:00}-445-{c.Largura}x{c.Altura}-{etapa}")) yield return 0.15;
		}
		finally
		{
			if (anterior != null && IsInstanceValid(anterior)) anterior.MakeCurrent();
			foto.QueueFree();
		}
	}

	// (2026-12-15, o pedido 393) Entrar e sair com as teclas de andar. O teleporte so leva o fotografo ate a rua.
	private IEnumerable Visitar(GameServer srv, GameClient cli, string zona, CidadeProcedural.Casa c, int n, string nome)
	{
		var p = c.Porta;
		// (2026-12-18, o pedido 445) Mesmo com a porta da vizinha aberta, so a casa do jogador se revela.
		var vizinha = Bairros.De(zona)[0].Casas.Where(t => t.Porta != p)
			.MinBy(t => Math.Abs(t.Porta.X - p.X) + Math.Abs(t.Porta.Y - p.Y));
		var outra = vizinha.Porta;
		bool terra = zona == "Earth";
		srv.AbrirPortaDoBairroDeTeste(zona, outra);
		srv.MoveToZone(cli.LocalId, ZoneKey.Premade(zona), new Vec2((p.X + 0.5f) * T, (p.Y + 1.5f) * T - MoveRules.FeetOffsetY));
		yield return 1.0;
		var mundo = World.Instancia!;
		Afirmar($"CID24. {zona} chegada com outra porta ja aberta antes de carregar a rua",
			cli.PortasAbertasNoMapa.Contains(outra) && mundo.Colisao?.BlockedCell(outra.X, outra.Y) == false
			&& mundo.Visao?.BlockedCell(outra.X, outra.Y) == false && mundo.PortaDoMapaDeTeste(outra.X, outra.Y)?.Animation == "open",
			$"vizinha {outra}, retrato {cli.PortasAbertasNoMapa.Contains(outra)}, desenho {mundo.PortaDoMapaDeTeste(outra.X, outra.Y)?.Animation}");
		TileMapLayer? Camada(string id) => mundo.CamadasDoCenarioDeTeste.FirstOrDefault(l => l.Name == id);
		var mobilia = Camada("MoveisDosBairros");
		var camada = Camada("Bairros");
		var porta = mundo.PortaDoMapaDeTeste(p.X, p.Y);
		bool livre = mundo.CasaAbertaDeTeste == null && mobilia?.GetUsedCells().Count == 0;
		int Linha() => (int)Math.Floor(((mundo.PosicaoLocal?.Y ?? 0) + MoveRules.FeetOffsetY) / T);
		StringName cima = Teclas.NomeNoMotor("move_up"), baixo = Teclas.NomeNoMotor("move_down");
		// (2026-12-18, o pedido 445) Parar no vao antes de caminhar ate o centro do piso.
		bool Dentro445() => mundo.CasaAbertaDeTeste == p && porta is { Visible: true } && mundo.CorteDeTeste445(c)
			&& mundo.CupulaDeTeste445(c)?.IsVisibleInTree() != true && Fachada445(vizinha);
		string lote = $"{c.Largura}x{c.Altura}, porta {p}, vizinha {outra}";
		if (terra)
		{
			Afirmar("CID445.5. na soleira as duas fachadas ainda aparecem", livre && Linha() == c.Soleira.Y && Fachada445(c) && Fachada445(vizinha), lote);
			foreach (var pausa in Foto445(c, n, "exterior")) yield return pausa;
			Input.ActionPress(cima);
			try { for (int i = 0; i < 120 && Linha() > p.Y; i++) yield return 0.01; }
			finally { Input.ActionRelease(cima); }
			yield return 0.25;
			Afirmar("CID445.6. ao cruzar a porta so o lote visitado abre o corte", Linha() == p.Y && Dentro445(), $"{lote}, linha {Linha()}");
			foreach (var pausa in Foto445(c, n, "soleira")) yield return pausa;
		}
		Input.ActionPress(cima);
		try { for (int i = 0; i < 120 && Linha() > p.Y - 2; i++) yield return 0.03; }
		finally { Input.ActionRelease(cima); }
		yield return 0.4;
		Afirmar($"CID21. {zona} a porta publica abre, o corpo e a vista passam", livre && porta != null
			&& mundo.Colisao?.BlockedCell(p.X, p.Y) == false && mundo.Visao?.BlockedCell(p.X, p.Y) == false
			&& mundo.EuEstouSobTeto && mundo.CasaAbertaDeTeste == p && Linha() < p.Y, $"porta {p}, linha {Linha()}, casa {mundo.CasaAbertaDeTeste}, rua {livre}");
		static bool Bate(TileMapLayer? t, Vector2I xy, TileVisual tile) =>
			t != null && PlanetaProcedural.Resolver(tile, out int fonte, out var quadro) && t.GetCellSourceId(xy) == fonte && t.GetCellAtlasCoords(xy) == quadro;
		int esperados = 0;
		bool certa = true;
		for (int y = c.Y; y < c.Y + c.Altura; y++)
			for (int x = c.X; x < c.X + c.Largura; x++)
				if (c.Interior(x, y))
				{
					var xy = new Vector2I(x, y);
					certa &= Bate(camada, xy, Bairros.Piso(c));
					if (Bairros.Movel(c, x, y) is { } m) { esperados++; certa &= Bate(mobilia, xy, m); }
				}
		Afirmar($"CID22. {zona} so a casa visitada mostra o piso e a mobilia", certa && esperados >= 2 && mobilia?.GetUsedCells().Count == esperados,
			$"{mobilia?.GetUsedCells().Count}/{esperados}, piso e pecas {certa}");
		// (2026-12-18, o pedido 445) O piso antigo e os moveis de CID22 continuam sob o corte arredondado.
		if (terra)
		{
			Afirmar("CID445.7. no centro da casa a vizinha segue fechada e o corte acompanha o piso",
				Linha() == p.Y - 2 && Dentro445() && certa && esperados >= 2, $"{lote}, linha {Linha()}");
			Afirmar("CID445.11. a curva do piso e da parede coincide com a planta", Perfil445(c, camada), lote);
			foreach (var pausa in Foto445(c, n, "interior")) yield return pausa;
		}
		var camera = GetViewport().GetCamera2D()!;
		camera.Zoom = Vector2.One * 4;
		yield return 0.6;
		if (Fotografar($"planeta-{n:00}-interior-{nome}")) yield return 0.3;

		// Dar tempo de fechar. O regresso exige uma nova abertura, agora no sentido inverso.
		yield return 5.5;
		bool fechou = mundo.Colisao?.BlockedCell(p.X, p.Y) == true;
		Input.ActionPress(baixo);
		try { for (int i = 0; i < 120 && Linha() < p.Y + 1; i++) yield return 0.03; }
		finally { Input.ActionRelease(baixo); }
		yield return 0.5;
		var material = Bairros.De(zona)[0].Fachadas![c.Material];
		Afirmar($"CID23. {zona} sai pela porta e a fachada volta sem deixar moveis na rua",
			fechou && Linha() > p.Y && !mundo.EuEstouSobTeto && mundo.CasaAbertaDeTeste == null && mobilia?.GetUsedCells().Count == 0
			&& (terra ? Fachada445(c) : Bate(camada, new Vector2I(p.X, p.Y - 1), material.Telhado)),
			$"fechou {fechou}, porta {p}, linha {Linha()}, casa {mundo.CasaAbertaDeTeste}");
		// (2026-12-18, o pedido 445) A porta pode continuar aberta no servidor. Nenhum piso sobra na rua.
		if (terra)
		{
			bool limpo = camada != null;
			for (int y = c.Y; y < c.Y + c.Altura; y++)
				for (int x = c.X; x < c.X + c.Largura; x++)
					if (c.Contem(x, y)) limpo &= camada?.GetCellSourceId(new Vector2I(x, y)) == -1;
			Afirmar("CID445.8. ao sair voltam a cupula e a porta desenhada na folha", limpo && Fachada445(c) && Fachada445(vizinha), lote);
			foreach (var pausa in Foto445(c, n, "saida")) yield return pausa;
		}
	}

	// (2026-12-16, o pedido 402) O mesmo NPC e o mesmo mapa nas duas fotos. O nome vem do cliente.
	private IEnumerable RetratosDeVampa(GameServer srv, GameClient cli)
	{
		Action? voltar = null;
		int id = 0;
		for (int i = 0; i < 320 && voltar == null; i++)
		{
			voltar = srv.VampaDeFoto_Pousar(cli.LocalId, out id);
			if (voltar == null) yield return 0.25;
		}
		var mundo = World.Instancia!;
		List<CanvasLayer> apagadas = [];
		Camera2D? anterior = null, retrato = null;
		CanvasLayer? ficha = null;
		Node2D? fotografo = null;
		try
		{
			bool Pronto() => cli.Zone.Equals(Espaco.ZonaDe(Sistemas.Vampa)) && mundo.ZonaMontadaDeTeste == cli.Zone.Hash
				&& TelaDeCarregamento.Instancia?.NoAr != true
				&& mundo.CorpoDeTeste(id) is { } corpo && corpo.IsVisibleInTree() && mundo.NomesVisiveis().Contains("Broly")
				&& corpo.GetNodeOrNull<CharacterVisual>("Visual") is { TemCabeloDeTeste: true };
			for (int i = 0; i < 320 && id != 0 && !Pronto(); i++) yield return 0.25;
			Afirmar("V402.1. Broly chegou ao cliente em Vampa", id != 0 && Pronto(), $"zona {cli.Zone.Name}, chefe {id}");
			if (id == 0 || !Pronto() || mundo.CorpoDeTeste(id) is not { } broly) yield break;
			string nome = mundo.NomesVisiveis().First(n => n == "Broly");
			var visual = broly.GetNode<CharacterVisual>("Visual");
			string baseDoCabelo = visual.CabeloDeTeste;
			foreach (var c in GetTree().Root.FindChildren("*", "CanvasLayer", true, false).OfType<CanvasLayer>())
				if (c.Visible && Transformacao.EhDeInterface(c)) { apagadas.Add(c); c.Visible = false; }
			fotografo = mundo.CorpoDeTeste(cli.LocalId);
			if (fotografo != null) fotografo.Visible = false;
			anterior = GetViewport().GetCamera2D();
			retrato = World.NovaCamera(10);
			retrato.Position = new Vector2(0, -4);
			broly.AddChild(retrato);
			retrato.MakeCurrent();
			ficha = new CanvasLayer { Layer = 120 };
			AddChild(ficha);
			var titulo = Tema.Legenda(nome, tamanho: 32);
			titulo.Position = new Vector2(36, 28);
			ficha.AddChild(titulo);
			var legenda = Tema.Legenda(cli.Zone.Name + "  /  Base", tamanho: 19);
			legenda.Position = new Vector2(36, 73);
			ficha.AddChild(legenda);
			yield return 1.5;
			Afirmar("V402.2. foto da base", Fotografar("planeta-06-vampa-broly-base") && visual.IsVisibleInTree(), baseDoCabelo);

			string? fase = srv.VampaDeFoto_UltimaForma(id);
			for (int i = 0; i < 100 && visual.CabeloDeTeste == baseDoCabelo; i++) yield return 0.1;
			legenda.Text = cli.Zone.Name + "  /  " + fase;
			yield return 0.8;
			Afirmar("V402.3. foto de Full Power com o cabelo da forma", Fotografar("planeta-06-vampa-broly-full-power")
				&& fase != null && visual.IsVisibleInTree() && visual.CabeloDeTeste != baseDoCabelo, $"{fase}, cabelo {visual.CabeloDeTeste}");
		}
		finally
		{
			if (anterior != null && IsInstanceValid(anterior)) anterior.MakeCurrent();
			if (retrato != null && IsInstanceValid(retrato)) retrato.QueueFree();
			ficha?.QueueFree();
			if (fotografo != null && IsInstanceValid(fotografo)) fotografo.Visible = true;
			foreach (var c in apagadas) if (IsInstanceValid(c)) c.Visible = true;
			voltar?.Invoke();
		}
	}

	private IEnumerable Roteiro()
	{
		GameClient cli = GameClient.Instance!;
		if (GameServer.Instance is not { } srv) { Afirmar("(montagem) o robo roda no modo host", false); yield break; }
		Vec2 No(int cx, int cy) => new(cx * T + T / 2f, cy * T + T / 2f - MoveRules.FeetOffsetY);

		int n = 0;
		foreach ((string zona, int cx, int cy, string nome) in Paradas())
		{
			n++;
			// (2026-12-15, o pedido 393) O fotografo precisa aguentar os 15 g de Icer antes de fotografar a cidade.
			if (nome.StartsWith("bairro-")) srv.CravarMaestriaDeGravidadeDeTeste(cli.LocalId, 15);
			srv.MoveToZone(cli.LocalId, ZoneKey.Premade(zona), No(cx, cy));
			yield return 6.0;
			Afirmar($"{zona}: o corpo chegou e a zona carregou", cli.Zone.Name == zona, cli.Zone.Name);
			srv.EmbateDeFoto_CeuLimpo(cli.LocalId);

			// DIA NESTE PLANETA. O `--horateste` crava a hora da TERRA, e cada planeta tem a rotacao e a defasagem
			// dele (`Ceu.DefasagemDoNome`): a manivela da Terra e girada ate o relogio DAQUI dar dia.
			for (int i = 0; i < 20; i++)
			{
				double daqui = World.Instancia?.Ceu is { } ceu ? ceu.Hora - Math.Floor(ceu.Hora) : -1;
				if (daqui is >= 0.42 and <= 0.6) break;
				srv.CeuDaTerraDeTeste(i / 20.0);
				yield return 0.35;
			}
			yield return 1.0;

			// (2026-12-15, o pedido 393) Visitar os bairros pelas mesmas cenas que o jogador carrega.
			if (nome.StartsWith("bairro-"))
			{
				var cidades = Bairros.De(zona);
				var camada = World.Instancia!.CamadasDoCenarioDeTeste.FirstOrDefault(l => l.Name == "Bairros");
				ConferirBairros459(zona, cidades, camada);
			}
			int chao = PintadasEmVolta("Chao", cx, cy, 6);
			Afirmar($"{zona} ({cx},{cy}): o chao em volta esta PINTADO (169 celulas no quadrado de 13x13)",
					chao == 169, $"{chao} de 169");
			// (2026-12-15, o pedido 393) Vista aberta so na foto dos bairros, depois de conferir a cena na camera normal.
			Camera2D? camera = nome.StartsWith("bairro-") ? GetViewport().GetCamera2D() : null;
			Vector2 zoom = camera?.Zoom ?? Vector2.One;
			List<CanvasLayer> apagadas = [];
			if (camera != null)
			{
				foreach (var c in GetTree().Root.FindChildren("*", "CanvasLayer", true, false).OfType<CanvasLayer>())
					if (c.Visible && Transformacao.EhDeInterface(c)) { apagadas.Add(c); c.Visible = false; }
				camera.Zoom = Vector2.One;
				yield return 0.6;
			}
			if (Fotografar($"planeta-{n:00}-{nome}")) yield return 0.3;
			// (2026-12-15, o pedido 393) Segunda foto, agora panoramica para conferir a extensao das ruas.
			if (camera != null)
			{
				var veu = World.Instancia?.GetNodeOrNull<Visao>("Visao");
				var cor = veu?.Modulate ?? Colors.White;
				if (veu != null) veu.Modulate = Colors.Transparent;
				// (2026-12-15, o pedido 393) Fachadas e materiais dos vizinhos, sem esconder as ruas sob a sombra.
				// (2026-12-19, o pedido 455) O mesmo cruzamento em escala de rua, com o piso inteiro visivel.
				if (zona == "Earth")
				{
					camera.Zoom = Vector2.One * 1.5f;
					yield return 0.6;
					if (Fotografar($"planeta-{n:00}-455-travessias")) yield return 0.3;
				}
				camera.Zoom = Vector2.One * 0.625f;
				yield return 0.8;
				if (Fotografar($"planeta-{n:00}-fachadas-{nome}")) yield return 0.3;
				camera.Zoom = Vector2.One * 0.25f;
				yield return 2.0;
				if (Fotografar($"planeta-{n:00}-panorama-{nome}")) yield return 0.3;
				if (veu != null && IsInstanceValid(veu)) veu.Modulate = cor;
				var modelo = Bairros.De(zona)[0];
				var c = modelo.Casas.Where(t => t.Largura == 7).MinBy(t => Math.Abs(t.X - cx) + Math.Abs(t.Y - cy));
				foreach (var pausa in Visitar(srv, cli, zona, c, n, nome)) yield return pausa;
				// (2026-12-18, o pedido 445) Repetir tambem no lote pequeno, sem substituir a visita ao de sete.
				if (zona == "Earth")
				{
					var pequena = modelo.Casas.Where(t => t.Largura == 5).MinBy(t => Math.Abs(t.X - cx) + Math.Abs(t.Y - cy));
					foreach (var pausa in Visitar(srv, cli, zona, pequena, n, nome + "-5x5")) yield return pausa;
					// (2026-12-18, o pedido 445) Reaplicar duas quedas, inclusive a primeira, e cobrar que a outra casa continue inteira.
					var mundo445 = World.Instancia!;
					var camada445 = mundo445.CamadasDoCenarioDeTeste.FirstOrDefault(l => l.Name == "Bairros");
					var parede445 = new Vector2I(c.PortaX, c.Y);
					cli.CenarioCaido.Add((parede445.X, parede445.Y));
					mundo445.ReaplicarEstragoDeTeste();
					bool parte = mundo445.CupulaDeTeste445(c) == null && camada445?.GetCellSourceId(parede445) == -1
						&& camada445.GetCellSourceId(parede445 + Vector2I.Down) >= 0 && mundo445.PortaDoMapaDeTeste(c.Porta.X, c.Porta.Y)?.Visible == true;
					cli.CenarioCaido.Add(c.Porta);
					mundo445.ReaplicarEstragoDeTeste();
					Afirmar("CID445.9. a cupula cai uma vez, sem repor parede ou porta nem afetar a vizinha",
						parte && camada445?.GetCellSourceId(parede445) == -1 && mundo445.PortaDoMapaDeTeste(c.Porta.X, c.Porta.Y) == null
						&& Fachada445(pequena), $"parede {parede445}, porta {c.Porta}, primeira queda {parte}");
					// (2026-12-18, o pedido 446) A mesma casa de duas torres vista do passeio a oeste, com o personagem no mapa.
					// (2026-12-20, o pedido 459) Repassar pela parede destruida depois de soltar o bairro todo.
					if (camada445?.GetParent() is PlanetaPreFeito teste459)
					{
						var perto459 = camada445.MapToLocal(parede445);
						teste459.CentrarParaTeste459(perto459 + new Vector2(250, 250) * T);
						bool saiu459 = camada445.GetCellSourceId(parede445 + Vector2I.Down) < 0;
						teste459.CentrarParaTeste459(perto459);
						Afirmar("CID459.4. estrago permanece depois da recarga", saiu459 && mundo445.CupulaDeTeste445(c) == null
							&& camada445.GetCellSourceId(parede445) < 0 && camada445.GetCellSourceId(parede445 + Vector2I.Down) >= 0
							&& mundo445.PortaDoMapaDeTeste(c.Porta.X, c.Porta.Y) == null && Fachada445(pequena));
						teste459.CentrarParaTeste459(null);
					}
					var lado = No(pequena.PortaX - 4, pequena.Porta.Y - 2);
					srv.MoveToZone(cli.LocalId, ZoneKey.Premade(zona), lado);
					yield return 1.0;
					foreach (var pausa in Foto445(pequena, n, "lateral")) yield return pausa;
				}
				camera.Zoom = zoom;
			}
			foreach (var c in apagadas) if (IsInstanceValid(c)) c.Visible = true;
		}
		if (n == 5) foreach (var pausa in RetratosDeVampa(srv, cli)) yield return pausa;
	}
}
