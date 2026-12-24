using Godot;
using Jandirus.Core.Items;
using Jandirus.Core.Npc;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// ============================ O CARGO PATRULHA GALACTICA (dono, 2026-10-31, o pedido 198i) ============================
/// O dono pediu o cargo Patrulha Galactica sem limite de membros; missoes de derrotar NPCs procurados pela galaxia (zeni e karma) e de ir
/// atras do procurado localizado ou denunciado; um botao no nav system, so pra eles, que mira o planeta da missao; um scouter de graca que
/// serve de radio; e o requisito: 50 mil de BP, karma maior que 0 e nao ser procurado (o texto inteiro esta no PEDIDO-2026-10-23.md, 198i).
///
///   * ENTRAR (`patrulha_entrar`): o BP base de `PatrulhaGalactica.BpParaEntrar`, karma acima de 0, sem ficha de procurado e fora da
///     prisao. Quem entra ganha um SCOUTER (o radio da Patrulha: o mesmo item da bancada de pesquisa, com a frequencia do radio) e a primeira
///     missao. SAIR: `patrulha_sair`. Quem vira procurado, ou perde o karma, e EXPULSO no segundo seguinte. A ficha da Patrulha
///     (`FichaDaPatrulha`, `patrulha.json`) guarda o cargo e a missao.
///   * A MISSAO (`patrulha_missao` mostra a de agora; sem missao, pega uma):
///       - (2026-10-31, o pedido 200) O VILAO POS-SAGA vem antes de tudo: onde ele invade, so a Patrulha sabe (o chat de ninguem diz). Ele
///         vira a missao de todo membro sem missao ou atras de um foragido -- no instante em que invade, e de novo a cada planeta novo
///         (`MissaoDeInvasao`) --, e quem o derrota ganha o zeni da missao do vilao (`PatrulhaGalactica.ZeniDaMissaoDeVilao`).
///       - O PROCURADO JOGADOR LOCALIZADO OU DENUNCIADO vem primeiro: a Patrulha manda o membro ao planeta onde sabe que ele esta (onde a
///         nave dela o cacou, ou onde foi denunciado). Cumprida quando o membro o ENTREGA (`patrulha_chamar`); a Patrulha prende-lo antes, ou
///         ele sair do jogo, a cancela.
///       - SEM ELE, UM FORAGIDO NPC: um planeta com povo, e o foragido nasce la quando o membro chega -- o vilao avulso, pela porta dele
///         (`NascerVilao`). Derrota-lo cumpre a missao. (2026-12-08, o pedido 313e) POR COINCIDENCIA (10% das vezes, e so com outro jogador
///         vivo num planeta em que o foragido pode nascer), o planeta e um desses, com ou sem povo -- o dono: *"quando tem missao de ir
///         atras de um fugitivo o jogo sem querer colocar ele em um planeta q ja tem jogador"*. Ver `ChanceDaCoincidenciaDoForagido`.
///       Cumprida, o premio da Patrulha (`PatrulhaGalactica.ZeniDaMissao` e `KarmaDaMissao`) -- alem do que o vilao e a recompensa ja pagam --,
///       e a proxima missao. Ela vence em `PatrulhaGalactica.MinutosDaMissao`.
///   * O BOTAO NO NAV (so o membro): o `S2C.MissaoDaPatrulha` diz ao cliente o planeta da missao (o endereco na carta, como a casa do Bills),
///     e a barra da carta ganha o "missão da Patrulha", que leva a carta ate la e o seleciona.
/// ===============================================================================================================================
/// Bancada: `--cargopgteste`; fotos: `--diagcargopg`.
/// </summary>
public sealed partial class GameServer
{
	/// <summary>Os tipos de missao.</summary>
	internal const byte MissaoForagido = 1, MissaoProcurado = 2, MissaoVilao = 3;

	/// <summary>Os verbos do cargo -- dentro das 24 letras do fio.</summary>
	internal const string VerboEntrar = "patrulha_entrar", VerboSair = "patrulha_sair", VerboMissao = "patrulha_missao";

	/// <summary>O que cada jogador ja recebeu no `S2C.MissaoDaPatrulha` (pelo id do corpo) -- so sai de novo quando muda.</summary>
	private readonly Dictionary<int, string> _missaoMandada = [];

	/// <summary>DEFEITO INJETADO (`--cargopgteste`): a Patrulha aceita qualquer um, sem requisito. Lido pelo <see cref="PorQueNaoEntra"/>. Falso em jogo, sempre.</summary>
	internal static bool CargoSemRequisitoDeTeste;

	/// <summary>E membro da Patrulha Galactica?</summary>
	internal bool MembroDaPatrulha(ServerPlayer pl) => FichaOuNulo(pl) is { Membro: true };

	/// <summary>Por que este corpo nao entra na Patrulha ("" = entra). Os tres requisitos do dono, e a prisao.</summary>
	internal string PorQueNaoEntra(ServerPlayer pl)
	{
		if (CargoSemRequisitoDeTeste) return "";
		if (pl.Ficha.BP < PatrulhaGalactica.BpParaEntrar)
			return $"a Patrulha Galáctica só aceita quem tem {PatrulhaGalactica.BpParaEntrar.ToString("N0", Pt)} de poder ou mais.";
		if (pl.Karma <= 0) return "a Patrulha Galáctica só aceita quem tem o karma limpo (maior que zero).";
		if (NivelDeProcurado(pl) > 0) return "a Patrulha Galáctica não aceita um procurado.";
		if (PresoNaPatrulha(pl)) return "quem cumpre pena não entra na Patrulha Galáctica.";
		return "";
	}

	/// <summary>`patrulha_entrar` -- os requisitos, o cargo, o scouter de graca e a primeira missao.</summary>
	private void EntrarNaPatrulha(ServerPlayer pl)
	{
		if (MembroDaPatrulha(pl)) { Avisar(pl, "você já é da Patrulha Galáctica."); return; }
		if (PorQueNaoEntra(pl) is { Length: > 0 } nao) { Avisar(pl, nao); return; }
		FichaDaPatrulha f = FichaDe(pl);
		f.Membro = true;
		f.MembroDesde = NowMs();
		f.Missao = null;
		SalvarAPatrulha();
		Avisar(pl, "PATRULHA GALÁCTICA: bem-vindo à Patrulha. A sua missão é manter a paz na galáxia -- e a Patrulha cuida dos seus.");
		if (pl.Mochila.Guardar(CatalogoDeItens.Scouter) == 0)
		{
			MandarMochila(pl);
			Persistir(pl);
			Avisar(pl, "a Patrulha te entrega um SCOUTER: ele lê o poder de luta e é o rádio da Patrulha.");
		}
		else
		{
			PorNoChao(pl.Zone, OndeCaiOQueSeLarga(pl), TipoDeLargado.Item, CatalogoDeItens.Scouter, 1);
			Avisar(pl, "a Patrulha te entrega um SCOUTER -- mas a sua mochila está cheia, e ele caiu aos seus pés.");
		}
		AnunciarNoMundo($"{pl.NomeVisto} entrou para a Patrulha Galáctica.");
		AvisarAsAbasDaPatrulha();   // (2026-12-05, o pedido 290) o nome dele entra na lista de membros da aba Cargos aberta de todo mundo
		GD.Print($"[patrulha] {pl.Name} entrou para a Patrulha");
		DarMissao(pl, f);
	}

	/// <summary>`patrulha_sair` -- deixa o cargo (e a missao).</summary>
	private void SairDaPatrulha(ServerPlayer pl)
	{
		if (FichaOuNulo(pl) is not { Membro: true } f) { Avisar(pl, "você não é da Patrulha Galáctica."); return; }
		DeixarOCargo(pl, f, "você deixa a Patrulha Galáctica. O scouter é seu.");
	}

	private void DeixarOCargo(ServerPlayer pl, FichaDaPatrulha f, string frase)
	{
		f.Membro = false;
		f.Missao = null;
		SalvarAPatrulha();
		Avisar(pl, frase);
		MandarAMissao(pl);
		AvisarAsAbasDaPatrulha();   // (2026-12-05, o pedido 290) quem sai (ou e expulso) some da lista da aba Cargos de todo mundo
	}

	// =====================================================================
	// A MISSAO
	// =====================================================================
	/// <summary>
	/// UMA MISSAO NOVA: o procurado jogador cuja posicao a Patrulha conhece primeiro (o da cacada de agora, ou o denunciado/avistado ONDE
	/// esta); sem ele, um foragido NPC num planeta com povo, longe do membro -- ou, por coincidencia (2026-12-08, o pedido 313e), no de
	/// outro jogador (`PlanetaDoForagido`).
	/// </summary>
	private void DarMissao(ServerPlayer pl, FichaDaPatrulha f)
	{
		long agora = NowMs();
		var m = new MissaoDaPatrulha { Ate = agora + (long)(PatrulhaGalactica.MinutosDaMissao * 60_000) };
		GarantirOsSoltos();
		ServerPlayer? procurado = _players.Values
			.Where(o => o != pl && EhPessoa(o) && (o.Peer != null || PatrulhaVeCorpoSemTelaDeTeste) && !o.Ficha.dead && NivelDeProcurado(o) > 0 && !PresoNaPatrulha(o)
						&& LocalizadoPelaPatrulha(o) && o.NomeDaCarona.Length == 0)   // (2026-12-24, o pedido 484) nem quem vai de carona numa fusao
			.OrderByDescending(o => NivelDeProcurado(o)).FirstOrDefault();
		// (2026-10-31, o pedido 200) O VILAO POS-SAGA vem primeiro: e a ameaca maior, e so a Patrulha sabe onde ele esta -- (o pedido 206)
		// o que esta num planeta agora; o sumido nao tem onde ser cacado.
		if (_soltos.Find(s => !s.Sumido) is { } ameaca)
		{
			PorAMissaoDoVilao(m, ameaca);
		}
		else if (procurado != null)
		{
			m.Tipo = MissaoProcurado;
			m.Alvo = procurado.Assinatura;
			m.NomeDoAlvo = procurado.NomeVisto;   // (2026-12-24, o pedido 484) ate o fim da missao: ao vivo, ele contava em que corpo o procurado entrou
			m.PorZona(procurado.Zone);
		}
		else if (PlanetaDoForagido(pl.Zone) is { } z)
		{
			m.Tipo = MissaoForagido;
			m.PorZona(z);
		}
		else
		{
			Avisar(pl, "PATRULHA GALÁCTICA: nenhuma missão agora. A galáxia está calma.");
			return;
		}
		f.Missao = m;
		SalvarAPatrulha();
		Avisar(pl, TextoDaMissao(m));
		MandarAMissao(pl);
		GD.Print($"[patrulha] missao pra {pl.Name}: tipo {m.Tipo} em {m.ZonaNome}{(m.Alvo.Length > 0 ? $" ({m.NomeDoAlvo}){DeQuemFala(m.NomeDoAlvo)}" : "")}");
	}

	/// <summary>A Patrulha sabe onde este procurado esta agora? A cacada de agora, ou o planeta dele na memoria dela (avistado ou denunciado).</summary>
	private bool LocalizadoPelaPatrulha(ServerPlayer o) =>
		_cacadas.ContainsKey(o.Id) || FichaOuNulo(o)?.Avistado.Contains(ChaveDoAvistamento(o.Zone)) == true;

	/// <summary>
	/// O planeta do foragido NPC: um com povo (o mesmo crivo do vilao avulso), vivo, fora daquele em que o membro esta. Nulo = nenhum.
	///
	/// (2026-12-08, o pedido 313e) OU, POR COINCIDENCIA, O DE OUTRO JOGADOR. O dono: *"Quando me referi a coincidendia do fugitivo da
	/// patrulha e quando tem missao de ir atras de um fugitivo o jogo sem querer colocar ele em um planeta q ja tem jogador"*. Com a chance
	/// <see cref="ChanceDaCoincidenciaDoForagido"/> o planeta sai, por igual, da lista dos planetas onde ha outro jogador vivo agora
	/// (<see cref="PlanetasComJogador"/>) -- com ou sem povo, com ou sem civilizacao: o mundo do jogador isolado tambem. Sem ninguem na
	/// lista o dado nem e lido, e fora da chance vale o sorteio de sempre, sem mudar nada.
	/// </summary>
	private ZoneKey? PlanetaDoForagido(ZoneKey fora)
	{
		if (PlanetasComJogador(fora) is { Count: > 0 } comGente && (SorteioDaCoincidenciaDeTeste ?? _rng.NextDouble()) < ChanceDaCoincidenciaDoForagido)
			return comGente[Math.Clamp(SorteioDaMissaoDeTeste ?? _rng.Next(comGente.Count), 0, comGente.Count - 1)];
		var candidatos = new List<ZoneKey>();
		foreach (PlanetaNoEspaco p in Espaco.PreFeitos())
		{
			ZoneKey z = Espaco.ZonaDe(p);
			if (!z.Equals(fora) && RecebeVilao(z) && !candidatos.Contains(z)) candidatos.Add(z);
		}
		if (candidatos.Count == 0) return null;
		return candidatos[SorteioDaMissaoDeTeste ?? _rng.Next(candidatos.Count)];
	}

	/// <summary>A MOEDA DA BANCADA: o indice fixo do planeta do foragido (na lista de sempre e, desde o pedido 313e, na da coincidencia). Nulo em jogo.</summary>
	internal int? SorteioDaMissaoDeTeste;

	/// <summary>
	/// (2026-12-08, o pedido 313e) A CHANCE DA COINCIDENCIA, por missao de foragido -- o dado so e lido quando ha outro jogador vivo num
	/// planeta em que o foragido pode nascer. O dono, no pedido 313: *"oq pode acontecer no maximo e coincidentemente um fugitivo da patrulha
	/// galatica ir pro mesmo planeta q vc ta isolado, mas n seria algo comum"*. "Nao seria algo comum" = 10%: ESCOLHA MINHA, a confirmar.
	/// </summary>
	internal const double ChanceDaCoincidenciaDoForagido = 0.10;

	/// <summary>(2026-12-08, o pedido 313e) A MOEDA DA BANCADA: o dado fixo da coincidencia (0 = sempre, 1 = nunca). Nulo em jogo.</summary>
	internal double? SorteioDaCoincidenciaDeTeste;

	/// <summary>
	/// (2026-12-08, o pedido 313e) OS PLANETAS ONDE HA OUTRO JOGADOR VIVO AGORA -- a lista da coincidencia. So jogador (`Jogadores`, o funil
	/// `EhJogador`: o NPC e o corpo sem ninguem na tela nao contam), vivo, num planeta da carta (`Espaco.EhPlaneta`: pre-feito ou gerado, com
	/// ou sem povo; nao o espaco, interior, Mirante, Sala do Tempo, Outro Mundo nem a prisao) vivo, em que o foragido pode nascer (o mapa e o
	/// habitat com vaga, <see cref="ChaoDeVilao"/>), e nao o do membro. UM POR PLANETA: dois jogadores no mesmo planeta nao o fazem sair duas
	/// vezes -- o sorteio e por planeta. O morto nao conta: a coincidencia e com jogador VIVO (num planeta so de mortos o foragido nasceria do
	/// mesmo jeito, a distancia do membro que chega -- e escolha, nao limite).
	/// </summary>
	private List<ZoneKey> PlanetasComJogador(ZoneKey fora)
	{
		var comGente = new List<ZoneKey>();
		foreach (ServerPlayer p in Jogadores)
		{
			if (p.Ficha.dead || p.Zone.Equals(fora) || comGente.Contains(p.Zone)) continue;
			if (Espaco.EhPlaneta(p.Zone) && !ZonaMorta(p.Zone) && ChaoDeVilao(p.Zone) != null) comGente.Add(p.Zone);
		}
		return comGente;
	}

	/// <summary>A frase da missao (o verbo, o aviso da missao nova e o botao do Nav dizem a mesma).</summary>
	internal string TextoDaMissao(MissaoDaPatrulha m)
	{

		string onde = NomeDoPlaneta(m.ZonaNome);
		long falta = Math.Max(0, m.Ate - NowMs());
		string prazo = $"{falta / 60_000} min";
		if (m.Tipo == MissaoVilao)
			return $"MISSÃO DA PATRULHA: {m.NomeDoAlvo} invade {onde}. Vá até lá e derrote-o -- a Patrulha paga "
				   + $"{PatrulhaGalactica.ZeniDaMissaoDeVilao.ToString("N0", Pt)} zeni (prazo: {prazo}).";
		return m.Tipo == MissaoProcurado
			? $"MISSÃO DA PATRULHA: {m.NomeDoAlvo} é procurado e foi localizado em {onde}. Derrote-o e entregue-o à Patrulha (prazo: {prazo})."
			: $"MISSÃO DA PATRULHA: um foragido procurado pela Patrulha se esconde em {onde}. Vá até lá e derrote-o (prazo: {prazo}).";
	}



	/// <summary>`patrulha_missao` -- a missao de agora (sem missao, pega uma).</summary>
	private void VerAMissao(ServerPlayer pl)
	{
		if (FichaOuNulo(pl) is not { Membro: true } f) { Avisar(pl, "só quem é da Patrulha Galáctica recebe missões dela."); return; }
		if (f.Missao is { } m) { Avisar(pl, TextoDaMissao(m)); MandarAMissao(pl); return; }
		DarMissao(pl, f);
	}

	/// <summary>
	/// O SEGUNDO DO CARGO (de dentro do `TickDaPatrulha`): o membro que virou procurado ou perdeu o karma e expulso; a missao que venceu ou
	/// perdeu o alvo cai (e vem outra); o foragido nasce quando o membro pisa no planeta dele; e o `S2C.MissaoDaPatrulha` sai pra quem mudou.
	/// </summary>
	private void TickDoCargo(long agora)
	{
		foreach (ServerPlayer pl in _players.Values.ToList())
		{
			if ((pl.Peer == null && !PatrulhaVeCorpoSemTelaDeTeste) || !EhPessoa(pl) || FichaOuNulo(pl) is not { Membro: true } f) continue;

			if (NivelDeProcurado(pl) > 0) { DeixarOCargo(pl, f, "PATRULHA GALÁCTICA: um procurado não veste o uniforme da Patrulha -- você foi EXPULSO."); continue; }
			if (pl.Karma <= 0) { DeixarOCargo(pl, f, "PATRULHA GALÁCTICA: o seu karma sujou -- você foi EXPULSO da Patrulha."); continue; }

			if (f.Missao is not { } m) { MandarAMissao(pl); continue; }
			// (o pedido 206) a do vilao pos-saga nao vence pelo relogio: ela acaba quando ele sai do planeta (`MissaoAoSumirOSolto`) -- e a luta
			// que segura o prazo dele seguraria a missao de quem esta lutando.
			if (m.Tipo != MissaoVilao && agora >= m.Ate)
			{
				Avisar(pl, "PATRULHA GALÁCTICA: o prazo da missão acabou.");
				f.Missao = null;
				DarMissao(pl, f);
				continue;
			}
			if (m.Tipo == MissaoProcurado)
			{
				ServerPlayer? alvo = _players.Values.FirstOrDefault(o => o.Assinatura == m.Alvo && EhPessoa(o));
				if (alvo == null || (alvo.Peer == null && !PatrulhaVeCorpoSemTelaDeTeste) || NivelDeProcurado(alvo) == 0 || PresoNaPatrulha(alvo))
				{
					Avisar(pl, $"PATRULHA GALÁCTICA: a missão atrás de {m.NomeDoAlvo} acabou -- ele não está mais ao alcance da Patrulha.");
					f.Missao = null;
					DarMissao(pl, f);
					continue;
				}
				// ele mudou de planeta e a Patrulha sabe onde (a cacada, ou a memoria): a missao segue
				if (!alvo.Zone.Equals(m.Zona) && LocalizadoPelaPatrulha(alvo))
				{
					m.PorZona(alvo.Zone);
					SalvarAPatrulha();
					Avisar(pl, TextoDaMissao(m));
				}
			}
			else if (m.Tipo == MissaoVilao)
			{
				// o vilao que saiu do jogo por outra porta (derrotado por quem nao e da Patrulha ja cai no `MissaoAoDerrotarSolto`), ou que sumiu
				// enquanto este membro estava fora (o pedido 206: quem estava online ja leu o `MissaoAoSumirOSolto`)
				VilaoSolto? atras = _soltos.Find(x => x.Elo == m.Alvo);
				if (atras is null or { Sumido: true })
				{
					Avisar(pl, atras == null ? $"PATRULHA GALÁCTICA: a ameaça de {m.NomeDoAlvo} acabou -- a sua missão contra ele também."
						: TextoDoRastroPerdido(atras));
					f.Missao = null;
					DarMissao(pl, f);
					continue;
				}
			}
			else if (m.Tipo == MissaoForagido && pl.Zone.Equals(m.Zona) && (m.Npc == 0 || !_players.ContainsKey(m.Npc)))
			{
				// O FORAGIDO NASCE QUANDO O MEMBRO CHEGA -- o vilao avulso, pela porta dele (o aviso e o premio sao os dele)
				if (NascerVilao(m.Zona, agora) is { } foragido)
				{
					m.Npc = foragido.Id;
					Avisar(pl, $"PATRULHA GALÁCTICA: o foragido {foragido.Name} está aqui -- {RumoDe(pl.Pos, foragido.Pos)}. Derrote-o.");
				}
			}
			MandarAMissao(pl);
		}
	}

	/// <summary>O FORAGIDO DERROTADO PELO MEMBRO (o funil, de dentro do `PatrulhaAoDerrotar`): a missao cumprida.</summary>
	private void MissaoAoDerrotar(ServerPlayer vitima, ServerPlayer algoz)
	{
		if (FichaOuNulo(algoz) is not { Membro: true, Missao: { Tipo: MissaoForagido } m } f || m.Npc != vitima.Id) return;
		// (2026-12-09, o pedido 344) SO A PRIMEIRA QUEDA CONTA: o foragido derrotado agora fica no chao enquanto o nocaute dura, e quem o
		// acaba (ou o absorve) depois do nocaute de outro nao cumpre a missao -- como antes, quando ele sumia no tique seguinte ao nocaute.
		if (_viloes.Find(v => v.Npc == vitima.Id) is { } e && e.PrimeiroAlgoz != algoz.Id) return;
		CumprirAMissao(algoz, f, $"derrotou o foragido {vitima.Name} em {NomeDoPlaneta(m.ZonaNome)}");
	}

	/// <summary>O PROCURADO ENTREGUE PELO MEMBRO (de dentro do `Prender`): a missao dele cumprida, e a dos outros membros atras do mesmo, cancelada.</summary>
	private void MissaoAoPrender(ServerPlayer preso, ServerPlayer? entregador, string nome)
	{
		foreach (ServerPlayer o in _players.Values.ToList())
		{
			if (FichaOuNulo(o) is not { Membro: true, Missao: { Tipo: MissaoProcurado } m } f || m.Alvo != preso.Assinatura) continue;
			if (o == entregador) CumprirAMissao(o, f, $"entregou {nome} à Patrulha");
			else
			{
				Avisar(o, $"PATRULHA GALÁCTICA: {m.NomeDoAlvo} foi preso -- a sua missão atrás dele acabou.");
				f.Missao = null;
				DarMissao(o, f);
			}
		}
	}

	private void CumprirAMissao(ServerPlayer pl, FichaDaPatrulha f, string oQue, double? quanto = null, string chave = "")
	{
		f.Missao = null;
		SalvarAPatrulha();
		double zeni = quanto ?? PatrulhaGalactica.ZeniDaMissao;
		pl.Ficha.Zeni += zeni;
		MandarCarteira(pl);
		Persistir(pl);
		SomarKarma(pl, PatrulhaGalactica.KarmaDaMissao, "você serviu à Patrulha Galáctica.");
		Avisar(pl, $"PATRULHA GALÁCTICA: MISSÃO CUMPRIDA -- você {oQue}. A Patrulha te paga {zeni.ToString("N0", Pt)} zeni.");
		Noticiar(TipoDeNoticia.VilaoDerrotado, $"{pl.NomeVisto}, da Patrulha Galáctica, {oQue}.", chave);
		GD.Print($"[patrulha] {pl.Name} cumpriu a missao: {oQue}");
		DarMissao(pl, f);
	}

	// =====================================================================
	// O VILAO POS-SAGA (o pedido 200)
	// =====================================================================
	/// <summary>A missao contra este vilao solto: o planeta que ele invade agora, e o prazo dele la (os dois dias, e um minuto de folga).</summary>
	private static void PorAMissaoDoVilao(MissaoDaPatrulha m, VilaoSolto v)
	{
		m.Tipo = MissaoVilao;
		m.Alvo = v.Elo;
		m.NomeDoAlvo = v.Nome;
		m.PorZona(v.Zona);
		m.Ate = v.SaiEm + 60_000;
		m.Npc = 0;
	}

	/// <summary>
	/// O VILAO POS-SAGA INVADIU UM PLANETA (chamado de `GameServer.ViloesSoltos.cs`, quando ele fica solto e a cada planeta novo): o
	/// dono -- *"deveria aparecer apenas como missao pra player da patrulha e no jornal do dia"*. Todo membro online sem missao, atras de
	/// um foragido, ou ja atras deste vilao recebe (ou atualiza) a missao contra ele, com o planeta no fio do botao da carta. Quem esta
	/// atras de um procurado jogador continua nele.
	/// </summary>
	private void MissaoDeInvasao(VilaoSolto v)
	{
		foreach (ServerPlayer pl in _players.Values.ToList())
		{
			if ((pl.Peer == null && !PatrulhaVeCorpoSemTelaDeTeste) || !EhPessoa(pl) || FichaOuNulo(pl) is not { Membro: true } f) continue;
			if (f.Missao is { Tipo: MissaoProcurado }) continue;
			if (f.Missao is { Tipo: MissaoVilao } atual && atual.Alvo != v.Elo) continue;
			var m = f.Missao is { Tipo: MissaoVilao } dele ? dele : new MissaoDaPatrulha();
			PorAMissaoDoVilao(m, v);
			f.Missao = m;
			Avisar(pl, TextoDaMissao(m));
			MandarAMissao(pl);
		}
		SalvarAPatrulha();
	}

	/// <summary>
	/// O VILAO POS-SAGA DERROTADO (de dentro do `SoltoFoiDerrotado`): a missao de quem o derrotou e cumprida, com o zeni da missao do
	/// vilao -- e a noticia dela, com a chave da derrota, toma o lugar da do `SoltoFoiDerrotado` (uma derrota, uma linha no jornal); a dos
	/// outros membros atras dele acaba, e vem outra.
	/// </summary>
	private void MissaoAoDerrotarSolto(VilaoSolto v, ServerPlayer algoz)
	{
		string onde = NomeDoPlaneta(v.ZonaNome);
		foreach (ServerPlayer o in _players.Values.ToList())
		{
			if (FichaOuNulo(o) is not { Membro: true, Missao: { Tipo: MissaoVilao } m } f || m.Alvo != v.Elo) continue;
			if (o == algoz) CumprirAMissao(o, f, $"derrotou {v.Nome}, que invadia {onde}", PatrulhaGalactica.ZeniDaMissaoDeVilao, ChaveDaDerrotaDoSolto(v));
			else
			{
				Avisar(o, $"PATRULHA GALÁCTICA: {v.Nome} foi derrotado -- a sua missão contra ele acabou.");
				f.Missao = null;
				DarMissao(o, f);
			}
		}
	}

	/// <summary>
	/// (2026-10-31, o pedido 206) O VILAO POS-SAGA SAIU DO PLANETA sem ser vencido (de dentro do `SairDoPlaneta`): a Patrulha perde o rastro
	/// -- a missao de quem estava atras dele acaba, e vem outra. Quando ele atacar de novo, a missao volta (`MissaoDeInvasao`).
	/// </summary>
	private void MissaoAoSumirOSolto(VilaoSolto v)
	{
		foreach (ServerPlayer o in _players.Values.ToList())
		{
			if (FichaOuNulo(o) is not { Membro: true, Missao: { Tipo: MissaoVilao } m } f || m.Alvo != v.Elo) continue;
			Avisar(o, TextoDoRastroPerdido(v));
			f.Missao = null;
			DarMissao(o, f);
		}
		SalvarAPatrulha();
	}

	/// <summary>(o pedido 206) O aviso de quem perde a missao porque o vilao sumiu.</summary>
	private string TextoDoRastroPerdido(VilaoSolto v) =>
		$"PATRULHA GALÁCTICA: {v.Nome} deixou {NomeDoPlaneta(v.ZonaNome)} e a Patrulha perdeu o rastro dele -- quando ele atacar de novo, a missão volta.";

	// =====================================================================
	// O FIO DO BOTAO DO NAV
	// =====================================================================
	/// <summary>
	/// O `S2C.MissaoDaPatrulha`: `bool membro` + (membro) `bool temMissao` + (missao) `string texto` + `bool naCarta` + (na carta) `int sx`,
	/// `int sy`, `byte orbita`, `ulong semente` -- o endereco do planeta na carta, como o da casa do Bills. So sai quando muda.
	/// </summary>
	private void MandarAMissao(ServerPlayer pl)
	{
		if (pl.Peer == null) return;
		FichaDaPatrulha? f = FichaOuNulo(pl);
		bool membro = f is { Membro: true };
		MissaoDaPatrulha? m = membro ? f!.Missao : null;
		(int Sx, int Sy, int K) end = (0, 0, -1);
		ulong semente = 0;
		if (m != null && CorpoDaZona(m.Zona) is { } corpo)
		{
			end = EnderecoDoCorpo(SeedDoUniverso, corpo);
			semente = corpo.Seed;
		}
		string assinatura = $"{membro}|{m?.Tipo}|{m?.ZonaNome}|{m?.ZonaSeed}|{m?.NomeDoAlvo}|{end.K}";
		if (_missaoMandada.TryGetValue(pl.Id, out string? ja) && ja == assinatura) return;
		_missaoMandada[pl.Id] = assinatura;

		var w = Protocol.Begin(Protocol.S2C.MissaoDaPatrulha);
		w.Put(membro);
		if (membro)
		{
			w.Put(m != null);
			if (m != null)
			{
				w.Put(TextoDaMissao(m));
				w.Put(end.K >= 0);
				if (end.K >= 0)
				{
					w.Put(end.Sx);
					w.Put(end.Sy);
					w.Put((byte)end.K);
					w.Put(semente);
				}
			}
		}
		EscutaDaMissao?.Add((pl.Id, w.CopyData()));
		pl.Peer.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	// =====================================================================
	// A PATRULHA NA ABA CARGOS (2026-12-05, o pedido 290)
	// =====================================================================
	// O dono: *"entrar na patrulha etc, deveria aparecer na aba de ranks pra entrar e os jogadores q sao desse rank, ser membro da patrulha
	// galatica conta como um rank, mas n tem q luta com nenhum espirito pra entrar."* A Patrulha NAO entra em `Cargos.Todos`: trono tem vaga,
	// Espirito, prova e kit, e ela nao tem nenhum dos quatro. Ela vai no FIM do `S2C.Cargos` (depois dos tronos, que ficam byte a byte como
	// antes) -- o pacote ja sai no login, no pedido da aba e na troca de trono, e o cliente le o rabo so se sobrarem bytes (servidor velho).
	// O botao do cartao manda o verbo que ja existe (`patrulha_entrar`): o requisito continua o `PorQueNaoEntra`, sem Espirito nenhum.

	/// <summary>
	/// DEFEITO INJETADO (`--cargopgteste` K10, `--diagrankpg`): o `S2C.Cargos` sai sem o rabo da Patrulha (o pacote de antes do pedido 290).
	/// Lido pela linha do `MandarCargos`. Falso em jogo, sempre.
	/// </summary>
	internal static bool PatrulhaForaDoPacoteDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (`--cargopgteste` K10, `--diagrankpg`): entrar/sair nao empurra a lista nova pra aba de ninguem. Lido pelo
	/// <see cref="AvisarAsAbasDaPatrulha"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool PatrulhaNaoAvisaAAbaDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (`--cargopgteste` K10j): o `MandarCargos` monta o pacote (e a lista da Patrulha) ate pro corpo sem conexao, como ate
	/// 2026-12-06. Lido pela primeira linha do `MandarCargos`. Falso em jogo, sempre.
	/// </summary>
	internal static bool CargosPraCorpoSemConexaoDeTeste;

	/// <summary>Quantas vezes a lista de membros foi montada (<see cref="NomesDosMembros"/>). SO PRA BANCADA: a K10j cobra zero pro corpo sem conexao.</summary>
	internal static int ListasDaPatrulhaMontadasDeTeste;

	/// <summary>
	/// O RABO DA PATRULHA no `S2C.Cargos`: `bool` sou membro, `string` o que me falta pra entrar ("" = entro; ate
	/// `PatrulhaGalactica.FaltaNoFio`), `byte` quantos nomes vem (ate `PatrulhaGalactica.MembrosNaAba`), os nomes (cada um pelo
	/// `Protocol.NomeNoFio`) e `ushort` o total de membros. Quem le e o `GameClient.LerAPatrulhaDaAba`, com os mesmos tetos.
	/// </summary>
	internal void EscreverAPatrulhaNaAba(NetDataWriter w, ServerPlayer pl)
	{
		bool membro = MembroDaPatrulha(pl);
		string falta = membro ? "" : PorQueNaoEntra(pl);
		w.Put(membro);
		w.Put(falta.Length <= PatrulhaGalactica.FaltaNoFio ? falta : falta[..PatrulhaGalactica.FaltaNoFio]);
		List<string> nomes = NomesDosMembros();
		int mandados = Math.Min(nomes.Count, PatrulhaGalactica.MembrosNaAba);
		w.Put((byte)mandados);
		for (int i = 0; i < mandados; i++) w.Put(Protocol.NomeNoFio(nomes[i]));
		w.Put((ushort)Math.Min(nomes.Count, ushort.MaxValue));
	}

	/// <summary>
	/// OS MEMBROS GRAVADOS, em ordem alfabetica: TODOS os da ficha da Patrulha (`patrulha.json`), e nao so quem esta no jogo -- como o cartao
	/// de um trono, que mostra o dono offline pelo nome que ele tinha ao sentar. O nome e o do corpo no jogo (o de agora) e, fora dele, o da
	/// ficha (`FichaDaPatrulha.Nome`, escrito a cada `FichaDe`).
	/// </summary>
	private List<string> NomesDosMembros()
	{
		ListasDaPatrulhaMontadasDeTeste++;
		GarantirAPatrulha();
		var vivos = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (ServerPlayer p in _players.Values)
			if (p.Peer != null && p.Assinatura.Length > 0) vivos.TryAdd(p.Assinatura, p.Name);
		return [.. _patrulha.Values.Where(f => f.Membro)
			.Select(f => vivos.TryGetValue(f.Assinatura, out string? vivo) ? vivo : f.Nome)
			.Where(n => n.Length > 0)
			.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ThenBy(n => n, StringComparer.Ordinal)];
	}

	/// <summary>
	/// A LISTA MUDOU (alguem entrou, saiu ou foi expulso): o `S2C.Cargos` novo vai pra todo mundo no jogo, como o `AnunciarCargo` faz na troca
	/// de trono -- o cliente so PEDE a lista com a aba vazia, entao quem esta com a aba aberta leria a lista velha ate relogar.
	/// </summary>
	private void AvisarAsAbasDaPatrulha()
	{
		if (PatrulhaNaoAvisaAAbaDeTeste) return;
		foreach (ServerPlayer o in _players.Values)
			if (o.Peer != null) MandarCargos(o);
	}
}
