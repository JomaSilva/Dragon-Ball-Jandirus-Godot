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

	// (2026-12-15, o pedido 393) Entrar e sair com as teclas de andar. O teleporte so leva o fotografo ate a rua.
	private IEnumerable Visitar(GameServer srv, GameClient cli, string zona, CidadeProcedural.Casa c, int n, string nome)
	{
		var p = c.Porta;
		var outra = Bairros.De(zona)[0].Casas.First(t => t.Porta != p).Porta;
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
			&& Bate(camada, new Vector2I(p.X, p.Y - 1), material.Telhado), $"fechou {fechou}, porta {p}, linha {Linha()}, casa {mundo.CasaAbertaDeTeste}");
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
				int desenhadas = camada == null ? 0 : cidades.SelectMany(c => c.Celulas()).Count(t => camada.GetCellSourceId(new Vector2I(t.X, t.Y)) >= 0);
				int pedidas = cidades.Sum(c => c.Celulas().Count());
				Afirmar($"CID8. {zona} mostra todas as ruas e fachadas", pedidas > 0 && desenhadas == pedidas, $"{desenhadas}/{pedidas}");
				// (2026-12-15, o pedido 393) Conferir os atlas de todas as casas, incluindo as que a camera nao visita.
				bool atlas = true;
				foreach (var b in cidades)
					foreach (var casa in b.Casas)
					{
						atlas &= World.Instancia.PortaDoMapaDeTeste(casa.Porta.X, casa.Porta.Y) != null;
						atlas &= PlanetaProcedural.Resolver(Bairros.Piso(casa), out _, out _);
						for (int y = casa.Y; y < casa.Y + casa.Altura; y++)
							for (int x = casa.X; x < casa.X + casa.Largura; x++)
							{
								if (Bairros.Movel(casa, x, y) is { } m) atlas &= PlanetaProcedural.Resolver(m, out _, out _);
								if (!casa.Contem(x, y)) atlas &= camada?.GetCellSourceId(new Vector2I(x, y)) == -1;
							}
					}
				Afirmar($"CID20. {zona} portas animadas, recuos livres e sprites existentes", atlas);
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
				camera.Zoom = zoom;
			}
			foreach (var c in apagadas) if (IsInstanceValid(c)) c.Visible = true;
		}
	}
}
