using Jandirus.Core.Forms;
using Jandirus.Core.Skills;
using Jandirus.Core.Tech;
using Jandirus.Core.World;

namespace Jandirus.Server;

// (2026-12-16, o pedido 417) Cada vaga guarda o proprio ponto de retorno e os sistemas em que pisou. O apelido de um mundo pode mudar.
public sealed class RegistroDeViagem417
{
	public HashSet<string> Sistemas = [];
	public bool Visitante;
	public string Planeta = "";
	public byte Tipo;
	public ulong Semente;
	public float X, Y;
	public int Nave;
	public long Construida;
	public ZoneKey Zona() => new(Tipo, Planeta, Semente);
}

public sealed partial class GameServer
{
	private const string BabaTerra417 = "baba_terra_417", BabaAlem417 = "baba_alem_417", KaiCeu417 = "kai_ceu_417";
	private readonly Dictionary<string, ServerPlayer> _mestres417 = [];
	private readonly Dictionary<int, (Nave Nave, long Fim, double Casco)> _reparos417 = [];

	private void LimparViagens417()
	{
		_mestres417.Clear();
		_reparos417.Clear();
		_rotas417.Clear();
	}

	private static bool CorpoNaViagem417(ServerPlayer p) => !p.Ficha.dead && !p.Ficha.KO && !p.Deitado && !p.Ficha.IsInFight;

	private bool ViagemLivre417(ServerPlayer p) => p.Peer != null && EhJogador(p) && CorpoNaViagem417(p) && FichaDeVerdade(p) == p.Ficha
		&& !p.PersonagemConsumido && !EstaFundido(p.Id) && !NaMente(p) && PosseDoTuffleDe(p.Id) == null
		&& !EstaPilotando(p.Id) && !Agarrado(p) && AgarradoQueViaja(p) == null && PodeMexerOCorpo(p) && PorQueNaoSaiDaqui(p) == "";

	private static bool PlanetaParaVoltar417(ZoneKey z) => Espaco.EhPlaneta(z) && !AtlasDeAventura412.Eh(z)
		&& z.Name != Sistemas.NomeDeVampa && z.Name != Yardrat.Nome;

	private bool AquiPode417(ServerPlayer p)
	{
		if (NaveDesteInterior(p) is { } n) return CapitalMinha417(p, n) && !EmPane417(n) && n.ErguidaEm > 0;
		return PlanetaParaVoltar417(p.Zone) && !ZonaMorta(p.Zone) && MapaDaZonaOuCatalogo(p.Zone) is { } mapa
			&& !MoveRules.Occupied(mapa, p.Pos);
	}

	private static void MarcarVolta417(RegistroDeViagem417 v, ZoneKey z, Vec2 pos, Nave? n)
	{
		v.Nave = n?.Id ?? 0;
		v.Construida = n?.ErguidaEm ?? 0;
		v.Tipo = z.Kind;
		v.Planeta = z.Name;
		v.Semente = z.Seed;
		v.X = pos.X;
		v.Y = pos.Y;
	}

	private static bool CascoDaVolta417(RegistroDeViagem417 v, Nave n) =>
		n.Id == v.Nave && n.ErguidaEm > 0 && n.ErguidaEm == v.Construida && Naves.EhNave(n.Tipo) && !EmPane417(n);

	private static bool NavePousada417(ServerPlayer p, Nave n) => (Naves.EhPod(n.Tipo) || Naves.EhFoguete(n.Tipo))
		&& n.PilotoId == 0 && n.LancaEm == 0 && !n.TemRumo && n.ErguidaEm > 0 && PlanetaParaVoltar417(n.Zona)
		&& p.Conta.Length > 0 && string.Equals(n.DonoConta, p.Conta, StringComparison.OrdinalIgnoreCase);

	// (2026-12-16, o pedido 417) Pod e foguete nao tem interior. Procura chao junto ao casco pousado, mesmo depois de uma mudanca de planeta.
	private (ZoneKey Zona, Vec2 Pos)? AoLadoDoCasco417(ServerPlayer p, Nave n)
	{
		if (!NavePousada417(p, n) || ZonaMorta(n.Zona)) return null;
		var z = n.Zona;
		AcordarOMundoGerado(z);
		if (MapaDaZonaOuCatalogo(z) is not { } mapa) return null;
		List<Vec2> ocupados = [.. _noChao.Where(o => o.Zona.Equals(z)).Select(o => new Vec2(o.X, o.Y))
			.Concat(NavesParadasEm(z).Select(c => new Vec2(c.X, c.Y)))];
		var casco = new Vec2(n.X, n.Y);
		var pos = ChaoLivrePerto(z, casco, 1, mapa, ocupados, ZoneList(z.Hash));
		if (pos.Equals(casco) || MoveRules.Occupied(mapa, pos)) return null;
		return (z, pos);
	}

	// (2026-12-16, o pedido 417) Aplicado apenas quando o jogo ja reviveu a pessoa. Sem destino seguro volta a regra do dominio ou berco.
	private (ZoneKey Zona, Vec2 Pos)? Regresso417(ServerPlayer p)
	{
		var v = p.Viagens417;
		if (p.Ficha.dead || v.Planeta.Length == 0) return null;
		ZoneKey z = v.Zona();
		if (v.Nave != 0)
		{
			var n = _naves.FirstOrDefault(nave => CascoDaVolta417(v, nave));
			if (n == null) return null;
			if (v.Tipo != ZoneKey.KindInterior) return AoLadoDoCasco417(p, n);
			if (!CapitalMinha417(p, n) || !z.Equals(NaveGrande.ZonaDoInterior(n.Id)) || ZonaMorta(n.Zona)) return null;
		}
		else
		{
			if (!PlanetaParaVoltar417(z) || ZonaMorta(z)) return null;
			AcordarOMundoGerado(z);
		}
		var ponto = new Vec2(v.X, v.Y);
		if (MapaDaZonaOuCatalogo(z) is not { } mapa || !float.IsFinite(v.X) || !float.IsFinite(v.Y)) return null;
		if (MoveRules.Occupied(mapa, ponto)) ponto = mapa.PontoLivrePerto(ponto);
		if (MoveRules.Occupied(mapa, ponto)) return null;
		return (z, ponto);
	}

	// (2026-12-16, o pedido 417) Os dois postos da Baba compartilham um bilhete por viajante vivo. O Kai atende no Ceu.
	private static string GuiaDeViagem417(ZoneKey z) => z.Kind != ZoneKey.KindPremade ? "" : z.Name switch
	{
		"Earth" => BabaTerra417, Alem.ZonaDoOutroMundo => BabaAlem417, Alem.ZonaDoCeu => KaiCeu417, _ => ""
	};

	private ServerPlayer? GuiaPerto417(ServerPlayer p)
	{
		string guia = GuiaDeViagem417(p.Zone);
		if (guia == "" || ZonaMorta(p.Zone)) return null;
		if (_mestres417.TryGetValue(guia, out var npc) && _players.GetValueOrDefault(npc.Id) == npc && npc.Zone.Equals(p.Zone)) return npc;
		if (_moldes?.Get("cidadao") is not { } modelo || _racas == null || MapaDaZonaOuCatalogo(p.Zone) is not { } mapa) return null;
		bool kai = guia == KaiCeu417;
		if (_moldes.Get(guia) == null)
		{
			var molde = modelo.Copiar();
			molde.Id = guia;
			molde.Racas = [kai ? "Kai" : "Human"];
			molde.Generos = [kai ? "Male" : "Female"];
			molde.Vagueia = false;
			_moldes.Registrar(molde);
		}
		var onde = guia == BabaAlem417 ? MesaDoEnma(p.Zone) : PontoDeNascimento(p.Zone);
		onde = mapa.PontoLivrePerto(onde + new Vec2(4 * ZoneCollision.TileSize, 0));
		npc = NascerNpc(guia, p.Zone, onde, Espaco.Hash64(guia));
		if (npc == null) return null;
		npc.Name = npc.Ficha.Name = kai ? "Kai do Céu" : "Vovó Uranai Baba";
		if (!kai) VestirAVovo481(npc);
		npc.Ficha.Zeni = 0;
		TrocarAparencias(npc);
		_mestres417[guia] = npc;
		return npc;
	}

	// (2026-12-23, o pedido 481) A VOVO URANAI SAIA COM A ROUPA SORTEADA DE UM CIDADAO, uma em cada mundo. Ela nao tem folha propria: veste o corpo
	// novo de mulher e pecas que o jogo ja tem -- o manto, o chapeu de bruxa e um corte de cabelo --, com a cor daqui. Fica parada e de frente: sem
	// mente, como o Bills fora da luta. Com a de cidadao ela treinava soco no lugar.
	private static void VestirAVovo481(ServerPlayer vovo)
	{
		const string roupas = "res://Assets/Sprites/Clothes/";
		var v = vovo.Visual;
		(v.Corpo, v.Tom, v.Cabelo, v.CorCabelo, v.CorOlho) = (0, 0, "Stylish", new Jandirus.Core.Appearance.Rgb(206, 120, 150), null);
		v.Roupa =
		[
			new(roupas + "Clothes_HoodlessCloak.tres", null, "02C28341C8B478"),
			new(roupas + "Marisa Hat.tres", null, "1B0202C"),
		];
		(vovo.Facing, vovo.Moving) = (Facing.South, false);
		if (!VovoComMenteDeTeste) vovo.Cerebro = null;
	}

	/// <summary>DEFEITO INJETADO (`--telas481`): a Vovo Uranai fica com a mente de cidadao. Falso em jogo, sempre.</summary>
	internal static bool VovoComMenteDeTeste;

	private static bool BabaPode417(ZoneKey z, bool vivo, bool convite, bool ida) =>
		vivo && GuiaDeViagem417(z) == (ida ? BabaTerra417 : BabaAlem417) && (ida || convite);

	// (2026-12-16, o pedido 417) Apontar a tecla E nao cria NPC dentro da enumeracao dos jogadores.
	private (int Id, string Tipo, string Nome) GuiaDaTecla417(ServerPlayer p)
	{
		string tipo = GuiaDeViagem417(p.Zone);
		if (tipo == BabaAlem417 && (!p.Viagens417.Visitante || p.Ficha.dead)) return (0, "", "");
		if (tipo == BabaTerra417 && p.Ficha.dead) return (0, "", "");
		if (!_mestres417.TryGetValue(tipo, out var n) || _players.GetValueOrDefault(n.Id) != n || n.Deitado || !AoAlcanceDaTeclaE(p, n))
			return (0, "", "");
		return (n.Id, tipo, n.Name);
	}

	private void TratarGuia417(ServerPlayer p, string cmd)
	{
		if (GuiaPerto417(p) is not { } guia || guia.Ficha.dead || guia.Ficha.KO || !AoAlcanceDaTeclaE(p, guia))
		{
			Avisar(p, "Aproxime-se do guia de viagem.");
			return;
		}
		if (cmd == "viagem:kai" && GuiaDeViagem417(p.Zone) == KaiCeu417)
		{
			if (!DespertarDivino.JaDespertou(p.Ficha)) { Avisar(p, "Desperte o Ki divino antes desta aula."); return; }
			if (p.Livro.Sabe(EnsinoDeSkill.KaiKai)) { Avisar(p, "Você já conhece o Kai Kai."); return; }
			p.Livro.Dar(EnsinoDeSkill.KaiKai);
			MandarSkills(p);
			Persistir(p);
			Avisar(p, "O Kai do Céu ensinou o Kai Kai.");
			return;
		}
		bool ida = cmd == "viagem:ida";
		if ((!ida && cmd != "viagem:volta") || !BabaPode417(p.Zone, !p.Ficha.dead, p.Viagens417.Visitante, ida)) return;
		var z = ZoneKey.Premade(ida ? Alem.ZonaDoOutroMundo : "Earth");
		if (_catalogo?.Get(z.Name) == null || ZonaMorta(z))
		{
			if (ida) { Avisar(p, "O destino de Baba está indisponível."); return; }
			p.Viagens417.Visitante = false;
			MandarProBerco(p);
		}
		else
		{
			p.Viagens417.Visitante = ida;
			MoveToZone(p.Id, z, ida ? MesaDoEnma(z) : PontoDeNascimento(z));
		}
		Persistir(p);
	}

	private void LinhasViagem417(ServerPlayer p, Action<string, string> add)
	{
		var v = p.Viagens417;
		if (v.Planeta != "")
		{
			add("", v.Nave == 0 ? $"Renascimento em {NomeDoPlaneta(v.Planeta)}." : v.Tipo == ZoneKey.KindInterior
				? $"Renascimento na Capital #{v.Nave}." : $"Renascimento junto à nave #{v.Nave} quando pousada.");
			add("viagem:apagar", "Voltar a renascer no domínio ou berço");
		}
		if (AquiPode417(p)) add("viagem:marcar", "Renascer aqui após reviver");
		if (NavePerto(p) is { } pod && NavePousada417(p, pod) && !ZonaMorta(p.Zone))
			add($"viagem:nave:{pod.Id}:{pod.ErguidaEm}", $"Renascer ao lado da nave #{pod.Id} quando pousada");
		if (AlvoDoReparo417(p) is { } n)
		{
			add("", $"Capital #{n.Id} · Casco {n.Armadura / n.ArmaduraMax * 100:0}%");
			if (EmPane417(n)) add("", "Em pane. O embarque dispensa senha, mas o leme está bloqueado.");
			if (_reparos417.TryGetValue(p.Id, out var conserto))
			{
				long s = Math.Max(0, (conserto.Fim - NowMs() + 999) / 1000);
				add("", $"Reparo em curso. Permaneça perto por mais {s} s.");
			}
			else if (CapitalMinha417(p, n) && CascoDanificado417(n)) add("viagem:reparar", "Reparar a Capital · 30 s junto ao casco ou na ponte");
		}
		if (GuiaPerto417(p) is not { } guia)
		{
			add("", "Encontre Baba na Terra ou o mestre Kai no Céu, perto do ponto de chegada.");
			return;
		}
		var (x, y) = CatalogoDeObras.Celula(guia.Pos.X, guia.Pos.Y);
		add("", $"{guia.Name} · {x}, {y}");
		if (!AoAlcanceDaTeclaE(p, guia)) { add("", "Aproxime-se do guia de viagem."); return; }
		switch (GuiaDeViagem417(p.Zone))
		{
			case KaiCeu417: add("viagem:kai", "Aprender Kai Kai · Requer Ki divino desperto"); break;
			case BabaTerra417: add("viagem:ida", "Visitar o Outro Mundo com Baba"); break;
			case BabaAlem417 when v.Visitante && !p.Ficha.dead: add("viagem:volta", "Encerrar a visita e voltar com Baba"); break;
		}
	}

	private void AcaoViagem417(ServerPlayer p, string cmd)
	{
		if (cmd == "viagem:kai" && p.Ficha.dead && p.MortoDePe && !p.Deitado && p.Peer != null && EhJogador(p) && !p.Ficha.IsInFight
			&& !Agarrado(p) && !EstaPilotando(p.Id) && FichaDeVerdade(p) == p.Ficha && GuiaDeViagem417(p.Zone) == KaiCeu417)
		{
			TratarGuia417(p, cmd);
			return;
		}
		if (!ViagemLivre417(p)) { Avisar(p, "Viaje de pé, fora de combate e sem carregar ninguém."); return; }
		if (cmd.StartsWith("viagem:nave:", StringComparison.Ordinal))
		{
			if (NavePerto(p) is not { } pod || cmd != $"viagem:nave:{pod.Id}:{pod.ErguidaEm}" || !NavePousada417(p, pod) || ZonaMorta(p.Zone)) return;
			MarcarVolta417(p.Viagens417, p.Zone, p.Pos, pod);
			Persistir(p);
			Avisar(p, "Ponto de renascimento registrado.");
			return;
		}
		switch (cmd)
		{
			case "viagem:marcar":
				if (!AquiPode417(p)) return;
				MarcarVolta417(p.Viagens417, p.Zone, p.Pos, NaveDesteInterior(p));
				Persistir(p);
				Avisar(p, "Ponto de renascimento registrado.");
				break;
			case "viagem:apagar":
				p.Viagens417.Nave = 0;
				p.Viagens417.Planeta = "";
				Persistir(p);
				break;
			case "viagem:reparar":
				if (AlvoDoReparo417(p) is not { } n || !CapitalMinha417(p, n) || !CascoDanificado417(n)) return;
				if (_reparos417.TryAdd(p.Id, (n, NowMs() + 30000, n.Armadura))) Avisar(p, "Reparo iniciado. Permaneça perto por 30 segundos.");
				break;
			default: TratarGuia417(p, cmd); break;
		}
	}
}
