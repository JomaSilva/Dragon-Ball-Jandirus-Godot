using System.Text.Json;
using Godot;
using Jandirus.Core.Ai;
using Jandirus.Core.Combat;
using Jandirus.Core.Forms;
using Jandirus.Core.Items;
using Jandirus.Core.Npc;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;

namespace Jandirus.Server;

/// <summary>
/// BILLS E WHIS NO MUNDO -- a visita a Terra, a casa deles, quem existe e quem fala (dono, 2026-10-11).
///
/// Os numeros, a escolha do planeta e as falas moram em <see cref="BillsEWhis"/> (Core). Aqui mora o que e do
/// servidor: o estado que vai pro disco, os dois corpos, o calendario, a luta na Terra e os dois pacotes. As lutas
/// 1 contra 1 da casa (treino e desafio pelo titulo) estao em `GameServer.BillsTreino.cs`.
///
/// ============================ OS CORPOS SAO DEDUZIDOS, E NAO GUARDADOS ============================
/// O disco guarda so a FASE da historia (`visita-de-bills.json`). Onde cada um deveria estar e funcao de tres
/// perguntas feitas de segundo em segundo (<see cref="GarantirOsDivinos"/>):
///
///   * o cargo DELE esta vago? (<see cref="BillsEWhis.Existe"/> -- o Bills pelo trono do Deus da Destruicao, o
///     Whis pelo do Anjo; cada um sozinho)
///   * em que fase a historia esta? (na Terra, em casa, ou em lugar nenhum)
///   * o lugar existe agora? (a Terra de pe; o mundo da casa gerado)
///
/// Corpo que deveria estar e nao esta NASCE; corpo que nao deveria estar SAI. E isso que faz o reinicio, a parada
/// do servidor no mesmo processo e a limpeza total darem no mesmo: os tres somem com os corpos, e o tique seguinte
/// os poe de volta onde a fase manda -- nao ha "retomar" pra ninguem esquecer de chamar.
/// ==================================================================================================
///
/// ============================ PARADOS, ELES SAO ESTATUA ============================
/// Corpo sem `Cerebro` nao e dirigido por ninguem (`TickDosCorposSemDono`), entao parado e literal: sem mente,
/// sem rotina e sem passeio. E INTOCAVEL pelo gancho que a cinematica de transformacao ja usa
/// (`CombatState.EmCinematica`, lido pelos dezoito leitores de `Intocavel`): golpe, raio, agarrao e dano em area
/// nao os alcancam. A unica hora em que da pra bater no Bills sem pedir e a visita a Terra -- e pra isso que ele
/// foi.
/// ====================================================================================
///
/// ============================ O KIT E DA LUTA, E O WHIS ASSISTE DE LONGE (2026-10-11) ============================
/// O dono, respondendo as perguntas da primeira entrega: *"faca o bills usar o kit completo na primeira luta (15%
/// do poder total) menos o fury"* e *"o whis so segue o bills fora de combate, ao comecar uma luta o whis fica
/// vendo de longe e comentando sobre comidas, e ele e intocavel nesses casos"*.
///
///   * O BILLS carrega o kit do Deus da Destruicao (`GameServer.KitDoDeus.cs`) enquanto LUTA: acordado na Terra
///     (sem a Fury) e no desafio (com ela). Quem decide cada habilidade e o cerebro de todo NPC
///     (`Core/Ai/Cerebro.Kit.cs`); aqui se arma e se desarma o kit, e se decide o que e da historia -- quem cai no
///     ponto do Hakai continua sendo presa (<see cref="CondenadoNaTerra"/>).
///   * O WHIS, fora da aula dele, e levado por este tique (<see cref="GuiarOWhis"/>): ao lado do Bills fora de
///     luta, num mirante durante ela.
/// ==================================================================================================================
/// </summary>
public partial class GameServer
{
	// =====================================================================
	// 0. O ESTADO
	// =====================================================================

	/// <summary>
	/// O arquivo da visita, ao lado dos outros arquivos de mundo. COM HIFEN de proposito: o nome de arquivo de uma
	/// conta nunca tem hifen (`AccountStore.Arquivo` troca tudo que nao e letra ou numero por `_`), entao conta
	/// nenhuma -- nem uma "bills" que ja exista -- alcanca este nome.
	/// </summary>
	internal const string NomeDoArquivoDaVisita = "visita-de-bills.json";

	private string CaminhoDaVisita => System.IO.Path.Combine(_store?.Pasta ?? ".", NomeDoArquivoDaVisita);

	private EstadoDaVisita _visita = new();

	/// <summary>O planeta que ele visita (o nome da zona no manifesto dos mapas).</summary>
	private static readonly ZoneKey TerraDaVisita = ZoneKey.Premade("Earth");

	/// <summary>Como um dos dois esta no mundo agora.</summary>
	private enum ModoDivino : byte
	{
		/// <summary>Estatua intocavel, com o menu da tecla E quando esta em casa.</summary>
		Parado = 0,

		/// <summary>O Bills na Terra, dormindo: estatua, mas da pra bater -- e o convite.</summary>
		Cochilando,

		/// <summary>O Bills na Terra, acordado por quem bateu nele.</summary>
		Lutando,

		/// <summary>Falando um roteiro (a derrota, a coroacao): parado e intocavel ate a ultima linha.</summary>
		EmCena,

		/// <summary>Numa luta 1 contra 1 da casa. Ver `GameServer.BillsTreino.cs`.</summary>
		NaSessao,

		/// <summary>O Bills na Terra, desistindo da briga: anda de volta pro cochilo, sem mente (quem o leva e o tique) -- e da pra bater.</summary>
		Voltando,
	}

	/// <summary>Um dos dois: quem e, o corpo dele no mundo (se houver) e onde fica o posto dele.</summary>
	private sealed class CorpoDivino(QuemFala quem, string molde, string cargo)
	{
		public readonly QuemFala Quem = quem;
		public readonly string Molde = molde, Cargo = cargo;

		public ServerPlayer? Corpo;
		public ModoDivino Modo;
		public ZoneKey Zona;
		public Vec2 Posto;
		public SessaoDivina? Sessao;

		/// <summary>Quando ele pode falar sozinho de novo com a visita (relogio do sistema, em segundos).</summary>
		public double ProximaRecepcao;

		/// <summary>A caminhada dele (<see cref="AndarODivino"/>): pra onde vai, o mais perto que ja chegou e ha quanto tempo nao chega mais perto.</summary>
		public Vec2 IndoPara;
		public float MaisPerto = float.MaxValue;
		public double EmpacadoHa;
	}

	private readonly CorpoDivino _bills = new(QuemFala.Bills, BillsEWhis.MoldeDoBills, BillsEWhis.CargoDoBills);
	private readonly CorpoDivino _whis = new(QuemFala.Whis, BillsEWhis.MoldeDoWhis, BillsEWhis.CargoDoWhis);

	/// <summary>
	/// O RELOGIO DESTE SISTEMA, em segundos: o `dt` acumulado do tique. E o de todos os prazos daqui (roteiros,
	/// treino, cochilo) -- e nao o de parede, pelo mesmo motivo do passeio do habitante: o de parede nao e
	/// controlavel por bancada nenhuma.
	/// </summary>
	private double _relogioDivino;

	private int _tiquesDivinos;

	/// <summary>Um roteiro falado esta no ar: ninguem nasce, sai ou troca de lugar no meio da fala.</summary>
	private bool _cenaDivina;

	/// <summary>As linhas e os gestos agendados, em ordem de hora (relogio do sistema).</summary>
	private readonly List<(double Em, Action Fazer)> _roteiroDivino = [];

	/// <summary>Quem bateu no Bills na Terra e ainda nao foi derrubado por ele.</summary>
	private readonly HashSet<int> _desafiantesNaTerra = [];

	/// <summary>Quem estava na briga da Terra e CAIU, enquanto estiver no chao: e entre eles que o Hakai escolhe (<see cref="CondenadoNaTerra"/>).</summary>
	private readonly HashSet<int> _caidosNaTerra = [];

	private double _semPresaNaTerra, _proximaFalaDeDerrubar;

	/// <summary>(2026-10-25) A briga da Terra: o maior expresso que alguem dela mostrou, ha quanto tempo ela dura, e a fase dele. Ver `AcompanharNaTerra`.</summary>
	private double _picoNaTerra, _brigaNaTerra;

	/// <inheritdoc cref="_picoNaTerra"/>
	private BillsEWhis.FaseNaTerra _faseNaTerra;

	/// <summary>O que cada jogador ja recebeu no `S2C.CasaDeBills` (a semente da casa; 0 = "nao revelada").</summary>
	private readonly Dictionary<int, (ServerPlayer Quem, ulong Casa)> _casaVistaPor = [];

	/// <summary>A casa que o mundo conhece -- pra anunciar quando ela mudar de lugar.</summary>
	private ulong _casaAnunciada;

	/// <summary>O que cada jogador ja recebeu no `S2C.DivinoPerto`.</summary>
	private readonly Dictionary<int, (ServerPlayer Quem, int Corpo, string Tipo)> _divinoApontado = [];

	/// <summary>O que o sistema anunciou e mandou -- ligado so pela bancada (`--billsteste`).</summary>
	internal static List<(int Para, byte[] Fio)>? EscutaDeBills;

	/// <summary>`--billsdias N`: a manivela do dono pra nao esperar o mes inteiro (0 = pousa assim que Boo cair).</summary>
	private static readonly int DiasDeEsperaPelaFlag = LerOsDiasDaFlag();

	private static int LerOsDiasDaFlag()
	{
		string[] args = OS.GetCmdlineArgs();
		int i = Array.IndexOf(args, "--billsdias");
		return i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int n) && n >= 0 ? n : -1;
	}

	// =====================================================================
	// 1. O DISCO
	// =====================================================================

	/// <summary>
	/// LE A VISITA DO DISCO. Sem arquivo e a historia adormecida -- e ele NAO grava nada aqui: o primeiro boot e o
	/// boot depois de uma limpeza total tem de deixar a pasta igual, e o arquivo so nasce quando a fase muda.
	/// </summary>
	private void CarregarBills()
	{
		ZerarBills();
		if (DiasDeEsperaPelaFlag >= 0)
		{
			BillsEWhis.EsperaDeTeste = DiasDeEsperaPelaFlag;
			GD.Print($"[server] BANCADA: o Bills pousa {DiasDeEsperaPelaFlag} dia(s) in-game depois de Boo cair (--billsdias)");
		}

		try
		{
			if (System.IO.File.Exists(CaminhoDaVisita))
				_visita = JsonSerializer.Deserialize<EstadoDaVisita>(
					System.IO.File.ReadAllText(CaminhoDaVisita),
					new JsonSerializerOptions { IncludeFields = true }) ?? new EstadoDaVisita();
		}
		catch (Exception e) { GD.PushWarning($"[server] {NomeDoArquivoDaVisita} ilegivel: {e.Message}"); }

		GD.Print($"[server] Bills e Whis: a historia esta em '{_visita.Fase}'"
			   + (_visita.Fase == FaseDaVisita.ACaminho ? $" (pousa no dia {_visita.DiaDaChegada}; hoje e {DiaDoMundo})" : ""));
	}

	private void SalvarBills()
	{
		// O PORTAO DA LIMPEZA: no meio dela nada grava (ela apaga a pasta por ultimo, e um arquivo escrito aqui
		// sobraria como "mundo velho").
		if (_store == null || _limpezaEmCurso) return;
		try
		{
			string tmp = CaminhoDaVisita + ".tmp";
			System.IO.File.WriteAllText(tmp, JsonSerializer.Serialize(_visita,
				new JsonSerializerOptions { IncludeFields = true, WriteIndented = true }));
			System.IO.File.Move(tmp, CaminhoDaVisita, overwrite: true);
		}
		catch (Exception e) { GD.PushWarning($"[server] nao deu pra salvar {NomeDoArquivoDaVisita}: {e.Message}"); }
	}

	/// <summary>
	/// A LIMPEZA TOTAL: a historia volta a dormir e tudo o que e de sessao e esquecido. SO MEMORIA -- quem apaga o
	/// arquivo e a limpeza (a pasta inteira), e um zerador que gravasse poria arquivo num mundo recem-nascido.
	/// Os corpos nao sao tirados daqui: a limpeza ja esvaziou o mundo, e o tique os da por perdidos.
	/// </summary>
	private void ZerarBills()
	{
		// QUEM AINDA ESTIVER NO MUNDO SAI DELE (so memoria: `RemoverNpc` nao grava nada). A limpeza normalmente ja
		// esvaziou o mundo antes de chegar aqui; a recarga do disco das bancadas, nao.
		foreach (CorpoDivino c in (CorpoDivino[])[_bills, _whis])
		{
			SoltarOParceiro(c);
			if (c.Corpo is { } npc && _players.TryGetValue(npc.Id, out ServerPlayer? vivo) && ReferenceEquals(vivo, npc))
				RemoverNpc(npc);
			c.Corpo = null;
			c.Modo = ModoDivino.Parado;
		}

		_visita = new EstadoDaVisita();
		EsquecerACenaDivina();
		_desafiosPerdidos.Clear();
		_casaAnunciada = 0;
		_casaVistaPor.Clear();
		_divinoApontado.Clear();
		_postos = null;
		_cientesDoRumo.Clear();
	}

	/// <summary>Larga o que e de CENA: o roteiro no ar e a briga da Terra. Nao toca em corpo, em fase nem em disco.</summary>
	private void EsquecerACenaDivina()
	{
		_roteiroDivino.Clear();
		_cenaDivina = false;
		_desafiantesNaTerra.Clear();
		_caidosNaTerra.Clear();
		_semPresaNaTerra = 0;
		ZerarABrigaNaTerra();
		_whisAssiste = false;
		_ladoDoBills = null;
		_sacolaDePalpites.Clear();
		_ultimoPalpite = -1;
	}

	/// <summary>
	/// O CORPO QUE EU ANOTEI AINDA E O DO MUNDO? A limpeza total e a parada do servidor esvaziam `_players` por
	/// fora, e id de corpo se reusa -- por isso a pergunta e pelo OBJETO, e nao pelo numero. Devolve `true` quando
	/// ele tinha sumido (e ja foi esquecido).
	/// </summary>
	private bool DarPorPerdido(CorpoDivino c)
	{
		if (c.Corpo is not { } npc) return false;
		if (_players.TryGetValue(npc.Id, out ServerPlayer? vivo) && ReferenceEquals(vivo, npc)) return false;

		GD.Print($"[server] {c.Molde}: o corpo saiu do mundo por fora -- ele renasce onde a fase mandar");
		SoltarOParceiro(c);
		c.Corpo = null;
		c.Modo = ModoDivino.Parado;
		return true;
	}

	// =====================================================================
	// 2. O TIQUE
	// =====================================================================

	/// <summary>
	/// O TIQUE DE BILLS E WHIS -- no tique cheio (30 Hz), logo depois dos relogios do corpo. A parte lenta (o
	/// calendario, quem existe, a casa no fio) anda de segundo em segundo; a parte rapida e so das lutas, e num
	/// servidor sem luta nenhuma ela e duas comparacoes de campo.
	///
	/// DEPOIS do `TickDosRelogiosDoCorpo` de proposito: e la que a precisao do Instinto drena, e e aqui que a do
	/// Whis volta ao cheio -- o golpe seguinte ja o encontra a 100%.
	/// </summary>
	private void TickDeBills(double dt)
	{
		if (BillsDeTeste) DispararABancadaDoBills();   // a bancada `--billsteste` (so com a flag) -- ver `GameServer.BillsTeste.cs`

		// UM ERRO AQUI NAO PODE MATAR O TIQUE DO SERVIDOR -- nem calar: e a mesma licao da cadeia de sagas.
		try
		{
			_relogioDivino += dt;
			_tiquesDivinos++;

			if (_tiquesDivinos % TicksPorSegundo == 0)
			{
				PassoDaVisitaDeBills();
				GarantirOsDivinos();
				ContarACasaAQuemFalta();
				ReceberAsVisitas();
				DizerORumoAQuemChega();
			}

			TocarORoteiroDivino();
			GuiarOBillsNaTerra(dt);
			GuiarAsSessoesDivinas(dt);
			GuiarOWhis(dt);

			if (_tiquesDivinos % TicksEntreFatos == 0) ApontarODivinoPerto();
		}
		catch (Exception e) { GD.PushError($"[server] o tique de Bills e Whis quebrou: {e}"); }
	}

	// =====================================================================
	// 3. A LINHA DO TEMPO
	// =====================================================================

	/// <summary>NINGUEM carrega este cargo -- nenhuma vaga ocupada (2026-10-16: o Kaioshin tem cinco, `RankDef.Vagas`).</summary>
	private bool TronoVago(string cargo) =>
		Jandirus.Core.Ranks.Cargos.Get(cargo) is { } r ? DonosDe(r).Count == 0 : !_tronos.TryGetValue(cargo, out string? dono) || dono.Length == 0;

	private bool BillsExiste => BillsEWhis.Existe(TronoVago(BillsEWhis.CargoDoBills));
	private bool WhisExiste => BillsEWhis.Existe(TronoVago(BillsEWhis.CargoDoWhis));

	private bool TerraDePe => _catalogo?.Get(TerraDaVisita) != null && !ZonaMorta(TerraDaVisita);

	/// <summary>
	/// O CALENDARIO: a saga de Boo vencida acorda o Bills, e um mes in-game depois ele pousa. A conta e do Core
	/// (<see cref="BillsEWhis.Passo"/>); aqui se le o mundo, se grava e se anuncia.
	/// </summary>
	private void PassoDaVisitaDeBills()
	{
		bool booVencido = _sagas.Do(BillsEWhis.SagaQueOAcorda) is { Fase: FaseDaSaga.Vencida };

		switch (BillsEWhis.Passo(_visita, booVencido, DiaDoMundo, TerraDePe))
		{
			case PassoDaVisita.Despertou:
				SalvarBills();
				AnunciarNoMundo(BillsEWhis.AvisoDoDespertar);
				GD.Print($"[server] BILLS: Boo caiu -- ele pousa na Terra no dia {_visita.DiaDaChegada} (hoje e {DiaDoMundo})");
				break;

			case PassoDaVisita.Pousou:
				SalvarBills();
				PousarNaTerra();
				break;
		}

		// A VISITA SEM O BILLS NAO TEM COMO ACABAR: so um admin tira o titulo dele das maos (o trono esta vago
		// enquanto ele existe), e ai nao ha quem derrubar. Ela acaba aqui, sem luta, e a casa fica aberta.
		if (_visita.Fase == FaseDaVisita.NaTerra && !BillsExiste && !_cenaDivina) EncerrarAVisitaSemLuta();
	}

	/// <summary>O dia em que ele chega: os dois nascem na Terra e o mundo fica sabendo.</summary>
	private void PousarNaTerra()
	{
		GarantirOsDivinos();

		// SEM O BILLS NAO HA CHEGADA PRA ANUNCIAR: o titulo dele ganhou dono antes da visita (so um admin consegue,
		// porque sem ele no mundo nao ha quem desafiar). Quem fecha a historia e o `EncerrarAVisitaSemLuta`, no mesmo
		// passo do calendario -- e o Whis, se existir, conta onde fica a casa.
		if (_bills.Corpo is not { } b)
		{
			GD.Print($"[server] BILLS: o dia da visita chegou (dia {DiaDoMundo}) e ele nao existe -- o trono dele tem dono");
			return;
		}

		AnunciarNoMundo(BillsEWhis.AvisoDaChegada);

		// QUEM ESTA NA TERRA GANHA O RUMO: e um mapa de 500 tiles, e "ele pousou" sem dizer onde mandaria o
		// planeta inteiro procurar no escuro. E a mesma frase de rumo do vilao avulso.
		foreach (ServerPlayer p in ZoneList(TerraDaVisita.Hash))
		{
			if (p.Peer == null) continue;
			Avisar(p, $"Bills pousou {RumoDe(p.Pos, b.Pos)}.");
			_cientesDoRumo[p.Id] = (p, TerraDaVisita.Hash);   // ja ouviu: o rumo de "quem chega" nao e pra ele
		}

		double em = 1.5;
		foreach (Fala f in BillsEWhis.FalasDaChegada)
		{
			Fala linha = f;
			Agendar(em, () => DizerDivino(linha.Quem, linha.Texto));
			em += BillsEWhis.SegundosEntreFalas;
		}
		GD.Print($"[server] BILLS pousou na Terra (dia {DiaDoMundo}) em ({b.Pos.X:0},{b.Pos.Y:0}) | BP {b.Ficha.BP:N0}");
	}

	// =====================================================================
	// 4. QUEM EXISTE, E ONDE
	// =====================================================================

	/// <summary>A CASA DE AGORA: a mais pesada da lista do universo que ainda nao foi destruida.</summary>
	private CasaDeBills? CasaAtual() => BillsEWhis.Casa(SeedDoUniverso, PlanetaMorto);

	/// <summary>
	/// ONDE OS DOIS DEVERIAM ESTAR AGORA -- a zona e o posto de cada um. Nulo quando nao ha lugar: fase sem corpo,
	/// a Terra destruida, ou o mundo da casa ainda nascendo (ele e ENCOMENDADO aqui, e a resposta vem nos tiques
	/// seguintes -- gerar mil por mil tiles nao cabe num tique).
	/// </summary>
	private (ZoneKey Zona, Vec2 Bills, Vec2 Whis)? LugarDosDivinos()
	{
		const float t = ZoneCollision.TileSize;
		float lado = BillsEWhis.TilesEntreOsDois * t;

		switch (_visita.Fase)
		{
			case FaseDaVisita.NaTerra:
			{
				if (!TerraDePe || MapaDaZonaOuCatalogo(TerraDaVisita) is not { } mapa) return null;
				if (_postos is { } ja && ja.Zona == TerraDaVisita.Hash) return (TerraDaVisita, ja.Bills, ja.Whis);

				(Vec2 b, Vec2 w) = PostosLadoALado(mapa, PontoDeHabitante(TerraDaVisita, BillsEWhis.LugarNaTerra), null);
				_postos = (TerraDaVisita.Hash, b, w);
				return (TerraDaVisita, b, w);
			}

			case FaseDaVisita.EmCasa:
			{
				if (CasaAtual() is not { } casa) return null;
				ZoneKey zona = Espaco.ZonaDe(casa.Corpo);
				if (MundoDaZona(zona, casa.Corpo) is not { } viva) return null;
				if (_postos is { } ja && ja.Zona == zona.Hash) return (zona, ja.Bills, ja.Whis);

				// ALGUNS PASSOS AO NORTE DO POUSO: todo mundo que chega cai no mesmo tile, e eles nao podem estar nele.
				(Vec2 b, Vec2 w) = PostosLadoALado(viva.Colisao,
					new Vec2(viva.Chegada.X - lado / 2, viva.Chegada.Y - BillsEWhis.TilesDoPouso * t), viva.Chegada);
				_postos = (zona.Hash, b, w);
				return (zona, b, w);
			}

			default:
				return null;
		}
	}

	/// <summary>
	/// Os postos ja escolhidos pra zona em que eles estao: a escolha e uma varredura (ate uns milhares de celulas
	/// num terreno fechado) e este metodo e perguntado de segundo em segundo. Esquecido com a historia (`ZerarBills`).
	/// </summary>
	private (ulong Zona, Vec2 Bills, Vec2 Whis)? _postos;

	/// <summary>DEFEITO INJETADO (bancada `--billsteste`): o posto do Whis volta a ser "o ponto livre mais perto do lado do Bills". Falso em jogo, sempre.</summary>
	internal bool PostoDoWhisPeloPontoLivreDeTeste;

	/// <summary>DEFEITO INJETADO (bancada `--billsteste`): os postos nao procuram clareira -- a primeira fileira firme serve, mesmo atras de uma arvore. Falso em jogo, sempre.</summary>
	internal bool PostoSemClareiraDeTeste;

	/// <summary>
	/// OS DOIS POSTOS NUM MAPA, do melhor pro que houver -- sempre o mais perto do ponto pedido, e nunca em cima do pouso:
	///
	///   1. numa CLAREIRA: duas celulas de chao firme na mesma fileira, a <see cref="BillsEWhis.TilesEntreOsDois"/>
	///      uma da outra, com chao firme entre elas e na fileira de baixo (onde o jogador para pra falar com eles),
	///      e nada que barre na janela da copa (<see cref="BillsEWhis.ClareiraColunas"/> pra cada lado,
	///      <see cref="BillsEWhis.ClareiraFileiras"/> pra baixo);
	///   2. sem clareira no raio da busca, a mesma fileira firme, sem a exigencia da janela;
	///   3. sem fileira nenhuma (um mundo so de agua), o ponto livre mais perto.
	///
	/// AS DUAS EXIGENCIAS FORAM MEDIDAS, uma por rodada da `--diagbills` (2026-10-11). "Um ponto livre perto do lado
	/// dele": o pouso caiu numa lingua de areia entre dois lagos, o tile do lado do Bills era agua, e o ponto livre
	/// mais perto era a celula na DIAGONAL do proprio Bills -- os dois ficaram quase um em cima do outro, e a tecla
	/// E de quem parava "ao lado do Whis" abria o menu do Bills. "A primeira fileira firme": caiu atras de um
	/// pinheiro, e a foto dos dois parados em casa so tinha o Whis -- a copa cobria o Bills inteiro.
	/// </summary>
	private (Vec2 Bills, Vec2 Whis) PostosLadoALado(ZoneCollision mapa, Vec2 desejado, Vec2? pouso)
	{
		const float t = ZoneCollision.TileSize;
		int passo = (int)MathF.Round(BillsEWhis.TilesEntreOsDois);
		int cx0 = (int)MathF.Floor(desejado.X / t), cy0 = (int)MathF.Floor(desejado.Y / t);
		float folga = BillsEWhis.FolgaDoPousoTiles * t;

		if (!PostoDoWhisPeloPontoLivreDeTeste)
			for (int exigencia = PostoSemClareiraDeTeste ? 1 : 0; exigencia <= 1; exigencia++)
				for (int r = 0; r <= BillsEWhis.BuscaDoPostoTiles; r++)
					for (int dy = -r; dy <= r; dy++)
						for (int dx = -r; dx <= r; dx++)
						{
							if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;   // so a borda do anel: o miolo ja foi olhado

							int cx = cx0 + dx, cy = cy0 + dy;
							bool firme = true;
							for (int i = 0; i <= passo && firme; i++) firme = mapa.ServeDeChao(cx + i, cy);
							if (!firme) continue;
							if (exigencia == 0 && !Clareira(mapa, cx, cy, passo)) continue;

							Vec2 b = mapa.CentroDaCelula(cx, cy), w = mapa.CentroDaCelula(cx + passo, cy);
							if (pouso is { } p && ((b - p).Length < folga || (w - p).Length < folga)) continue;
							return (b, w);
						}

		Vec2 so = mapa.PontoLivrePerto(desejado);
		return (so, mapa.PontoLivrePerto(new Vec2(so.X + passo * t, so.Y)));
	}

	/// <summary>
	/// A fileira `cx..cx+passo` de `cy` esta numa CLAREIRA? Chao firme na fileira de baixo (e ali que o jogador para),
	/// e nenhuma celula que barre na janela da copa. Ver <see cref="PostosLadoALado"/>.
	/// </summary>
	private static bool Clareira(ZoneCollision mapa, int cx, int cy, int passo)
	{
		for (int i = 0; i <= passo; i++)
			if (!mapa.ServeDeChao(cx + i, cy + 1)) return false;

		for (int dy = 0; dy <= BillsEWhis.ClareiraFileiras; dy++)
			for (int dx = -BillsEWhis.ClareiraColunas; dx <= passo + BillsEWhis.ClareiraColunas; dx++)
				if (mapa.BlockedCell(cx + dx, cy + dy)) return false;
		return true;
	}

	/// <summary>
	/// O LACO "EXISTE &lt;=&gt; CARGO VAGO", de segundo em segundo. Idempotente e derivado -- ver o cabecalho.
	/// </summary>
	private void GarantirOsDivinos()
	{
		// O MUNDO FOI ESVAZIADO POR FORA (a parada do servidor no mesmo processo, a limpeza total): o que era de
		// cena morre junto, como morreria num reinicio de verdade -- um roteiro que continuasse falando depois de
		// o servidor "voltar" seria a diferenca entre parar e fechar.
		if (DarPorPerdido(_bills) | DarPorPerdido(_whis)) EsquecerACenaDivina();

		// NO MEIO DE UMA FALA ninguem nasce nem sai: a derrota e a coroacao mudam a fase (ou o trono) ANTES de os
		// dois se despedirem, e sem esta linha eles sumiriam com a frase pela metade.
		if (_cenaDivina) return;

		(ZoneKey Zona, Vec2 Bills, Vec2 Whis)? lugar = LugarDosDivinos();
		Garantir(_bills, BillsExiste, lugar?.Zona, lugar?.Bills);
		Garantir(_whis, WhisExiste, lugar?.Zona, lugar?.Whis);
	}

	private void Garantir(CorpoDivino c, bool existe, ZoneKey? zona, Vec2? posto)
	{
		bool deve = existe && zona != null && posto != null;
		if (c.Corpo != null && (!deve || c.Zona.Hash != zona!.Value.Hash)) RetirarODivino(c);
		if (deve && c.Corpo == null) NascerODivino(c, zona!.Value, posto!.Value);
	}

	/// <summary>
	/// POE UM DOS DOIS NO MUNDO -- pela <see cref="NascerNpc"/> de todo corpo sem dono, e o que ele ganha depois e
	/// o que so um deus tem: nao perde membro, nao morre (o golpe que mataria o DERRUBA) e, parado, nao e tocado.
	/// </summary>
	private void NascerODivino(CorpoDivino c, ZoneKey zona, Vec2 posto)
	{
		// O "lugar" entra na semente do corpo: um numero por personagem, e a ficha sai igual em todo reinicio.
		ulong lugar = BillsEWhis.LugarNaTerra + (c.Quem == QuemFala.Whis ? 1UL : 0UL);
		ServerPlayer? npc = NascerNpc(c.Molde, zona, posto, lugar);
		if (npc?.Papel == null)
		{
			GD.PushError($"[server] o molde '{c.Molde}' nao nasceu -- confira o npcs.json");
			return;
		}

		c.Corpo = npc;
		c.Zona = zona;
		c.Posto = posto;
		c.Sessao = null;
		c.ProximaRecepcao = _relogioDivino + 8;

		npc.Combate.MembrosFirmes = true;
		npc.Combate.Letal = false;   // ele derruba; nao mata (e o padrao de todo corpo sem dono, escrito aqui pra ficar dito)

		// INTOCAVEL ENQUANTO PARADO -- pendurado no gancho que a cinematica ja usa, e por CIMA do que o
		// `PrepararCombate` instalou (a cena de forma continua valendo: a Fury tem uma).
		Func<bool>? cena = npc.Combate.EmCinematica;
		npc.Combate.EmCinematica = () => DivinoIntocavel(c) || cena?.Invoke() == true;

		// O GOLPE QUE MATARIA O DERRUBA. A morte de um deus pela mao de um mortal nao esta no pedido -- o que
		// esta e "caso os players derrotem ele" --, e um corpo morto nao se levanta pra dizer as coordenadas.
		npc.Combate.NegarMorte = DerrubarEmVezDeMorrer;

		// NA TERRA o Bills dorme e luta com os 30% (dono, 2026-10-23: o dobro dos 15% de antes); em casa, e o Whis
		// sempre, o poder e o de REPOUSO de cada um -- o trilhao do Bills, os cem trilhoes do Whis (dono, 2026-10-23) --, e
		// ninguem o mede em luta: la o que vale e o que a luta cravar (o triplo de quem treina, ou o trilhao com a Fury dele).
		// (2026-10-24) O KI DOS DOIS NAO ACABA (o dono: *"lembrando q bills e whis devem ter ki infinito"*) -- o cadeado de todo chefe
		// (`Fighter.KiDeChefe`, lido pelo `Nutricao.KiSempreCheio`). ANTES da restauracao, e a ordem e a regra: o cadeado tambem SOBE o
		// tanque (o piso do chefe, no `Fighter.Statify`), e quem o enche e a restauracao (`SorteioDeNpc.Normalizar`). Escrito depois dela, o
		// corpo nascia com o Ki de antes num tanque de 50 mil (0,5%), e o cerebro largava a luta pra carregar ate o tique do corpo o encher.
		npc.Ficha.KiDeChefe = !BillsEWhis.KiDivinoFinitoDeTeste;
		bool billsNaTerra = c.Quem == QuemFala.Bills && zona.Equals(TerraDaVisita);
		ParOuDespertar(c, billsNaTerra ? ModoDivino.Cochilando : ModoDivino.Parado);
		CravarOPoder(npc, billsNaTerra ? BillsEWhis.PoderNaTerra : BillsEWhis.PoderDeRepouso(c.Quem));
		RestaurarODivino(npc);

		// (2026-10-24) E O WHIS ESTA SEMPRE NO ULTRA INSTINTO PERFEITO, sem efeito visual nenhum. Ver `VestirAFormaDoWhis`.
		if (c.Quem == QuemFala.Whis) VestirAFormaDoWhis(npc);
		// (2026-10-31, o pedido 205) E ELE SO SERVE DE TREINO: nao se fere nem cai. Ver `PrepararOWhisDeTreino`.
		if (c.Quem == QuemFala.Whis) PrepararOWhisDeTreino(npc);

		GD.Print($"[server] {npc.Name} esta em {zona} ({posto.X:0},{posto.Y:0}) | {c.Modo} | BP {npc.Ficha.BP:N0}");
	}

	/// <summary>
	/// (2026-10-31, o pedido 205) O WHIS SO SERVE DE TREINO -- o dono: *"o npc whis deveria ter vida infinita, ou seja n tomar dano, ele so
	/// serve de treino e n da pra derrotar"*: NAO SE FERE NEM CAI (`CombatState.NaoSeFere`) -- o golpe encosta (a esquiva, o bloqueio e o
	/// treino de quem bate acontecem) e a vida fica, e o nocaute nao o derruba. A aula com ele so acaba pelo tempo, pelo aluno ou por quem se
	/// mete: o `MestreCaiu` nao acontece mais com o Whis. (O resto do pedido -- o Ultra Instinto em 100% que nao cai -- ja era assim na aula:
	/// `VestirADisciplina` e o tique do mestre; a `--billsteste` o mede.)
	/// </summary>
	private static void PrepararOWhisDeTreino(ServerPlayer w)
	{
		if (w.Combate != null) w.Combate.NaoSeFere = true;
	}

	/// <summary>Tira um dos dois do mundo (o cargo ganhou dono, ou a fase mudou de lugar), encerrando a luta que houver.</summary>
	private void RetirarODivino(CorpoDivino c)
	{
		if (c.Corpo is not { } npc) return;
		if (c.Sessao != null) EncerrarASessao(c, FimDaSessao.MestreSumiu);
		c.Corpo = null;
		c.Modo = ModoDivino.Parado;
		if (c == _bills) { _desafiantesNaTerra.Clear(); _caidosNaTerra.Clear(); _semPresaNaTerra = 0; ZerarABrigaNaTerra(); }
		if (EhDeusDaDestruicao(npc)) DesconsagrarDaLuta(npc);
		RemoverNpc(npc);
		GD.Print($"[server] {npc.Name} saiu de {c.Zona}");
	}

	/// <summary>O dono deste corpo entre os dois, ou nulo.</summary>
	private CorpoDivino? DivinoDe(ServerPlayer? p) =>
		p == null ? null : ReferenceEquals(_bills.Corpo, p) ? _bills : ReferenceEquals(_whis.Corpo, p) ? _whis : null;

	/// <summary>
	/// ESTE CORPO NAO PODE SER ATINGIDO AGORA? Parado ou falando, nunca -- e "parado" e o modo do Whis tambem quando
	/// ele anda ao lado do Bills ou assiste a uma luta dele de longe (<see cref="GuiarOWhis"/>). O Bills que cochila
	/// na Terra PODE (e o convite), e o que volta andando pro cochilo tambem; quem luta, pode; e o desafiado so
	/// depois da contagem.
	/// </summary>
	private bool DivinoIntocavel(CorpoDivino c) => c.Modo switch
	{
		ModoDivino.Parado when BillsEWhis.WhisTocavelNaLutaDeTeste && c == _whis && _whisAssiste => false,
		ModoDivino.Parado or ModoDivino.EmCena => true,
		ModoDivino.NaSessao => c.Sessao is not { Lutando: true },
		_ => false,
	};

	/// <summary>
	/// A MORTE NEGADA VIRA NOCAUTE. O corpo fica com cada membro num fio (o mesmo piso de 5% do seguro da Aura of
	/// Destruction) e cai -- e cair e a derrota que este sistema le.
	/// </summary>
	private static bool DerrubarEmVezDeMorrer(CombatState cs)
	{
		foreach (BodyPart p in cs.Corpo.Partes)
		{
			if (p.Decepado) continue;
			double piso = p.VidaMax * 0.05;
			if (p.Vida < piso) p.Vida = piso;
		}
		cs.SincronizarVida();
		if (!cs.F.KO) cs.Nocautear(BillsEWhis.SegundosNoChao * 4, porVital: true);
		return true;
	}

	/// <summary>Troca o modo, e com ele a mente: so quem luta tem cerebro.</summary>
	private void ParOuDespertar(CorpoDivino c, ModoDivino modo)
	{
		c.Modo = modo;
		if (c.Corpo is not { } npc) return;

		bool luta = modo is ModoDivino.Lutando or ModoDivino.NaSessao;
		if (!luta)
		{
			npc.Cerebro = null;
			npc.Moving = false;
			if (npc.Papel != null) npc.Papel.PresaDoRoteiro = 0;

			// O KIT E DA LUTA: fora dela o Bills nao carrega o titulo no corpo -- nem o surto, nem a anulacao, nem a
			// Fury (que cai junto, pela regra do proprio kit). E a unica porta de saida, pra nenhum caminho esquecer.
			if (c == _bills && EhDeusDaDestruicao(npc)) DesconsagrarDaLuta(npc);

			// ...e quem ele ainda tinha nos bracos e SOLTO (pela porta unica do agarrao): sem mente ninguem daria o
			// peteleco, e o primeiro passo de quem segura arremessa.
			if (npc.AgarrandoId != 0) Soltar(npc, MotivoDaSoltura.Tecla);
		}
		else if (npc.Cerebro == null && npc.Papel != null) npc.Cerebro = CerebroDeNascimento(npc.Papel);

		// (2026-10-24) O WHIS LUTA NA DEFENSIVA (o dono: *"ele é uma IA defensiva, ataca raramente e nao usa ataques de ki ... quando ele
		// bater ele bate forte"*): orbita e deixa o instinto desviar, abre a janela do golpe de tempos em tempos, e o golpe sai pesado. A
		// CADA VEZ que ele entra na luta, e nao so quando o cerebro nasce: a mente que vale e a de agora.
		if (luta && c.Quem == QuemFala.Whis && npc.Cerebro is { } mente) AjustarAMenteDoWhis(mente);
	}

	/// <summary>(2026-10-24) A mente do Whis na luta: a defensiva, sem tiro, com a pausa do golpe raro e o golpe pesado. Ver `ParOuDespertar`.</summary>
	private static void AjustarAMenteDoWhis(Cerebro mente)
	{
		bool defensivo = !BillsEWhis.WhisAgressivoDeTeste;
		mente.Defensivo = defensivo;
		mente.SemTiro = defensivo;
		if (!defensivo) return;
		mente.PausaDoDefensivo = BillsEWhis.SegundosEntreGolpesDoWhis;
		mente.ChanceDePesado = BillsEWhis.ChanceDePesadoDoWhis;
	}

	/// <summary>
	/// (2026-10-24) O WHIS NO ULTRA INSTINTO PERFEITO -- o dono: *"o whis deveria sempre estar na forma ultra instinto perfeito mas sem efeito
	/// visual nenhum"*. A forma vale no servidor (o multiplicador dela por cima do base), e ninguem a ve: o corpo leva a marca
	/// `ServerPlayer.FormaSemVisual`, e o anuncio e a sincronia de forma o calam. Sem cena. Idempotente: quem o tirou da forma (um nocaute)
	/// o ve voltar no proximo passo de quem o guia (`GuiarOWhis`, `ManterOMestre`, o fim da aula).
	/// </summary>
	private void VestirAFormaDoWhis(ServerPlayer w)
	{
		w.FormaSemVisual = true;
		if (w.Forma.Atual == BillsEWhis.FormaDoWhis || Catalogo.Def(BillsEWhis.FormaDoWhis) == null) return;
		string antes = w.Forma.Atual;
		bool estreia = w.Forma.Entrar(BillsEWhis.FormaDoWhis);
		AplicarForma(w);
		AnunciarForma(w, antes, BillsEWhis.FormaDoWhis, estreia, semCena: true);
	}

	/// <summary>
	/// (2026-10-24) O BILLS NO ULTRA EGO, no treino -- o dono: *"no modo treino com beels ele deve usar o ultra ego, e pode manter o visual nele
	/// com a aura do ultra ego"*. Com o visual (o anuncio de sempre) e sem cena; quem o tira e o fim da aula (`EncerrarASessao`).
	/// </summary>
	private void VestirOUltraEgoDoBills(ServerPlayer b)
	{
		if (b.Forma.Atual == BillsEWhis.FormaDoBillsNoTreino || Catalogo.Def(BillsEWhis.FormaDoBillsNoTreino) == null) return;
		string antes = b.Forma.Atual;
		bool estreia = b.Forma.Entrar(BillsEWhis.FormaDoBillsNoTreino);
		AplicarForma(b);
		AnunciarForma(b, antes, BillsEWhis.FormaDoBillsNoTreino, estreia, semCena: true);
	}

	/// <summary>
	/// CRAVA O PODER BASE do corpo -- no `Papel` (que o `TickDoRoteiro` reancora de segundo em segundo, como o de
	/// todo chefe) e na ficha, na hora.
	/// </summary>
	private static void CravarOPoder(ServerPlayer npc, double bpBase)
	{
		if (npc.Papel is { } papel)
		{
			if (papel.BpsPinados.Length == 0) papel.BpsPinados = [bpBase];
			else papel.BpsPinados[0] = bpBase;
		}
		if (Math.Abs(npc.Ficha.BP - bpBase) <= bpBase * 0.0005) return;

		npc.Ficha.BP = bpBase;
		npc.Ficha.Statify();
		npc.Ficha.PowerLevel();
		npc.SigAtributos = "";
	}

	/// <summary>De pe, inteiro, descansado e calmo -- e fora de combate.</summary>
	private static void RestaurarODivino(ServerPlayer npc)
	{
		npc.Combate.Curar();
		npc.Combate.Stun = 0;
		npc.Combate.EmCombate = 0;
		npc.Combate.LutandoDeVerdade = 0;
		npc.Combate.BrigandoComAlguem = 0;
		SorteioDeNpc.Normalizar(npc.Ficha);
		npc.Combate.SincronizarVida();
		npc.UltimoAgressor = 0;
		npc.RancorAte = 0;
		npc.PresaEngajada = 0;
		npc.SigAtributos = "";
	}

	/// <summary>
	/// No posto, virado pra frente -- num passo so. E o fim de toda luta da casa (o mestre reaparece no lugar dele) e
	/// o ultimo passo da caminhada de volta pro cochilo, na Terra (<see cref="VoltarAndandoAoCochilo"/>).
	/// </summary>
	private static void VoltarAoPosto(CorpoDivino c)
	{
		if (c.Corpo is not { } npc) return;
		npc.Pos = c.Posto;
		npc.Moving = false;
		npc.Facing = Jandirus.Core.World.Facing.South;
	}

	// =====================================================================
	// 5. O ROTEIRO FALADO
	// =====================================================================

	/// <summary>Agenda um gesto pra daqui a tantos segundos (relogio do sistema).</summary>
	private void Agendar(double segundos, Action fazer)
	{
		double em = _relogioDivino + Math.Max(segundos, 0);
		int i = _roteiroDivino.Count;
		while (i > 0 && _roteiroDivino[i - 1].Em > em) i--;
		_roteiroDivino.Insert(i, (em, fazer));
	}

	/// <summary>DEFEITO INJETADO (bancada `--billsteste`): o roteiro falado NAO se cala quando a briga comeca -- as linhas da chegada saem por cima dela. Falso em jogo, sempre.</summary>
	internal bool RoteiroNaoSeCalaDeTeste;

	/// <summary>
	/// O ROTEIRO NO AR SE CALA: o que estava agendado e nao saiu, nao sai mais. Pra quando a cena muda por baixo
	/// da fala -- quem bate no Bills no meio da fala de chegada o acorda, e quem o derruba nela ouve a da derrota:
	/// as linhas velhas nao podem sair INTERCALADAS com as novas (medido na `--diagbills`, 2026-10-11: "Enquanto
	/// ninguem se decide, eu cochilo" saiu no meio da despedida).
	///
	/// So e chamado de onde o que esta na fila sao FALAS (o Bills cochilando ou lutando na Terra): os gestos que
	/// nao podem se perder -- a partida, o fim da coroacao -- vivem atras do `_cenaDivina`, e ali nada cala nada.
	/// </summary>
	private void CalarORoteiro()
	{
		if (!RoteiroNaoSeCalaDeTeste) _roteiroDivino.Clear();
	}

	private void TocarORoteiroDivino()
	{
		while (_roteiroDivino.Count > 0 && _roteiroDivino[0].Em <= _relogioDivino)
		{
			Action fazer = _roteiroDivino[0].Fazer;
			_roteiroDivino.RemoveAt(0);
			fazer();
		}
	}

	/// <summary>
	/// UM DOS DOIS FALA -- pelo funil de fala de todo corpo (`Falar`): quem esta a vista le "Bills diz, '...'" no
	/// chat e ve o balao sobre a cabeca dele. Se o corpo nao esta no mundo (o cargo dele tem dono), a linha nao e
	/// dita: ninguem fala por ele.
	/// </summary>
	private void DizerDivino(QuemFala quem, string texto, Protocol.Fala canal = Protocol.Fala.Diz)
	{
		if ((quem == QuemFala.Bills ? _bills : _whis).Corpo is not { } corpo) return;
		_ultimaFala.Remove(corpo.Id);   // o teto de 400 ms e contra cliente tagarela; um roteiro nao pode perder linha
		Falar(corpo, canal, texto);
	}

	/// <summary>Uma fala sorteada de uma lista.</summary>
	private string Sortear(string[] falas) => falas[_rng.Next(falas.Length)];

	// =====================================================================
	// 6. A LUTA NA TERRA
	// =====================================================================

	/// <summary>
	/// O BILLS NA TERRA: dorme ate apanhar, luta com quem bateu (e so com quem bateu) com o KIT INTEIRO do Deus da
	/// Destruicao menos a Fury, e quando nao sobra ninguem de pe por perto volta andando pro cochilo. Cair e a derrota.
	///
	/// O KIT E DA LUTA (dono, 2026-10-11: "faca o bills usar o kit completo na primeira luta (15% do poder total)
	/// menos o fury"): ao acordar ele e consagrado (<see cref="ArmarOKitNaTerra"/>), e ao desistir, cair ou sair do
	/// mundo deixa de ser (<see cref="ParOuDespertar"/>). Quem decide cada habilidade e o cerebro de todo NPC
	/// (`Core/Ai/Cerebro.Kit.cs`); o que este arquivo decide e so o que e da HISTORIA -- a Fury fica de fora, e quem
	/// cai no ponto do Hakai continua sendo presa ate ser apagado ou se levantar (<see cref="CondenadoNaTerra"/>).
	///
	/// QUEM ELE ENFRENTA E IMPOSTO DAQUI (`PapelDeNpc.PresaDoRoteiro`, o mesmo canal do torneio e do Cell), e nao
	/// deixado pra caca de chefe: um chefe solto caca qualquer jogador a vinte tiles, e a Terra e onde os novatos
	/// nascem. Le-se o `UltimoAgressor`, que o soco e o raio escrevem, e nao o rancor de NPC pacifico: quando isto foi escrito o rancor
	/// so se armava no soco (`MarcarAgressao`), e quem atirasse de longe nunca seria revidado. (2026-12-10, o pedido 379) Hoje o impacto
	/// do tiro de ki tambem passa pelo funil e arma o rancor, e o de arma nao -- (2026-12-11, o pedido 380) ficou como era. A leitura
	/// daqui fica a do autor, que os dois escrevem.
	/// </summary>
	private void GuiarOBillsNaTerra(double dt)
	{
		if (_visita.Fase != FaseDaVisita.NaTerra || _bills.Corpo is not { } b) return;
		if (_bills.Modo is not (ModoDivino.Cochilando or ModoDivino.Lutando or ModoDivino.Voltando)) return;

		if (b.Ficha.KO) { DerrotaNaTerra(); return; }

		// QUEM BATEU ENTRA NA BRIGA (e quem ja estava nela continua, ate cair ou ir embora). SO GENTE: o pedido e
		// "caso os PLAYERS derrotem ele" -- um bicho bravo ou um vilao de saga que esbarre nele nao o tira do
		// cochilo, e nao vira "quem derrubou o Bills" no anuncio.
		if (b.UltimoAgressor != 0 && _players.TryGetValue(b.UltimoAgressor, out ServerPlayer? quem)
			&& (EhPessoa(quem) || BichoAcordaOBillsDeTeste) && DivinoDe(quem) == null && ValeNaTerra(quem))
			_desafiantesNaTerra.Add(quem.Id);

		ServerPlayer? presa = PresaNaTerra(b);

		if (_bills.Modo != ModoDivino.Lutando)
		{
			if (presa == null)
			{
				if (_bills.Modo == ModoDivino.Voltando) VoltarAndandoAoCochilo(b, dt);
				return;
			}

			bool dormia = _bills.Modo == ModoDivino.Cochilando;
			ParOuDespertar(_bills, ModoDivino.Lutando);
			ArmarOKitNaTerra(b);
			_semPresaNaTerra = 0;
			ZerarABrigaNaTerra();   // (2026-10-25) a briga e nova: o pico, o relogio e a fase comecam do zero
			if (dormia)
			{
				CalarORoteiro();   // acordado no meio da fala de chegada: o resto dela nao sai por cima da briga
				DizerDivino(QuemFala.Bills, Sortear(BillsEWhis.FalasDeAcordar));
			}
			GD.Print($"[server] BILLS {(dormia ? "acordou" : "voltou pra briga no meio do caminho")}: {presa.Name} bateu nele");
		}

		if (presa != null)
		{
			_semPresaNaTerra = 0;
			if (b.Cerebro == null && b.Papel != null) b.Cerebro = CerebroDeNascimento(b.Papel);
			b.Papel!.PresaDoRoteiro = presa.Id;

			// (2026-10-25) O PODER ACOMPANHA QUEM O ENFRENTA, e QUATRO MINUTOS DE BRIGA o satisfazem -- ver `AcompanharNaTerra` e
			// `BillsEWhis.SegundosPraSatisfazer`
			AcompanharNaTerra(b);
			_brigaNaTerra += dt;
			if (_brigaNaTerra >= BillsEWhis.PrazoDaSatisfacao && !BillsEWhis.TerraSemSatisfacaoDeTeste) SatisfeitoNaTerra();
			return;
		}

		// NINGUEM DE PE (NEM CONDENADO) NO TERRITORIO: ele para onde esta e, depois de uns segundos, desiste da briga --
		// larga o kit e VOLTA ANDANDO pro cochilo, com o Whis de volta ao lado dele (`GuiarOWhis`).
		b.Papel!.PresaDoRoteiro = 0;
		b.Cerebro = null;
		b.Moving = false;
		if (b.AgarrandoId != 0) Soltar(b, MotivoDaSoltura.Tecla);   // (sem mente ninguem daria o peteleco: quem estava nos bracos e solto)
		_semPresaNaTerra += dt;
		if (_semPresaNaTerra < BillsEWhis.SegundosAteVoltarACochilar) return;

		_desafiantesNaTerra.Clear();
		_caidosNaTerra.Clear();
		_semPresaNaTerra = 0;
		ParOuDespertar(_bills, ModoDivino.Voltando);
		DesfazerABrigaNaTerra(b);
		GD.Print("[server] BILLS desistiu da briga (ninguem de pe no territorio): volta andando pro cochilo");
	}

	/// <summary>
	/// O KIT DA LUTA DA TERRA: o titulo no corpo (sem escrever no trono), com o Hakai ligado ou nao conforme a chave
	/// do dono (<see cref="BillsEWhis.HakaiNaTerra"/>) -- e SEM a Fury ("menos o fury"): o poder continua cravado nos
	/// 30% da Terra (<see cref="BillsEWhis.FracaoNaTerra"/>), e o que o kit soma por conta propria (o surto do God's
	/// Temper) e do kit.
	/// </summary>
	private void ArmarOKitNaTerra(ServerPlayer bills)
	{
		if (BillsEWhis.SemKitNaTerraDeTeste) return;
		ConsagrarPraLuta(bills, comHakai: BillsEWhis.OBillsExecuta(noDesafio: false));
		if (BillsEWhis.FuryNaTerraDeTeste) EntrarNaFury(bills, semCena: true);
	}

	/// <summary>
	/// A VOLTA PRO COCHILO, A PE: ele anda ate o posto (o Whis vem ao lado: <see cref="GuiarOWhis"/>) e so la se deita
	/// -- inteiro, como sempre. Quem bater nele no caminho o traz de volta pra briga (<see cref="GuiarOBillsNaTerra"/>).
	/// </summary>
	private void VoltarAndandoAoCochilo(ServerPlayer b, double dt)
	{
		if (!BillsEWhis.BillsVoltaNumPassoDeTeste && !AndarODivino(_bills, _bills.Posto, dt)) return;

		VoltarAoPosto(_bills);
		RestaurarODivino(b);
		ParOuDespertar(_bills, ModoDivino.Cochilando);
		DizerDivino(QuemFala.Bills, BillsEWhis.FalaDeVoltarACochilar);
		GD.Print("[server] BILLS voltou a cochilar");
	}

	/// <summary>
	/// (2026-10-25) O PODER DO BILLS NA TERRA ACOMPANHA QUEM O ENFRENTA -- ver `BillsEWhis.FolgaNaTerra` e `BillsEWhis.ExpressoNaTerra`. O pico e o
	/// maior expresso que alguem DA BRIGA (quem bateu nele) mostrou desde que ele acordou, e nunca desce. Quem passa do teto da fase em que ele
	/// esta o faz subir de fase: do corpo de sempre pro Ultra Ego, do Ultra Ego pra Fury -- e la, se ainda nao bastar, e o padrao: o maximo
	/// dele, e quem o derrubar derrubou. O que se crava e o BASE: o expresso que ele quer, dividido pela forma em que ele esta.
	///
	/// O TETO DE CADA FASE E O TRILHAO VEZES A FORMA (o Ultra Ego dele vai a 66x, a Fury a 77x), sem o fator do titulo que o corpo consagrado
	/// ganha no Ultra Ego (`FatorDoCargoNaForma`, x1,25): contado com ele o Ultra Ego passaria a Fury, e a escada do dono andaria pra tras.
	/// </summary>
	private void AcompanharNaTerra(ServerPlayer b)
	{
		if (BillsEWhis.TerraSemAcompanharDeTeste) return;
		foreach (int id in _desafiantesNaTerra)
			if (_players.TryGetValue(id, out ServerPlayer? p) && !p.Ficha.dead)
				_picoNaTerra = Math.Max(_picoNaTerra, Finito(p.Ficha.expressedBP));

		double TetoDaFase() => BillsEWhis.PoderTotal * MultiplicadorDaForma(b) / Math.Max(FatorDoCargoNaForma(b), 1e-9);
		if (_picoNaTerra > TetoDaFase() && _faseNaTerra != BillsEWhis.FaseNaTerra.Fury)
		{
			if (_faseNaTerra == BillsEWhis.FaseNaTerra.Base)
			{
				_faseNaTerra = BillsEWhis.FaseNaTerra.UltraEgo;
				VestirOUltraEgoDoBills(b);
				DizerDivino(QuemFala.Bills, BillsEWhis.BillsVesteOEgoNaTerra);
			}
			else
			{
				// (a Fury nao entra com outra forma de pe: o Ultra Ego sai antes -- `EntrarNaFury`)
				_faseNaTerra = BillsEWhis.FaseNaTerra.Fury;
				if (b.Forma.Atual != Catalogo.IdDoPiso(Perfil(b))) Reverter(b, "");
				if (!EntrarNaFury(b, semCena: true)) GD.PushError($"[server] o Bills nao entrou na Fury na Terra (forma de agora: '{b.Forma.Atual}')");
				DizerDivino(QuemFala.Bills, BillsEWhis.BillsEntraNaFuryNaTerra);
			}
			GD.Print($"[server] BILLS NA TERRA subiu de fase: {_faseNaTerra} (o pico de quem o enfrenta: {_picoNaTerra:N0})");
		}
		CravarOPoder(b, BillsEWhis.ExpressoNaTerra(_picoNaTerra, TetoDaFase()) / Math.Max(MultiplicadorDaForma(b), 1e-9));
	}

	/// <summary>
	/// (2026-10-25) QUEM AGUENTOU OS QUATRO MINUTOS: ele se da por satisfeito, diz onde mora e vai embora -- a mesma saida da derrota (a casa
	/// aberta, a carta de todos marcando o lugar), com as falas e o aviso da satisfacao. Ver `BillsEWhis.SegundosPraSatisfazer`.
	/// </summary>
	private void SatisfeitoNaTerra()
	{
		if (_bills.Corpo is not { } b) return;

		_visita.Fase = FaseDaVisita.EmCasa;
		_visita.DiaDaChegada = -1;
		_visita.DerrubadoPor = "";
		SalvarBills();

		CalarORoteiro();   // o que ele ainda ia dizer da lugar a despedida
		_cenaDivina = true;
		_desafiantesNaTerra.Clear();
		_caidosNaTerra.Clear();
		ParOuDespertar(_bills, ModoDivino.EmCena);
		DesfazerABrigaNaTerra(b);
		GD.Print("[server] BILLS SE DEU POR SATISFEITO NA TERRA (quatro minutos de briga) -- a casa dele esta aberta");

		(string coordenadas, string mundo) = EnderecoDaCasa();
		double em = 1;
		foreach (Fala f in BillsEWhis.FalasDeSatisfeito)
		{
			Fala linha = f;
			Agendar(em, () => DizerDivino(linha.Quem, BillsEWhis.Preencher(linha.Texto, coordenadas, mundo)));
			em += BillsEWhis.SegundosEntreFalas;
		}
		Agendar(em, () => PartirDaTerra(BillsEWhis.Preencher(BillsEWhis.AvisoDeSatisfeito, coordenadas, mundo)));
	}

	/// <summary>(2026-10-25) A briga da Terra acabou (ele desistiu, caiu ou se deu por satisfeito): a forma volta a de sempre e o poder aos 300 bilhoes.</summary>
	private void DesfazerABrigaNaTerra(ServerPlayer b)
	{
		if (_faseNaTerra != BillsEWhis.FaseNaTerra.Base && b.Forma.Atual != Catalogo.IdDoPiso(Perfil(b))) Reverter(b, "");
		ZerarABrigaNaTerra();
		CravarOPoder(b, BillsEWhis.PoderNaTerra);
	}

	/// <summary>(2026-10-25) O pico, o relogio e a fase da briga da Terra voltam ao zero (o corpo nao e tocado).</summary>
	private void ZerarABrigaNaTerra()
	{
		_picoNaTerra = 0;
		_brigaNaTerra = 0;
		_faseNaTerra = BillsEWhis.FaseNaTerra.Base;
	}

	/// <summary>DEFEITO INJETADO (bancada `--billsteste`): qualquer corpo do mundo que o acerte entra na briga -- um bicho, um vilao. Falso em jogo, sempre.</summary>
	internal bool BichoAcordaOBillsDeTeste;

	/// <summary>Este corpo esta em condicao de ser enfrentado pelo Bills na Terra: vivo, de pe, na zona e dentro do territorio.</summary>
	private bool ValeNaTerra(ServerPlayer p) =>
		!p.Ficha.dead && !p.Ficha.KO && p.Zone.Hash == _bills.Zona.Hash
		&& (p.Pos - _bills.Posto).Length <= BillsEWhis.TerritorioTiles * ZoneCollision.TileSize;

	/// <summary>
	/// QUEM ELE ENFRENTA AGORA: o ultimo que bateu, se ainda vale; senao o mais perto dos que ja bateram. Quem ele
	/// DERRUBA sai da briga (so volta batendo de novo) -- sem isso, levantar do nocaute ao lado dele seria cair de
	/// novo, sem conseguir ir embora.
	///
	/// E SEM NINGUEM DE PE, O CONDENADO: quem caiu na briga e esta no ponto do Hakai (<see cref="CondenadoNaTerra"/>).
	/// </summary>
	private ServerPlayer? PresaNaTerra(ServerPlayer b)
	{
		ServerPlayer? melhor = null;
		float perto = float.MaxValue;
		List<int>? fora = null;

		foreach (int id in _desafiantesNaTerra)
		{
			if (!_players.TryGetValue(id, out ServerPlayer? p) || p.Ficha.dead || p.Zone.Hash != _bills.Zona.Hash)
			{ (fora ??= []).Add(id); continue; }

			if (p.Ficha.KO)
			{
				(fora ??= []).Add(id);
				_caidosNaTerra.Add(id);
				if (b.UltimoAgressor == id) b.UltimoAgressor = 0;
				AoDerrubarNaTerra(p);
				continue;
			}

			if (!ValeNaTerra(p)) continue;

			// O ULTIMO QUE BATEU ganha de quem esta mais perto -- e o laco SEGUE (era um `return` aqui: quem tinha caido
			// nesta mesma volta nunca saia da lista enquanto o ultimo agressor estivesse de pe, e era "derrubado" de
			// novo a cada tique, com a fala do Bills repetindo de seis em seis segundos).
			if (id == b.UltimoAgressor) { perto = -1; melhor = p; continue; }

			float d = (p.Pos - b.Pos).LengthSquared;
			if (d < perto) { perto = d; melhor = p; }
		}

		if (fora != null) foreach (int id in fora) _desafiantesNaTerra.Remove(id);
		return melhor ?? CondenadoNaTerra(b);
	}

	/// <summary>
	/// QUEM CAIU NA BRIGA E ESTA NO PONTO DO HAKAI -- o mais perto, dentro do territorio. So e perguntado sem ninguem
	/// DE PE na briga: quem ainda luta segura o Bills longe de quem caiu, e e o que da a um grupo a chance de salvar
	/// o companheiro. O criterio e o do proprio verb (`OHakaiPega`: so responde sim com o kit armado e o Hakai
	/// ligado pra esta luta), medido a cada tique -- o torso de quem caiu ainda pode ceder depois (o corpo
	/// arremessado que so entao bate no chao).
	///
	/// Sai da lista quem se levantou, morreu ou foi embora; quem continua no chao fora do criterio fica nela, sem
	/// ser presa -- e so derrubado, como sempre foi.
	/// </summary>
	private ServerPlayer? CondenadoNaTerra(ServerPlayer b)
	{
		if (_caidosNaTerra.Count == 0) return null;

		ServerPlayer? melhor = null;
		float perto = float.MaxValue;
		List<int>? fora = null;

		foreach (int id in _caidosNaTerra)
		{
			if (!_players.TryGetValue(id, out ServerPlayer? p) || p.Zone.Hash != _bills.Zona.Hash || p.Ficha.dead || !p.Ficha.KO)
			{
				(fora ??= []).Add(id);
				if (p is { Ficha: { dead: true, hakai_mark: true } }) AoApagarNaTerra(p);
				continue;
			}

			if (!OHakaiPega(b, p)) continue;
			if ((p.Pos - _bills.Posto).Length > BillsEWhis.TerritorioTiles * ZoneCollision.TileSize) continue;

			float d = (p.Pos - b.Pos).LengthSquared;
			if (d < perto) { perto = d; melhor = p; }
		}

		if (fora != null) foreach (int id in fora) _caidosNaTerra.Remove(id);
		return melhor;
	}

	/// <summary>Ele apagou alguem com o Hakai, na Terra: um resmungo, um instante depois.</summary>
	private void AoApagarNaTerra(ServerPlayer apagado)
	{
		GD.Print($"[server] BILLS apagou {apagado.Name} com o Hakai, na Terra");
		Agendar(1.5, () => DizerDivino(QuemFala.Bills, Sortear(BillsEWhis.FalasDeApagar)));
	}

	private void AoDerrubarNaTerra(ServerPlayer caido)
	{
		GD.Print($"[server] BILLS derrubou {caido.Name}");
		if (_relogioDivino < _proximaFalaDeDerrubar) return;
		_proximaFalaDeDerrubar = _relogioDivino + 6;
		DizerDivino(QuemFala.Bills, Sortear(BillsEWhis.FalasDeDerrubar));
		if (_rng.Next(3) == 0) Agendar(2.2, () => DizerDivino(QuemFala.Whis, BillsEWhis.WhisTranquiliza));
	}

	// =====================================================================
	// 6b. O WHIS: AO LADO DELE FORA DA LUTA, DE LONGE NA LUTA
	// =====================================================================

	/// <summary>
	/// O BILLS ESTA NUMA LUTA AGORA? Pelo estado que ele ja tinha: ACORDADO na Terra (de quando alguem bate nele ate
	/// ele desistir da briga ou cair) ou numa luta da casa -- o treino, e o desafio desde a contagem. Cochilando,
	/// voltando pro cochilo, parado em casa ou falando um roteiro, nao.
	/// </summary>
	private bool BillsEmLuta => _bills.Corpo != null && _bills.Modo is ModoDivino.Lutando or ModoDivino.NaSessao;

	/// <summary>O Whis esta assistindo a uma luta do Bills. A borda de subida escolhe o mirante e marca o primeiro comentario.</summary>
	private bool _whisAssiste;

	/// <summary>De onde ele assiste, e quando olha de novo se a luta chegou perto (ou foi longe) demais.</summary>
	private Vec2 _miranteDoWhis;
	private double _proximaOlhadaDoWhis;

	/// <summary>O lado do Bills pra onde ele volta, lembrado enquanto o Bills nao sai do lugar (achar chao e uma varredura).</summary>
	private (Vec2 Bills, Vec2 Lado)? _ladoDoBills;

	/// <summary>Os comentarios: quando sai o proximo, o ultimo que ele disse e os que faltam nesta rodada.</summary>
	private double _proximoPalpite;
	private int _ultimoPalpite = -1;
	private readonly List<int> _sacolaDePalpites = [];

	/// <summary>
	/// De 45 em 45 graus a partir do rumo "pra fora da luta", e SO ATE DE LADO: o primeiro que tiver chao serve de
	/// mirante. Os rumos de tras (135 e 180 graus) nao entram -- pra chegar la ele atravessaria a briga.
	/// </summary>
	private static readonly float[] GirosDoMirante = [0f, 45f, -45f, 90f, -90f];

	/// <summary>
	/// O WHIS FORA DA AULA DELE (dono, 2026-10-11: "o whis so segue o bills fora de combate, ao comecar uma luta o
	/// whis fica vendo de longe e comentando sobre comidas, e ele e intocavel nesses casos").
	///
	///   * FORA DE LUTA ele fica a <see cref="BillsEWhis.TilesEntreOsDois"/> tiles do Bills, do lado de sempre: no
	///     posto dele quando o Bills esta no posto, e ANDANDO junto quando o Bills anda (a volta pro cochilo, na
	///     Terra) ou esta fora do lugar (caido, se levantando pra se despedir).
	///   * COM O BILLS LUTANDO (<see cref="BillsEmLuta"/>) ele se afasta pra um mirante a
	///     <see cref="BillsEWhis.TilesDoMirante"/> tiles do meio da luta, fica virado pra ela e comenta comida. Se a
	///     luta chega a menos de <see cref="BillsEWhis.TilesPertoDemais"/> do mirante, ou vai a mais de
	///     <see cref="BillsEWhis.TilesLongeDemais"/>, ele escolhe outro.
	///   * INTOCAVEL nos dois casos: o modo dele continua `Parado` (<see cref="DivinoIntocavel"/>). So se bate no
	///     Whis na aula DELE.
	///
	/// QUANDO E O WHIS QUEM ESTA DANDO AULA, nada daqui roda (ele e de quem treina com ele) -- e o Bills fica como
	/// esta: no posto, sem assistir e sem comentar.
	///
	/// ELE ANDA, e nao aparece: pelo passo de todo corpo dirigido (<see cref="AndarODivino"/>). Sem mente -- quem o
	/// leva e este tique, como leva o Bills de volta pro cochilo.
	/// </summary>
	private void GuiarOWhis(double dt)
	{
		if (_whis.Corpo is not { } w || _whis.Modo != ModoDivino.Parado || _whis.Sessao != null)
		{
			_whisAssiste = false;
			return;
		}
		if (w.Ficha.dead) return;

		// INTOCAVEL TAMBEM PRO QUE NAO E GOLPE: o corpo arremessado que bate em outro corpo fere os dois
		// (`TickDoEmpurrao`), e essa conta nao pergunta se da pra tocar. Fora da aula dele o Whis nao guarda ferida
		// nenhuma -- nem fica no chao por causa de uma.
		if (w.Ficha.KO || w.Ficha.HP < 99.999) RestaurarODivino(w);
		VestirAFormaDoWhis(w);   // (2026-10-24) sempre no Instinto Perfeito, calado -- volta se um nocaute o tirou

		ServerPlayer? b = _bills.Corpo is { } corpo && corpo.Zone.Hash == w.Zone.Hash ? corpo : null;
		bool assiste = b != null && BillsEmLuta && !BillsEWhis.WhisColadoNaLutaDeTeste;

		if (assiste != _whisAssiste)
		{
			_whisAssiste = assiste;
			if (assiste)
			{
				_miranteDoWhis = EscolherOMirante(w, b!);
				_proximaOlhadaDoWhis = _relogioDivino + 1;
				_proximoPalpite = _relogioDivino + BillsEWhis.SegundosAteOPrimeiroPalpite;
			}
		}

		if (!assiste)
		{
			if (BillsEWhis.WhisNaoVoltaDeTeste) return;
			if (AndarODivino(_whis, LadoDoBills(b), dt)) w.Facing = Jandirus.Core.World.Facing.South;
			return;
		}

		if (_relogioDivino >= _proximaOlhadaDoWhis)
		{
			_proximaOlhadaDoWhis = _relogioDivino + 1;
			if (MiranteVencido(b!)) _miranteDoWhis = EscolherOMirante(w, b!);
		}

		if (AndarODivino(_whis, _miranteDoWhis, dt)) w.Facing = MoveRules.FacingFrom(b!.Pos - w.Pos, w.Facing);
		PalpitarSobreComida();
	}

	/// <summary>
	/// O LADO DO BILLS: o posto do Whis enquanto o Bills esta no dele; com o Bills fora do lugar, o mesmo deslocamento
	/// a partir de onde ele esta -- em chao firme (o ponto livre mais perto).
	/// </summary>
	private Vec2 LadoDoBills(ServerPlayer? b)
	{
		// O BILLS "NO POSTO" E A UM TILE DELE, e nao a 2 px: um esbarrao de corpo na aula do Whis (o aluno arremessado) o tira um ou dois pixels
		// do lugar, e com a folga de 2 px o Whis ia pro "lado do Bills" encaixado num ponto livre -- e parava fora do proprio posto (o robo
		// `--diagbills` o pegou a 12 px, com o pedido 205: o Whis que nao cai mudou a luta). Longe de verdade, ele continua indo pro lado dele.
		if (b == null || (b.Pos - _bills.Posto).LengthSquared <= ZoneCollision.TileSize * ZoneCollision.TileSize) return _whis.Posto;
		if (_ladoDoBills is { } ja && (ja.Bills - b.Pos).LengthSquared <= 64f) return ja.Lado;

		Vec2 lado = b.Pos + (_whis.Posto - _bills.Posto);
		if (MapaDaZonaOuCatalogo(b.Zone) is { } mapa) lado = mapa.PontoLivrePerto(lado);
		_ladoDoBills = (b.Pos, lado);
		return lado;
	}

	/// <summary>Com quem o Bills esta lutando agora (a presa imposta ao corpo dele), se esta neste mundo.</summary>
	private ServerPlayer? QuemOBillsEnfrenta(ServerPlayer b) =>
		b.Papel is { PresaDoRoteiro: not 0 } papel && _players.TryGetValue(papel.PresaDoRoteiro, out ServerPlayer? presa)
		&& presa.Zone.Hash == b.Zone.Hash ? presa : null;

	/// <summary>
	/// DE ONDE ELE ASSISTE: a <see cref="BillsEWhis.TilesDoMirante"/> tiles do meio da luta, PRA FORA dela pelo lado em
	/// que ele ja esta -- ele recua; nao atravessa a briga pra ver do outro lado (medido na `--billsteste`: com o chao
	/// do lado dele ocupado por agua, o mirante caia do lado oposto, ele cruzava a luta andando e o corpo arremessado
	/// pelo peteleco parava nele). Se la nao ha chao, o rumo gira de 45 em 45 graus, ate de lado; se nem assim, ele
	/// assiste de um pouco mais perto (nunca de menos que <see cref="BillsEWhis.TilesPertoDemais"/> mais um); e so
	/// sem chao NENHUM do lado dele vale o ponto livre mais perto do pedido.
	/// </summary>
	private Vec2 EscolherOMirante(ServerPlayer w, ServerPlayer b)
	{
		const float T = ZoneCollision.TileSize;
		Vec2 centro = QuemOBillsEnfrenta(b) is { } presa ? (b.Pos + presa.Pos) * 0.5f : b.Pos;

		Vec2 fora = w.Pos - centro;
		if (fora.LengthSquared < 1f) fora = _whis.Posto - _bills.Posto;
		if (fora.LengthSquared < 1f) fora = new Vec2(1, 0);
		fora = fora.Normalized();

		Vec2 pedido = centro + fora * (BillsEWhis.TilesDoMirante * T);
		if (MapaDaZonaOuCatalogo(w.Zone) is not { } mapa) return pedido;

		for (float tiles = BillsEWhis.TilesDoMirante; tiles >= BillsEWhis.TilesPertoDemais + 1; tiles -= 1)
			foreach (float graus in GirosDoMirante)
			{
				float rad = graus * MathF.PI / 180f, cos = MathF.Cos(rad), sin = MathF.Sin(rad);
				Vec2 ponto = centro + new Vec2(fora.X * cos - fora.Y * sin, fora.X * sin + fora.Y * cos) * (tiles * T);
				int cx = (int)MathF.Floor(ponto.X / T), cy = (int)MathF.Floor(ponto.Y / T);
				if (mapa.ServeDeChao(cx, cy)) return mapa.CentroDaCelula(cx, cy);
			}
		return mapa.PontoLivrePerto(pedido);
	}

	/// <summary>O mirante deixou de servir: a luta (o Bills, ou quem ele enfrenta) chegou perto demais dele, ou o Bills foi longe demais.</summary>
	private bool MiranteVencido(ServerPlayer b)
	{
		const float T = ZoneCollision.TileSize;
		float perto = BillsEWhis.TilesPertoDemais * T;
		float doBills = (b.Pos - _miranteDoWhis).Length;
		if (doBills < perto || doBills > BillsEWhis.TilesLongeDemais * T) return true;
		return QuemOBillsEnfrenta(b) is { } presa && (presa.Pos - _miranteDoWhis).Length < perto;
	}

	/// <summary>
	/// "...e comentando sobre comidas": de tempos em tempos (<see cref="BillsEWhis.SegundosEntrePalpites"/> mais uma
	/// folga), um comentario da lista -- todos saem uma vez antes de qualquer um repetir, e a emenda de uma rodada na
	/// outra tambem nao repete (<see cref="BillsEWhis.SacolaDePalpites"/>). Pela boca dele, como toda fala dos dois.
	/// </summary>
	private void PalpitarSobreComida()
	{
		if (_relogioDivino < _proximoPalpite || BillsEWhis.WhisCaladoDeTeste) return;
		_proximoPalpite = _relogioDivino + BillsEWhis.SegundosEntrePalpites + _rng.NextDouble() * BillsEWhis.FolgaEntrePalpites;

		int qual;
		if (BillsEWhis.WhisRepeteDeTeste && _ultimoPalpite >= 0) qual = _ultimoPalpite;
		else
		{
			if (_sacolaDePalpites.Count == 0)
				_sacolaDePalpites.AddRange(BillsEWhis.SacolaDePalpites(BillsEWhis.PalpitesDeComida.Length, _ultimoPalpite, _rng));
			qual = _sacolaDePalpites[^1];
			_sacolaDePalpites.RemoveAt(_sacolaDePalpites.Count - 1);
		}

		_ultimoPalpite = qual;
		DizerDivino(QuemFala.Whis, BillsEWhis.PalpitesDeComida[qual]);
	}

	/// <summary>
	/// LEVA UM DOS DOIS ATE UM PONTO, A PE -- pelo passo de todo corpo que o servidor dirige (`AplicarComando`: a
	/// colisao, a agua, o corpo alheio, a corrida paga em Ki). Devolve se ele CHEGOU (e ai esta exatamente no ponto).
	///
	/// QUEM EMPACA, DESVIA; E SE NAO ADIANTA, APARECE. O passo dirigido nao contorna obstaculo: sem chegar mais perto
	/// por <see cref="BillsEWhis.SegundosAteDesviar"/> ele sai de lado (da pra contornar um corpo; uma parede, nao), e
	/// sem chegar mais perto por <see cref="BillsEWhis.SegundosEmpacado"/> ele aparece no lugar -- um deus preso atras
	/// de um pinheiro seria pior do que um deus que pisca. Vale pra um destino que nao mudou de lugar (quem segue
	/// alguem que anda nao esta empacado).
	/// </summary>
	private bool AndarODivino(CorpoDivino c, Vec2 destino, double dt)
	{
		if (c.Corpo is not { } npc) return false;
		const float T = ZoneCollision.TileSize;

		Vec2 falta = destino - npc.Pos;
		float dist = falta.Length;
		bool correndo = dist > BillsEWhis.TilesPraCorrer * T;
		float passo = MoveRules.SpeedPx(npc.SpeedStat, correndo) * (float)dt;

		if ((destino - c.IndoPara).LengthSquared > T * T)
		{
			c.IndoPara = destino;
			c.MaisPerto = float.MaxValue;
			c.EmpacadoHa = 0;
		}
		if (dist < c.MaisPerto - 2f) { c.MaisPerto = dist; c.EmpacadoHa = 0; }
		else c.EmpacadoHa += dt;

		if (dist <= MathF.Max(passo, 2f) || c.EmpacadoHa >= BillsEWhis.SegundosEmpacado)
		{
			if (dist > 0.01f) npc.Pos = destino;
			npc.Moving = false;
			npc.Correndo = false;
			npc.Ficha.dashing = false;
			c.MaisPerto = float.MaxValue;
			c.EmpacadoHa = 0;
			return true;
		}

		Vec2 rumo = falta * (1f / dist);

		// UM CORPO NO CAMINHO: o passo dirigido nao contorna (ele desliza no eixo livre e para). Parado ha um instante,
		// ele sai de lado -- o rumo ganha uma perna perpendicular ate voltar a chegar mais perto. Cada um desvia pra um
		// lado, pra os dois nao se espelharem um no outro.
		if (c.EmpacadoHa > BillsEWhis.SegundosAteDesviar)
			rumo = (rumo + new Vec2(-rumo.Y, rumo.X) * (c.Quem == QuemFala.Whis ? 1.5f : -1.5f)).Normalized();

		AplicarComando(npc, new Comando { Rumo = rumo, Olhar = rumo, Correndo = correndo }, dt);
		return false;
	}

	/// <summary>
	/// ELE CAIU NA TERRA. A fase vira "em casa" NA HORA e vai pro disco antes de qualquer fala -- um servidor que
	/// caisse no meio da despedida nao pode devolver aos jogadores um Bills de pe na Terra. Depois ele se levanta,
	/// diz o que tem a dizer (as coordenadas, entre elas) e os dois vao embora.
	/// </summary>
	private void DerrotaNaTerra()
	{
		if (_bills.Corpo is not { } b) return;

		string heroi = _players.TryGetValue(b.UltimoAgressor, out ServerPlayer? quem) && EhPessoa(quem) && DivinoDe(quem) == null
			? NomeVisivel(quem) : "";

		_visita.Fase = FaseDaVisita.EmCasa;
		_visita.DiaDaChegada = -1;
		_visita.DerrubadoPor = heroi;
		SalvarBills();

		CalarORoteiro();   // o que ele ainda ia dizer (a chegada, um comentario do Whis) da lugar a despedida
		_cenaDivina = true;
		_desafiantesNaTerra.Clear();
		_caidosNaTerra.Clear();
		ParOuDespertar(_bills, ModoDivino.EmCena);
		DesfazerABrigaNaTerra(b);
		GD.Print($"[server] BILLS FOI DERRUBADO NA TERRA" + (heroi.Length > 0 ? $" por {heroi}" : "") + " -- a casa dele esta aberta");

		(string coordenadas, string mundo) = EnderecoDaCasa();

		Agendar(BillsEWhis.SegundosNoChao, () =>
		{
			if (_bills.Corpo is not { } de) return;
			RestaurarODivino(de);
		});

		double em = BillsEWhis.SegundosNoChao + 1;
		foreach (Fala f in BillsEWhis.FalasDaDerrota)
		{
			Fala linha = f;
			Agendar(em, () => DizerDivino(linha.Quem, BillsEWhis.Preencher(linha.Texto, coordenadas, mundo)));
			em += BillsEWhis.SegundosEntreFalas;
		}

		Agendar(em, () => PartirDaTerra(BillsEWhis.Preencher(
			BillsEWhis.AvisoDaDerrota, coordenadas, mundo, heroi.Length > 0 ? heroi : "alguém")));
	}

	/// <summary>
	/// A VISITA QUE ACABA SEM LUTA: o titulo do Bills ganhou dono (so um admin consegue, com ele na Terra) e nao ha
	/// mais quem derrubar. O Whis, se estiver la, diz onde fica a casa; a fase vira "em casa" do mesmo jeito.
	/// </summary>
	private void EncerrarAVisitaSemLuta()
	{
		_visita.Fase = FaseDaVisita.EmCasa;
		_visita.DiaDaChegada = -1;
		_visita.DerrubadoPor = "";
		SalvarBills();

		(string coordenadas, string mundo) = EnderecoDaCasa();
		CalarORoteiro();
		_cenaDivina = true;
		GD.Print("[server] BILLS: a visita acabou sem luta (o titulo dele tem dono) -- a casa esta aberta");

		DizerDivino(QuemFala.Whis, BillsEWhis.Preencher(BillsEWhis.WhisEncerraAVisita, coordenadas, mundo));
		Agendar(BillsEWhis.SegundosEntreFalas,
				() => PartirDaTerra(BillsEWhis.Preencher(BillsEWhis.AvisoDaVisitaEncerrada, coordenadas, mundo)));
	}

	/// <summary>Os dois saem da Terra, o mundo ouve o endereco e a carta de todo mundo passa a marca-lo.</summary>
	private void PartirDaTerra(string aviso)
	{
		_cenaDivina = false;
		AnunciarNoMundo(aviso);

		// QUEM OUVIU O ANUNCIO JA SABE: a noticia de "quem nao estava la" nao e pra eles.
		ulong casa = CasaAtual()?.Corpo.Seed ?? 0;
		foreach (ServerPlayer p in _players.Values)
			if (EhJogador(p)) p.Ficha.CasaDeBillsOuvida = casa;
		_casaAnunciada = casa;

		GarantirOsDivinos();        // a fase ja e "em casa": os dois saem da Terra agora, e nascem la quando o mundo estiver pronto
		ContarACasaAQuemFalta();
	}

	/// <summary>As coordenadas e o nome do mundo da casa de agora, do jeito que as falas e os anuncios os escrevem.</summary>
	private (string Coordenadas, string Mundo) EnderecoDaCasa() =>
		CasaAtual() is { } casa
			? (BillsEWhis.Coordenadas(casa), NomeDoMundo(casa.Corpo))
			: ("um lugar que não existe mais", "nenhum");

	// =====================================================================
	// 7. A CASA NO FIO, E QUEM NAO ESTAVA LA
	// =====================================================================

	/// <summary>A casa esta REVELADA? So depois de a visita acabar -- antes disso ninguem a conhece, e o pacote nao a leva.</summary>
	private bool CasaRevelada => _visita.Fase == FaseDaVisita.EmCasa || BillsEWhis.CasaVazaDeTeste;

	/// <summary>
	/// CONTA A CASA A QUEM AINDA NAO SABE (de segundo em segundo; so sai pacote quando a resposta muda pra aquele
	/// jogador): e o que faz a carta estelar de todo mundo marcar o planeta, e e por aqui que "quem nao estava la"
	/// fica sabendo -- o login recebe o pacote e, uma vez por personagem, a noticia por escrito.
	///
	/// A CASA PODE MUDAR DE LUGAR: se o planeta deles for destruido, a casa passa a ser o seguinte da lista -- os
	/// corpos renascem la pelo <see cref="GarantirOsDivinos"/>, e o mundo e avisado aqui.
	/// </summary>
	private void ContarACasaAQuemFalta()
	{
		CasaDeBills? casa = CasaRevelada ? CasaAtual() : null;
		ulong semente = casa?.Corpo.Seed ?? 0;

		if (_visita.Fase == FaseDaVisita.EmCasa && semente != 0 && _casaAnunciada != semente && !_cenaDivina)
		{
			if (_casaAnunciada != 0)
			{
				AnunciarNoMundo(BillsEWhis.Preencher(BillsEWhis.AvisoDaMudanca, BillsEWhis.Coordenadas(casa!.Value),
													 NomeDoMundo(casa.Value.Corpo)));
				// QUEM OUVIU O ANUNCIO JA SABE (a mesma regra da partida da Terra).
				foreach (ServerPlayer p in _players.Values)
					if (EhJogador(p)) p.Ficha.CasaDeBillsOuvida = semente;
			}
			_casaAnunciada = semente;
		}

		foreach (ServerPlayer pl in _players.Values)
		{
			if (!EhJogador(pl)) continue;

			if (!_casaVistaPor.TryGetValue(pl.Id, out (ServerPlayer Quem, ulong Casa) visto)
				|| !ReferenceEquals(visto.Quem, pl) || visto.Casa != semente)
			{
				_casaVistaPor[pl.Id] = (pl, semente);
				MandarACasaDeBills(pl, casa);
			}

			// A NOTICIA, UMA VEZ POR PERSONAGEM (e de novo se a casa mudar): quem estava online ja foi marcado.
			if (casa is { } c && _visita.Fase == FaseDaVisita.EmCasa && !_cenaDivina
				&& pl.Ficha.CasaDeBillsOuvida != semente)
			{
				pl.Ficha.CasaDeBillsOuvida = semente;
				Avisar(pl, BillsEWhis.Preencher(BillsEWhis.NoticiaDaCasa, BillsEWhis.Coordenadas(c), NomeDoMundo(c.Corpo)));
			}
		}

		if (_casaVistaPor.Count > _players.Count)
			foreach (int id in _casaVistaPor.Keys.ToList())
				if (!_players.ContainsKey(id)) _casaVistaPor.Remove(id);
	}

	/// <summary>
	/// `S2C.CasaDeBills`: `bool revelada` + (so se revelada) `int sx`, `int sy`, `byte orbita`, `ulong semente do
	/// mundo`. NENHUM numero de poder -- e, antes da revelacao, nenhum endereco.
	/// </summary>
	private static void MandarACasaDeBills(ServerPlayer pl, CasaDeBills? casa)
	{
		var w = Protocol.Begin(Protocol.S2C.CasaDeBills);
		w.Put(casa != null);
		if (casa is { } c)
		{
			w.Put(c.Sx);
			w.Put(c.Sy);
			w.Put((byte)c.K);
			w.Put(c.Corpo.Seed);
		}
		EscutaDeBills?.Add((pl.Id, w.CopyData()));
		pl.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>Quem ja ouviu o rumo NESTA estada (o jogador e o mundo em que o ouviu). Sair do mundo e voltar ouve de novo.</summary>
	private readonly Dictionary<int, (ServerPlayer Quem, ulong Zona)> _cientesDoRumo = [];

	/// <summary>DEFEITO INJETADO (bancada `--billsteste`): ninguem ouve o rumo ao chegar -- "eles estao aqui", sem dizer onde. Falso em jogo, sempre.</summary>
	internal bool SemRumoAoChegarDeTeste;

	/// <summary>
	/// O RUMO, A QUEM CHEGA no mundo em que eles estao -- uma vez por chegada, de segundo em segundo. O anuncio do
	/// pouso so alcanca quem estava online naquele instante; quem chega depois (e a Terra e onde os novatos nascem)
	/// nao tem como saber pra que lado de um mapa de quinhentos tiles ele cochila. Na casa vale igual: o posto deles
	/// fica onde houver clareira, que pode ser a vinte tiles do pouso.
	/// </summary>
	private void DizerORumoAQuemChega()
	{
		ServerPlayer? ancora = _bills.Corpo ?? _whis.Corpo;
		if (ancora == null || _cenaDivina || _visita.Fase is not (FaseDaVisita.NaTerra or FaseDaVisita.EmCasa))
		{
			if (ancora == null && _cientesDoRumo.Count > 0) _cientesDoRumo.Clear();
			return;
		}

		ulong zona = ancora.Zone.Hash;
		string frase = _bills.Corpo == null ? BillsEWhis.RumoDoWhis
			: _visita.Fase == FaseDaVisita.NaTerra ? BillsEWhis.RumoNaTerra
			: _whis.Corpo == null ? BillsEWhis.RumoDoBills
			: BillsEWhis.RumoDosDois;
		foreach (ServerPlayer pl in ZoneList(zona))
		{
			if (!EhJogador(pl)) continue;
			if (_cientesDoRumo.TryGetValue(pl.Id, out (ServerPlayer Quem, ulong Zona) visto)
				&& ReferenceEquals(visto.Quem, pl) && visto.Zona == zona) continue;

			_cientesDoRumo[pl.Id] = (pl, zona);
			if (!SemRumoAoChegarDeTeste) Avisar(pl, frase.Replace("{rumo}", RumoDe(pl.Pos, ancora.Pos)));
		}

		// QUEM SAIU DO MUNDO (ou do jogo) esquece: voltando, ouve de novo.
		if (_cientesDoRumo.Count > 0)
			foreach (int id in _cientesDoRumo.Keys.ToList())
				if (!_players.TryGetValue(id, out ServerPlayer? p) || !ReferenceEquals(p, _cientesDoRumo[id].Quem) || p.Zone.Hash != zona)
					_cientesDoRumo.Remove(id);
	}

	/// <summary>
	/// OS DOIS RECEBEM A VISITA: parados em casa, cada um diz alguma coisa de vez em quando a quem chega perto. So
	/// enfeite -- mas e o que faz dois sprites parados serem o Bills e o Whis.
	/// </summary>
	private void ReceberAsVisitas()
	{
		if (_visita.Fase != FaseDaVisita.EmCasa || _cenaDivina) return;
		Receber(_whis);
		Receber(_bills);

		void Receber(CorpoDivino c)
		{
			if (c.Corpo is not { } npc || c.Modo != ModoDivino.Parado || _relogioDivino < c.ProximaRecepcao) return;
			if (c == _whis && _whisAssiste) return;   // assistindo a uma luta do Bills ele ja esta falando -- de comida

			float raio = BillsEWhis.TilesDaRecepcao * ZoneCollision.TileSize;
			bool temVisita = false;
			foreach (ServerPlayer p in ZoneList(npc.Zone.Hash))
				if (EhJogador(p) && !p.Ficha.dead && (p.Pos - npc.Pos).Length <= raio) { temVisita = true; break; }
			if (!temVisita) return;

			c.ProximaRecepcao = _relogioDivino + BillsEWhis.SegundosEntreRecepcoes;
			if (c.Quem == QuemFala.Whis) DizerDivino(QuemFala.Whis, Sortear(BillsEWhis.WhisRecebe));
			else DizerDivino(QuemFala.Bills, BillsEWhis.BillsDorme, Protocol.Fala.Emote);
		}
	}

	// =====================================================================
	// 8. O TRAJE DE QUEM GANHA O TITULO
	// =====================================================================

	/// <summary>DEFEITO INJETADO (bancada `--billsteste`): o traje e entregue de novo a cada reconciliacao. Falso em jogo, sempre.</summary>
	internal bool TrajeTodaVezDeTeste;

	/// <summary>
	/// O TRAJE CHEGA COM O TITULO -- "players q virarem deus da destruicao tb vao ganhar ela de graca".
	///
	/// Pendurado na `ReconciliarDadiva`, que e o lugar unico por onde todo caminho de cargo passa (duelo entre
	/// jogadores, outorga de admin, vencer o Bills) e que roda tambem no login e de segundo em segundo: e assim
	/// que quem JA era o Deus no dia em que isto entrou no jogo recebe o dele ao entrar. UMA vez por personagem
	/// (`Fighter.TrajeDoDeusRecebido`), e a peca fica com ele quando o titulo passa -- e roupa, e nao poder; quem
	/// leva o poder embora e o resto da reconciliacao.
	///
	/// Com a mochila cheia nada e marcado: o tique seguinte tenta de novo, ate caber.
	/// </summary>
	private void ReconciliarOTrajeDoDeus(ServerPlayer pl)
	{
		if (pl.Ficha.TrajeDoDeusRecebido && !TrajeTodaVezDeTeste) return;
		if (!string.Equals(CargoDe(pl.Conta), BillsEWhis.CargoDoBills, StringComparison.OrdinalIgnoreCase)) return;

		// O ID E O DA PECA COMO ELA E VESTIDA (`RoupaGuardada.De`, pelo caminho da folha): o traje mora na pasta de
		// armaduras, e desde 2026-10-12 a peca de la tem prefixo proprio na mochila (`Armadura|`). Entregue com o id de
		// roupa comum ela se vestia, mas voltava do corpo com OUTRO id -- a mesma peca virando duas coisas na mochila.
		if (_visual?.Peca(BillsEWhis.Traje) is not { } folha) return;   // a arte nao esta no catalogo deste servidor: nao ha o que entregar
		string item = RoupaGuardada.De(new Jandirus.Core.Appearance.PecaDeRoupa(folha, null)).Id;
		if (CatalogoDeItens.Get(item) == null) return;
		if (pl.Mochila.Guardar(item) != 0) return;

		pl.Ficha.TrajeDoDeusRecebido = true;
		MandarMochila(pl);
		Avisar(pl, "o traje do Deus da Destruição chega às suas mãos com o título. Está na sua mochila: vista quando quiser.");
		GD.Print($"[server] {pl.Name} recebeu o traje do Deus da Destruicao");
	}

	// =====================================================================
	// 9. A MAO DO ADMIN -- pra testar sem esperar um mes
	// =====================================================================

	/// <summary>
	/// `admin_bills &lt;o que&gt;`: `estado` (onde a historia esta), `avancar` (o passo seguinte dela: Boo "cai", o mes
	/// "passa", ele "e derrubado"), `casa` (salta pra orbita da casa dele; so do espaco), `aclimatar` (a maestria de
	/// gravidade do admin sobe ate a da casa) e `reiniciar` (a historia volta a dormir). Nenhum deles mexe em titulo
	/// de ninguem.
	/// </summary>
	private void AdminBills(ServerPlayer adm, string arg)
	{
		switch (arg.Trim().ToLowerInvariant())
		{
			case "avancar":
				switch (_visita.Fase)
				{
					case FaseDaVisita.Dormindo:
						_visita.Fase = FaseDaVisita.ACaminho;
						_visita.DiaDaChegada = DiaDoMundo + (BillsEWhis.EsperaDeTeste >= 0 ? BillsEWhis.EsperaDeTeste : BillsEWhis.DiasAteAVisita);
						SalvarBills();
						AnunciarNoMundo(BillsEWhis.AvisoDoDespertar);
						break;
					case FaseDaVisita.ACaminho:
						_visita.DiaDaChegada = DiaDoMundo;   // o mes "passou": o proximo passo do calendario o pousa
						SalvarBills();
						break;
					case FaseDaVisita.NaTerra:
						// (2026-11-27, o pedido 260) A QUEDA PELO COMANDO NAO E CREDITADA A NINGUEM: o agressor guardado e ZERADO. Era o id do
						// admin, e o mundo inteiro lia o anuncio da derrota com o nome do personagem dele. ZERADO, e nao deixado como
						// esta: o campo guarda quem bateu por ultimo (mesmo longe, ou morto), e esse jogador levaria o credito de uma
						// queda que foi do comando. Sem agressor o anuncio sai na forma sem nome que o jogo ja tinha (a de quando quem
						// o derruba nao e gente). O dono, perguntado se o "`/bills avancar`: anuncia 'BILLS FOI DERRUBADO por Fulano'"
						// passa a sair sem o nome: *"Sim, sem o nome"*.
						// O JOGO DE ANTES, medido em 2026-11-27 (a `--billsteste`, as reguas novas sobre o jogo intocado): a visita guardou
						// "derrubado por Fulano" (o personagem do admin), e o mundo inteiro leu "BILLS FOI DERRUBADO NA TERRA por Fulano!".
						if (_bills.Corpo is { } b && !_cenaDivina) { b.UltimoAgressor = 0; b.Combate.Nocautear(BillsEWhis.SegundosNoChao * 4); }
						else if (!_cenaDivina) EncerrarAVisitaSemLuta();
						break;
				}
				Avisar(adm, $"[admin] Bills: {DescricaoDaVisita()}");
				break;

			case "casa":
				AdminIrParaACasaDeBills(adm);
				break;

			// A GRAVIDADE DA CASA E A REGRA DO DONO ("gravidade altissima"), e ela esmaga quem pousa sem a maestria:
			// sem isto o admin nao teria como conferir a casa com um personagem de teste.
			case "aclimatar":
				if (CasaAtual() is not { } la) { Avisar(adm, "[admin] este universo nao tem casa pro Bills (nenhum mundo gerado na regiao)."); break; }
				if (adm.Ficha.GravMastered < la.Gravidade)
				{
					adm.Ficha.GravMastered = la.Gravidade;
					AplicarGravidade(adm);
				}
				Avisar(adm, $"[admin] a sua maestria de gravidade e {adm.Ficha.GravMastered:0}x (a casa do Bills pesa {la.Gravidade:0}x).");
				break;

			case "reiniciar":
				ZerarBills();
				SalvarBills();
				Avisar(adm, "[admin] Bills: a historia voltou a dormir (a saga de Boo, se ja foi vencida, o acorda de novo no proximo segundo).");
				break;

			default:
				Avisar(adm, $"[admin] Bills: {DescricaoDaVisita()}");
				break;
		}
	}

	private string DescricaoDaVisita()
	{
		(string coordenadas, string mundo) = EnderecoDaCasa();
		string fase = _visita.Fase switch
		{
			FaseDaVisita.Dormindo => "dormindo (espera a saga de Boo ser vencida)",
			FaseDaVisita.ACaminho => $"a caminho -- pousa na Terra no dia {_visita.DiaDaChegada} (hoje e o dia {DiaDoMundo})",
			FaseDaVisita.NaTerra => "na Terra, esperando quem o derrube",
			_ => "em casa",
		};
		return $"{fase} | Bills {(BillsExiste ? "existe" : "nao existe (o titulo dele tem dono)")}"
			 + $"{(_bills.Corpo != null ? $" [{_bills.Modo}]" : "")}, Whis {(WhisExiste ? "existe" : "nao existe (ha um Anjo)")}"
			 + $" | casa: {coordenadas} ({mundo})";
	}

	/// <summary>
	/// Salta pra ORBITA da casa do Bills -- so do espaco, e sem pousar: e o molde do "Ir Para O Mundo Divino" (um
	/// verb de admin que troca de zona sozinho larga no vacuo quem o dispara do chao). Encostar no disco pousa pelo
	/// caminho de verdade.
	/// </summary>
	private void AdminIrParaACasaDeBills(ServerPlayer adm)
	{
		if (!Espaco.EhEspaco(adm.Zone)) { Avisar(adm, "[admin] decole primeiro: este salto so sai do espaco."); return; }
		if (CasaAtual() is not { } casa) { Avisar(adm, "[admin] este universo nao tem casa pro Bills (nenhum mundo gerado na regiao)."); return; }

		MoveToZone(adm.Id, ZonaDoEspaco, Espaco.PontoDeDecolagem(casa.Corpo));
		adm.ChunkAtual = ChunkId.De(adm.Pos);
		MandarVizinhanca(adm);
		Avisar(adm, $"[admin] orbita de {NomeDoMundo(casa.Corpo)} ({BillsEWhis.Coordenadas(casa)}), gravidade {casa.Gravidade:0}x "
				  + $"(a sua maestria: {adm.Ficha.GravMastered:0}x). Encoste no disco pra pousar.");
	}
}
