#if DEBUG
using Jandirus.Core.Appearance;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

// (2026-12-23, o pedido 481) O palco do robo `--telas481` (`Client/RoboDasTelas481.cs`): corpos sem cerebro que lutam quando o robo manda, pelas
// portas do jogo (`Atacar`, `Guardar`, `Carregar`, `Arremessar`, `Nocautear`). A tela os recebe como recebe qualquer vizinho. Sem regra nenhuma aqui.
public sealed partial class GameServer
{
	private readonly List<int> Palco481_Nascidos = [];

	/// <summary>O canto esquerdo de um corredor de chao perto do robo, ou nulo.</summary>
	internal Vec2? Palco481_Chao(int dono, int tiles) =>
		_players.TryGetValue(dono, out ServerPlayer? p) && FaixaDeChaoDaFoto(p, tiles, 2, out Vec2 canto) ? canto : null;

	internal int Palco481_Corpo(int dono, Vec2 onde, string raca, string genero, int idade, Appearance visual, Facing rumo, string porte = "Medium")
	{
		if (!_players.TryGetValue(dono, out ServerPlayer? p)) return 0;
		int id = ForjarCorpoDeFoto(dono, onde - p.Pos, "Lutador " + (Palco481_Nascidos.Count + 1), 5000, comEscada: false);
		if (id == 0) return 0;
		ServerPlayer c = _players[id];
		(c.Race, c.Genero, c.Idade, c.Facing, c.Visual) = (raca, genero, idade, rumo, visual);
		c.Ficha.Race = raca;
		c.Ficha.tamanhoNosMods = Jandirus.Core.Races.Tamanhos.Da(porte);   // (2026-12-23, o pedido 482)
		c.Ficha.MeditateGivesKiRegen = c.Ficha.canPower = 1;
		c.Ficha.Ki = c.Ficha.MaxKi * 0.5;
		_visual?.Sanear(c.Visual, raca, genero);
		// o corpo da foto nasce Saiyajin (2026-12-23, o pedido 482: o rabo sai sem ferida, que cortado ele respingava no chao da foto)
		if (raca != "Saiyan") c.Combate.Corpo.Partes.RemoveAll(m => m.Nome == Jandirus.Core.Combat.Body.NomeDoRabo);
		ReapresentarAparencia(c);
		Palco481_Nascidos.Add(id);
		return id;
	}

	/// <summary>Leva um corpo pro lugar dele na foto, parado e virado.</summary>
	internal void Palco481_Por(int id, Vec2 onde, Facing rumo)
	{
		if (Palco481_De(id) is not { } p) return;
		(p.Pos, p.Facing, p.Moving) = (onde, rumo, false);
		(p.TiquesDeVoo, p.ArrastoRestante) = (0, 0);
	}

	/// <summary>Veste uma forma ja dominada, sem a cena da estreia.</summary>
	internal bool Palco481_Forma(int id, string forma)
	{
		if (Palco481_De(id) is not { } p || Jandirus.Core.Forms.Catalogo.Def(forma) is not { } d) return false;
		// o tanque de quem fica na forma, como no palco da velhice: o de fabrica acabava em menos de um segundo
		p.Ficha.baseKi = Math.Max(p.Ficha.baseKi, 5_000_000_000);
		p.Ficha.Statify();
		p.Ficha.Ki = p.Ficha.MaxKi;
		EntrarNaForma(p, d, semCena: true);
		p.FuriaAte = NowMs() + 600_000;   // (2026-12-23, o pedido 482) o Legendary da foto nao perde o controle e bate no vizinho
		return p.Forma.Atual == d.Id;
	}

	internal void Palco481_SairDaForma(int id) { if (Palco481_De(id) is { } p) Reverter(p, ""); }

	internal int Palco481_Npc(int dono, string molde, Vec2 onde, Facing rumo)
	{
		if (!_players.TryGetValue(dono, out ServerPlayer? d)) return 0;
		if (NascerNpc(molde, d.Zone, onde, (ulong)(481_000 + Palco481_Nascidos.Count), planeta: "Earth") is not { } n) return 0;
		n.Cerebro = null;

		(n.Pos, n.Facing) = (onde, rumo);
		if (n.Papel is { EhChefe: true }) EntrarNoDegrau(n, cura: 0, anunciar: false);
		Palco481_Nascidos.Add(n.Id);
		return n.Id;
	}

	internal string Palco481_NomeDoMolde(string molde) => _moldes?.Get(molde)?.Nome ?? "";

	/// <summary>O outro jogador ligado pela rede, ou 0.</summary>
	internal int Palco481_Visitante(int eu) => Jogadores.FirstOrDefault(p => p.Id != eu && p.Peer != null && p.Race.Length > 0)?.Id ?? 0;
	/// <summary>O recem-criado nao sabe reunir energia (e o Ki Unlocked que ensina), e a tecla C dele e recusada.</summary>
	internal void Palco481_SabeReunir(int id) { if (Palco481_De(id) is { } p) p.Ficha.MeditateGivesKiRegen = p.Ficha.canPower = 1; }
	internal void Palco481_Trazer(int eu, int quem, Vec2 onde) { if (Palco481_De(eu) is { } p) MoveToZone(quem, p.Zone, onde); }

	private ServerPlayer? Palco481_De(int id) => _players.GetValueOrDefault(id);

	/// <summary>Um golpe pela porta da tecla, ja sem a recarga do anterior.</summary>
	internal void Palco481_Golpe(int id, int alvo, bool pesado = false)
	{
		if (Palco481_De(id) is not { } p) return;
		p.Combate.Recarga = 0;
		p.AlvoId = alvo;
		Atacar(p, pesado ? Protocol.Golpe.Pesado : Protocol.Golpe.Leve);
	}

	/// <summary>O golpe que uma tecnica de corpo da (o `GolpeG3` do Lariat e do Zanzoken Rush), ou a volta do Spin Attack.</summary>
	internal void Palco481_Tecnica(int id, int alvo, bool giro)
	{
		if (Palco481_De(id) is not { } p || Palco481_De(alvo) is not { } a) return;
		if (!giro) { GolpeG3(p, a, 0); return; }
		p.Ficha.Ki = p.Ficha.MaxKi;
		_prontoG3.Remove(id);
		GiratorioG7(p);
	}

	/// <summary>As outras duas portas que levam um corpo: o tiro que arremessa, e a cabeca do feixe que o pega.</summary>
	internal void Palco481_Tiro(int id, Vec2 rumo, bool feixe)
	{
		if (Palco481_De(id) is not { } p) return;
		var tiro = new Jandirus.Core.Combat.Projetil { Nome = "tiro da bancada", Rumo = rumo, Bp = 5000 };
		if (feixe) ComecarArrasto(tiro, p); else Arremessar(p, tiro, 2);
	}

	/// <summary>Quanto falta, em ms, do golpe que este corpo comecou.</summary>
	internal long Palco481_RestoDoGolpe(int id) => Palco481_De(id) is { } p ? p.AtaqueAte - NowMs() : 0;

	/// <summary>Um vislumbre do embate de zanzoken entre os dois, sem o embate em volta.</summary>
	internal void Palco481_Vislumbre(int a, int b)
	{
		if (Palco481_De(a) is { } x && Palco481_De(b) is { } y) Vislumbrar(new Embate { A = x, B = y });
	}

	/// <summary>O chute que chega na tecla de quem esta sem as duas pernas: o golpe que o servidor aceita.</summary>
	internal byte Palco481_GolpeAceitoSemPernas(int id)
	{
		if (Palco481_De(id) is not { } p) return 255;
		var pernas = p.Combate.Corpo.Partes.Where(m => m.Nome.StartsWith("Perna", StringComparison.Ordinal)).ToList();
		foreach (var m in pernas) m.Decepado = true;
		byte golpe = GolpeAceito481(p, 2);
		foreach (var m in pernas) m.Decepado = false;
		return golpe;
	}

	/// <summary>Poe (ou tira) um saco de pancada no tile da frente deste corpo.</summary>
	internal void Palco481_Saco(int id, bool por)
	{
		_noChao.RemoveAll(o => o.Id == IdDoSaco481);
		if (Palco481_De(id) is not { } p) return;
		if (por)
		{
			Vec2 frente = Jandirus.Core.Combat.MeleeArea.Frente(p.Facing);
			var saco = new Obra { Id = IdDoSaco481, Tipo = "Punching_Bag", Aparafusada = true, X = p.Pos.X + frente.X * 32, Y = p.Pos.Y + frente.Y * 32 };
			saco.PorZona(p.Zone);
			_noChao.Add(saco);
		}
		MandarObras(p.Zone);
	}
	private const int IdDoSaco481 = 481_999;

	internal void Palco481_Bebe(int id, bool bebe)
	{
		if (Palco481_De(id) is not { } p) return;
		p.BebeRestanteS = bebe ? 3600 : 0;
		TrocarAparencias(p);
	}

	internal void Palco481_Tuffle(int id, bool ligado)
	{
		if (Palco481_De(id) is not { } p) return;
		p.Ficha.NeoTuffle = ligado;
		TrocarAparencias(p);
	}

	/// <summary>Leva este jogador, vivo e com o bilhete, ao posto da Vovo no Outro Mundo ou ao do Kai no Ceu.</summary>
	internal void Palco481_AoAlem(int id, bool ceu)
	{
		if (Palco481_De(id) is not { } p) return;
		ZoneKey z = ZoneKey.Premade(ceu ? Alem.ZonaDoCeu : Alem.ZonaDoOutroMundo);
		MoveToZone(id, z, ceu ? PontoDeNascimento(z) : MesaDoEnma(z));
		p.Viagens417.Visitante = true;
	}

	/// <summary>
	/// A Vovo Uranai do mundo deste jogador, onde ela esta e se ela esta mesmo sem mente. Com `comMente` e outra, nascida e vestida pela mesma porta
	/// com o defeito ligado; o `Palco481_Limpar` a tira.
	/// </summary>
	internal (int Id, Vec2 Onde, bool SemMente) Palco481_Vovo(int id, bool comMente = false)
	{
		if (Palco481_De(id) is not { } p || GuiaPerto417(p) is not { } v) return default;
		if (!comMente) return (v.Id, v.Pos, v.Cerebro == null);
		if (NascerNpc(BabaTerra417, v.Zone, v.Pos, 481) is not { } outra) return default;
		VovoComMenteDeTeste = true;
		VestirAVovo481(outra);
		VovoComMenteDeTeste = false;
		Palco481_Nascidos.Add(outra.Id);
		return (outra.Id, outra.Pos, outra.Cerebro == null);
	}

	internal void Palco481_Chegada(int id) { if (Palco481_De(id) is { } p) AnunciarChegadaDoChefe(p, "Earth", "Bancada das telas."); }

	/// <summary>Abre a lista de quem enfrentar na mente com estes chefes entre os vistos.</summary>
	internal void Palco481_FotoNaMente(int id, params string[] moldes)
	{
		if (Palco481_De(id) is not { } p) return;
		foreach (string molde in moldes) p.ChefesVistos.Add(molde);
		MandarOponentesDaMente(p, abrir: true);
	}
	/// <summary>(2026-12-23, o pedido 482) Um conhecido deste tamanho entra na lista de quem enfrentar na mente.</summary>
	internal void Palco481_ConhecidoNaMente(int id, string nome, string porte, int idade, Appearance cara)
	{
		if (Palco481_De(id) is not { } p) return;
		p.Social.Conhecidos["palco482:" + nome] = new Jandirus.Core.Social.Conhecido
		{
			Assinatura = "palco482:" + nome, Nome = nome, Raca = "Saiyan", Genero = "Male", Idade = idade, VistoEm = NowMs(), DesdeMs = NowMs(),
			AparenciaVista = cara, TamanhoVisto = Jandirus.Core.Races.Tamanhos.Da(porte),
		};
		MandarOponentesDaMente(p, abrir: true);
	}
	internal void Palco481_ChefesNaMente(int id, params string[] moldes)
	{
		if (Palco481_De(id) is not { } p) return;
		p.ChefesVistos.UnionWith(moldes);
		MandarOponentesDaMente(p, abrir: true);
	}
	internal void Palco481_FecharAMente(int id) { if (Palco481_De(id) is { } p) MandarOponentesDaMente(p, abrir: false); }

	internal int Palco481_GolpeDe(int id) => Palco481_De(id)?.GolpeDesenhado ?? 0;
	internal void Palco481_Guarda(int id, bool erguida) => Palco481_De(id)?.Combate.Guardar(erguida);
	internal void Palco481_Nadar(int id) { if (Palco481_De(id) is { } p) (p.Ficha.Ki, p.Nadando, p.NadoJaMolhou) = (p.Ficha.MaxKi, true, true); }

	/// <summary>A agua mais perto deste jogador, com agua em volta, e a margem dela. Nulo se nao ha.</summary>
	internal (Vec2 Agua, Vec2 Margem)? Palco481_Lago(int id)
	{
		const int T = ZoneCollision.TileSize;
		if (Palco481_De(id) is not { } p || MapaDaZonaOuCatalogo(p.Zone) is not { } mapa) return null;
		bool Agua(Vec2 v) => MoveRules.NaAgua(mapa, v, planeta: Espaco.EhPlaneta(p.Zone));
		for (int r = 2; r < 120; r++)
			for (int i = -r; i <= r; i++)
				foreach (var (x, y) in new[] { (i, -r), (i, r), (-r, i), (r, i) })
				{
					Vec2 v = p.Pos + new Vec2(x * T, y * T);
					if (Agua(v) && Agua(v + new Vec2(T, 0)) && Agua(v - new Vec2(T, 0)) && Agua(v + new Vec2(0, T)) && Agua(v - new Vec2(0, T)))
						return (v, mapa.PontoLivrePerto(v));
				}
		return null;
	}
	internal void Palco481_Virar(int id, Facing rumo) { if (Palco481_De(id) is { } p) p.Facing = rumo; }

	internal void Palco481_Carga(int id, bool ligada)
	{
		if (Palco481_De(id) is not { } p) return;
		p.Ficha.stamina = p.Ficha.maxstamina;
		Carregar(p, ligada);
	}

	internal void Palco481_Arremesso(int id, Vec2 rumo, int tiques) { if (Palco481_De(id) is { } p) { p.ApontarRumoDoGolpe(rumo); Arremessar(p, rumo, 5000, tiques); } }
	internal void Palco481_Nocaute(int id) { if (Palco481_De(id) is { } p) Nocautear(p); }
	internal void Palco481_Inteiro(int id) => Palco481_De(id)?.Combate.Curar();
	internal void Palco481_Acordar(int id) { if (Palco481_De(id) is { } p) { p.Ficha.KO = false; p.Combate.NocauteRestante = 0; } }

	/// <summary>O corpo morre e deixa o cadaver do jogo no lugar. Devolve o id do cadaver.</summary>
	internal int Palco481_Morte(int id)
	{
		if (Palco481_De(id) is not { } p) return 0;
		ServerPlayer morto = DeixarOCadaver(p);
		RemoverNpc(p);
		Palco481_Nascidos.Remove(id);
		Palco481_Mortos.Add(morto);
		return morto.Id;
	}

	internal void Palco481_Idade(int id, int anos)
	{
		if (Palco481_De(id) is not { } p) return;
		int antes = p.Idade;
		p.Idade = anos;
		AIdadeMudou(p, antes);
	}

	/// <summary>(2026-12-23, o pedido 482) A escolha de tamanho da criacao, escrita na ficha: o desenho e a aba Stats a leem dela.</summary>
	internal void Palco481_Tamanho(int id, string porte)
	{
		if (Palco481_De(id) is not { } p) return;
		p.Ficha.tamanhoNosMods = Jandirus.Core.Races.Tamanhos.Da(porte);
		TrocarAparencias(p);
	}

	/// <summary>(2026-12-23, o pedido 482) Junta dois corpos da foto pela danca, sem a cena. E os separa.</summary>
	internal void Palco481_Fundir(int dono, int passageiro)
	{
		if (Palco481_De(dono) is { } a && Palco481_De(passageiro) is { } b) Fundir(a, b, Jandirus.Core.Social.TipoDeFusao.Danca, estragada: false);
	}
	internal void Palco481_Separar(int dono) { if (FusaoDe(dono) is { } f) Separar(f, "bancada"); }

	internal void Palco481_Aureola(int id, bool scouter)
	{
		if (Palco481_De(id) is not { } p) return;
		p.PoderesConcedidos = scouter ? p.PoderesConcedidos | Protocol.Poder.Scouter : p.PoderesConcedidos & ~Protocol.Poder.Scouter;
		ReapresentarAparencia(p);
	}

	/// <summary>O personagem do robo muda de raca, corpo e idade na ficha, como se tivesse nascido assim.</summary>
	internal void Palco481_Eu(int id, string raca, string genero, int idade, Appearance visual)
	{
		if (Palco481_De(id) is not { } p) return;
		(p.Race, p.Genero, p.Idade, p.Visual) = (raca, genero, idade, visual);
		p.Ficha.Race = raca;
		p.Ficha.MeditateGivesKiRegen = p.Ficha.canPower = 1;
		_visual?.Sanear(p.Visual, raca, genero);
		TrocarAparencias(p);
	}

	internal Appearance? Palco481_Visual(int id) => Palco481_De(id)?.Visual;
	internal bool Palco481_NoAr(int id) => Palco481_De(id)?.LevadoPeloGolpe == true;

	private readonly List<ServerPlayer> Palco481_Mortos = [];
	internal void Palco481_Limpar()
	{
		foreach (ServerPlayer c in Palco481_Mortos) DesfazerOCadaver(c);   // o cadaver nao mora no `_players`, e ficava no caminho do proximo caso
		Palco481_Mortos.Clear();
		foreach (int id in Palco481_Nascidos)
			if (Palco481_De(id) is { } p) { PararCarga(p); RemoverNpc(p); }
		Palco481_Nascidos.Clear();
	}
}
#endif
