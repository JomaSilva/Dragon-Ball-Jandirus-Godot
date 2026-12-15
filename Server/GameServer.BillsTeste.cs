using System.Text.Json;
using Godot;
using Jandirus.Core.Ai;
using Jandirus.Core.Combat;
using Jandirus.Core.Forms;
using Jandirus.Core.Items;
using Jandirus.Core.Npc;
using Jandirus.Core.Ranks;
using Jandirus.Core.Stats;
using Jandirus.Core.Tech;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// BANCADA DE BILLS E WHIS (`--billsteste`) -- a historia inteira, do dia em que Boo cai ao titulo, pelo codigo de
/// producao: o tique (`TickDeBills`), o despacho de verbs da tecla E (`ComandoDeInteracao`), o funil de derrota
/// (`AoPerderALuta`), a reconciliacao de cargo (`ReconciliarDadiva`) e o motor das disciplinas.
///
///     Godot --headless --host --rede 8330 --billsteste --raca Saiyan --conta bancada_bills --nome Fulano
///
/// Roda UMA vez, no primeiro tique em que ha um jogador de verdade (o host): varias regras daqui perguntam
/// "isto e um jogador?" (a noticia da casa, o menu apontado), e num `--server` sem login nao ha quem responda sim.
///
/// CADA REGRA TEM O SEU CONTRA-EXEMPLO: um defeito injetado (os `...DeTeste` de `BillsEWhis` e deste servidor)
/// que a mesma afirmacao tem de REPROVAR. O que a bancada mexe -- a fase, os tronos, a saga de Boo, o relogio do
/// ceu, a ficha do host, os arquivos -- e fotografado na entrada e devolvido no `finally`.
/// </summary>
public partial class GameServer
{
	private static readonly bool BillsDeTeste = Array.IndexOf(OS.GetCmdlineArgs(), "--billsteste") >= 0;
	private bool _billsTestou;

	/// <summary>A faixa de ids dos corpos forjados por esta bancada.</summary>
	private const int IdBaseDoBillsDeTeste = 96_600;

	private int _bwOk, _bwFalhou, _bwCorpos;

	/// <summary>Chamado do <see cref="TickDeBills"/>: roda UMA vez, no primeiro tique em que ha um jogador de verdade.</summary>
	private void DispararABancadaDoBills()
	{
		if (_billsTestou || Jogadores.FirstOrDefault() is not { } host) return;
		_billsTestou = true;
		RodarBancadaDoBills(host);
	}

	private void AfirmarBw(string oque, bool passou, string detalhe = "")
	{
		if (passou) { _bwOk++; GD.Print($"[bills]   OK    {oque}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); return; }
		_bwFalhou++;
		GD.PrintErr($"[bills]   FALHA {oque}   [{detalhe}]");
	}

	/// <summary>Tantos segundos de mundo PRO SISTEMA, pelo tique de producao (30 por segundo).</summary>
	private void BwPassar(double segundos)
	{
		int n = Math.Max(1, (int)Math.Round(segundos / Protocol.TickSeconds));
		for (int i = 0; i < n; i++) TickDeBills(Protocol.TickSeconds);
	}

	/// <summary>Um dia in-game, pela manivela do ceu -- a mesma das sagas -- e um segundo de tique pra o calendario ler.</summary>
	private void BwUmDia()
	{
		_adiantoDoCeu += Ceu.SegundosPorDia;
		BwPassar(1);
	}

	private ServerPlayer BwForjar(string nome, string raca, ZoneKey zona, Vec2 onde, double bp, List<ServerPlayer> forjados)
	{
		var novo = new ServerPlayer
		{
			Id = IdBaseDoBillsDeTeste + _bwCorpos++,
			Peer = null,
			Name = nome,
			Race = raca,
			Genero = "Male",
			Idade = 25,
			Zone = zona,
			Pos = onde,
			Conta = $"bancada_bills_{(char)('a' + _bwCorpos)}",
			Slot = 0,
			LastInputMs = NowMs(),
			Ficha = new Fighter { Race = raca, BP = bp },
			Livro = new Jandirus.Core.Skills.SkillBook(),
			Knockback = false,
		};
		novo.Ficha.Class = "Normal";
		PorNoMundo(novo);
		novo.Ficha.Ki = novo.Ficha.MaxKi;
		novo.Ficha.Tick(agoraMs: NowMs());
		forjados.Add(novo);
		return novo;
	}

	private void BwRecolher(ServerPlayer corpo)
	{
		corpo.Peer = null;
		_npcsPraTirar.Remove(corpo);
		EsquecerTecnicas(corpo.Id);
		_players.Remove(corpo.Id);
		ZoneList(corpo.Zone.Hash).Remove(corpo);
	}

	/// <summary>Leva um corpo pra outra zona sem mandar pacote de troca de zona ao cliente dele (a tela do host fica onde esta).</summary>
	private void BwLevar(ServerPlayer corpo, ZoneKey zona, Vec2 onde)
	{
		LiteNetLib.NetPeer? tela = corpo.Peer;
		corpo.Peer = null;
		if (corpo.Zone.Equals(zona)) corpo.Pos = onde;
		else MoveToZone(corpo.Id, zona, onde);
		corpo.Peer = tela;
	}

	private static bool BwContem(byte[] onde, byte[] oQue)
	{
		if (oQue.Length == 0) return false;
		for (int i = 0; i + oQue.Length <= onde.Length; i++)
			if (onde.AsSpan(i, oQue.Length).SequenceEqual(oQue)) return true;
		return false;
	}

	/// <summary>O numero lido esta a menos de `folga` (fracao) do esperado?</summary>
	private static bool BwPerto(double lido, double esperado, double folga) => Math.Abs(lido - esperado) <= Math.Abs(esperado) * folga;

	/// <summary>
	/// (2026-10-23) O QUE O JOGADOR LE DELES -- pelas funcoes de producao (`SentidosDe`, a lista das abas Scan e Sense), e nao por
	/// conta da bancada: um corpo de SCOUTER ligado e um de SENSE com o ki divino desperto, os dois a tres tiles do Bills. Devolve a
	/// presenca de cada um dos dois na lista de cada leitor (nula = nao aparece) e o poder contra o qual o Sense compara
	/// (`PoderQueSeCompara`). Os dois leitores saem do mundo antes de voltar.
	/// </summary>
	private (Protocol.PresencaState? BillsNoScan, Protocol.PresencaState? WhisNoScan, Protocol.PresencaState? BillsNoSense,
			 Protocol.PresencaState? WhisNoSense, double PoderDeQuemSente) BwOQueSeLeDeles(ServerPlayer b, ServerPlayer? w, List<ServerPlayer> forjados)
	{
		const float T = ZoneCollision.TileSize;
		ServerPlayer vidro = BwForjar("Vidro", "Human", b.Zone, b.Pos + new Vec2(0, 3 * T), 1e9, forjados);
		ServerPlayer vidente = BwForjar("Vidente", "Human", b.Zone, b.Pos + new Vec2(T, 3 * T), 1e9, forjados);
		try
		{
			vidro.PoderesConcedidos |= Protocol.Poder.Scouter;
			AplicarPoderes(vidro);
			vidente.PoderesConcedidos |= Protocol.Poder.Sense;
			AplicarPoderes(vidente);
			vidente.Ficha.godki = new GodKiState { awakened = true, mastery = 100 };
			vidro.Ficha.GravMastered = vidente.Ficha.GravMastered = 500;
			List<Protocol.PresencaState> scan = SentidosDe(vidro).Lista, sense = SentidosDe(vidente).Lista;
			return (Acha(scan, b), w == null ? null : Acha(scan, w), Acha(sense, b), w == null ? null : Acha(sense, w), PoderQueSeCompara(vidente));
		}
		finally
		{
			foreach (ServerPlayer x in (ServerPlayer[])[vidro, vidente]) { BwRecolher(x); forjados.Remove(x); }
		}
	}

	/// <summary>Le a fase da visita DIRETO DO ARQUIVO (a memoria provaria so que alguem escreveu num campo). Nulo sem arquivo.</summary>
	private FaseDaVisita? BwFaseNoDisco()
	{
		try
		{
			if (!System.IO.File.Exists(CaminhoDaVisita)) return null;
			return JsonSerializer.Deserialize<EstadoDaVisita>(System.IO.File.ReadAllText(CaminhoDaVisita),
				new JsonSerializerOptions { IncludeFields = true })?.Fase;
		}
		catch { return null; }
	}

	/// <summary>O ultimo `S2C.CasaDeBills` que este jogador recebeu, aberto. Nulo se nenhum.</summary>
	private static (bool Revelada, int Sx, int Sy, int K, ulong Seed, int Bytes)? BwUltimaCasa(int para)
	{
		if (EscutaDeBills == null) return null;
		for (int i = EscutaDeBills.Count - 1; i >= 0; i--)
		{
			(int quem, byte[] fio) = EscutaDeBills[i];
			if (quem != para || fio.Length == 0 || fio[0] != (byte)Protocol.S2C.CasaDeBills) continue;
			var r = new NetDataReader(fio);
			r.GetByte();
			bool revelada = r.GetBool();
			return revelada
				? (true, r.GetInt(), r.GetInt(), r.GetByte(), r.GetULong(), fio.Length)
				: (false, 0, 0, 0, 0UL, fio.Length);
		}
		return null;
	}

	/// <summary>O ultimo `S2C.DivinoPerto` que este jogador recebeu, aberto. Nulo se nenhum.</summary>
	private static (int Corpo, string Tipo, string Nome)? BwUltimoApontado(int para)
	{
		if (EscutaDeBills == null) return null;
		for (int i = EscutaDeBills.Count - 1; i >= 0; i--)
		{
			(int quem, byte[] fio) = EscutaDeBills[i];
			if (quem != para || fio.Length == 0 || fio[0] != (byte)Protocol.S2C.DivinoPerto) continue;
			var r = new NetDataReader(fio);
			r.GetByte();
			return (r.GetInt(), r.GetString(), r.GetString());
		}
		return null;
	}

	private void RodarBancadaDoBills(ServerPlayer pl)
	{
		_bwOk = _bwFalhou = _bwCorpos = 0;
		GD.Print("[bills] ================ BILLS E WHIS: A VISITA, A CASA, O TREINO E O TITULO (dono, 2026-10-11) ================");

		// ---------------------------------------------------------------- a foto do que vai ser mexido
		Fighter f = pl.Ficha;
		ZoneKey zonaGuardada = pl.Zone;
		Vec2 posGuardada = pl.Pos;
		ChunkId chunkGuardada = pl.ChunkAtual;
		string origemGuardada = pl.PlanetaDeOrigem;
		double bpGuardado = f.BP, kiGuardado = f.Ki, vigorGuardado = f.stamina, gravidadeGuardada = f.GravMastered;
		GodKiState? godkiGuardado = f.godki;
		double zenkaiGuardado = f.zenkaiGuardado;
		bool trajeGuardado = f.TrajeDoDeusRecebido, letalGuardado = pl.Combate.Letal, knockbackGuardado = pl.Knockback;
		ulong casaOuvidaGuardada = f.CasaDeBillsOuvida;
		bool mortoGuardado = f.dead, koGuardado = f.KO;
		string formaGuardada = pl.Forma.Atual;
		var liberadasGuardadas = new HashSet<int>(pl.Forma.Liberadas);
		var estreiasGuardadas = new HashSet<int>(pl.Forma.EstreiaVista);
		var uiGuardado = (pl.UltraInstinct.Aprendida, pl.UltraInstinct.Real, pl.UltraInstinct.Atual, pl.UltraInstinct.Ligada);
		var ueGuardado = (pl.PoderDaDestruicao.Aprendida, pl.PoderDaDestruicao.Real, pl.PoderDaDestruicao.Atual, pl.PoderDaDestruicao.Ligada);
		TipoDeDisciplina? disciplinaGuardada = pl.Disciplina;
		var mochilaGuardada = pl.Mochila.Pilhas.ToList();
		var roupaGuardada = pl.Visual.Roupa.ToList();
		var chefesGuardados = new HashSet<string>(pl.ChefesVistos);

		EstadoDaVisita visitaGuardada = _visita;
		bool tinhaArquivo = System.IO.File.Exists(CaminhoDaVisita);
		var tronosGuardados = new Dictionary<string, string>(_tronos, StringComparer.OrdinalIgnoreCase);
		byte[]? tituloGuardado = System.IO.File.Exists(ArquivoDoTitulo) ? System.IO.File.ReadAllBytes(ArquivoDoTitulo) : null;
		double ceuGuardado = _adiantoDoCeu, relogioGuardado = _relogioDivino;
		long paredeGuardada = AdiantoDoRelogioDeTeste;
		_bwRelogioBase = paredeGuardada;
		_bwAndado = 0;
		_bwCorredor = null;
		int esperaGuardada = BillsEWhis.EsperaDeTeste;
		EstadoDoElo? boo = _sagas.Do(BillsEWhis.SagaQueOAcorda);
		FaseDaSaga booGuardado = boo?.Fase ?? FaseDaSaga.Adormecida;

		List<(int Para, byte[] Fio)>? escutaAntes = EscutaDeBills;
		List<string>? sagasAntes = EscutaDasSagas, avisosAntes = EscutaDeAvisos;
		var falasAntes = EscutaDeFalas;
		var anunciosAntes = EscutaDeAnuncios;
		var efeitosAntes = EscutaDeEfeitos;
		EscutaDeBills = [];
		EscutaDasSagas = [];
		EscutaDeFalas = [];
		var forjados = new List<ServerPlayer>();

		try
		{
			AfirmarBw("PRECONDICAO: o host tem dono na tela, e a cadeia de sagas tem o elo de Boo",
					  EhJogador(pl) && boo != null, $"jogador={EhJogador(pl)} boo={(boo != null)}");
			if (boo == null) return;
			if (f.dead || f.KO) pl.Combate.Reviver();
			pl.Knockback = false;

			// O MUNDO DA BANCADA COMECA DO ZERO: historia adormecida, os dois tronos vagos, o mes de verdade.
			CarregarBills();
			_visita = new EstadoDaVisita();
			_tronos.Remove(BillsEWhis.CargoDoBills);
			_tronos.Remove(BillsEWhis.CargoDoWhis);
			BillsEWhis.EsperaDeTeste = -1;
			boo.Fase = FaseDaSaga.EmCurso;

			BwAsContasPuras();
			BwOKitNoCerebro(pl);
			BwALinhaDoTempo(pl, boo);
			BwALutaNaTerra(pl, forjados);
			BwOKitNaTerra(forjados);
			BwOWhisNaTerra(forjados);
			BwATerraQueAcompanha(forjados);
			BwOPedido176(pl);
			BwOPedido181();   // (2026-10-30) as bolas de ki do Bills
			CasaDeBills? casa = BwADerrota(pl);
			if (casa is not { } c) return;

			ZoneKey? zonaDaCasa = MundoDaCasaProntoDeTeste(c.Corpo);
			AfirmarBw($"(montagem) o mundo da casa nasceu no servidor: {c.Corpo.Nome}, gravidade {c.Gravidade:0}x, {BillsEWhis.Coordenadas(c)}",
					  zonaDaCasa != null);
			if (zonaDaCasa is not { } zona) return;

			BwACasa(pl, c, zona);
			BwACasaDestruida(pl, c, zona);
			BwQuemExiste(pl);
			BwAVisitaSemOBills(pl);
			BwOMenu(pl, zona, forjados);
			BwOTreinoComOWhis(pl, zona, forjados);
			BwAMaestria(pl, zona);
			BwOTreinoComOBills(pl, zona);
			BwOTreinoDeHoje(pl, zona);
			BwOKitEmCasa(pl, zona, forjados);
			BwODesafio(pl, zona, forjados);
			BwNenhumPoderNoFio(pl, zona);
			BwALimpezaEAMaoDoAdmin(pl);

			AfirmarBw("a bancada chegou ao fim (sem esta linha, abortar no meio reportaria '0 falhas')", true);
		}
		catch (Exception e)
		{
			AfirmarBw($"a bancada rodou inteira (estourou: {e.Message})", false, e.StackTrace ?? "");
		}
		finally
		{
			BillsEWhis.ExisteSempreDeTeste = BillsEWhis.TreinoSemMultiploDeTeste = BillsEWhis.TreinoNaoAceleraDeTeste = false;
			BillsEWhis.InstintoQueCansaDeTeste = BillsEWhis.InstintoComFormaDeTeste = BillsEWhis.TreinoEhDerrotaDeTeste = false;
			BillsEWhis.AulaComCercaDeTeste = BillsEWhis.TreinoRendeOComumDeTeste = BillsEWhis.TreinoNaoEnsinaDeTeste = false;
			BillsEWhis.WhisAgressivoDeTeste = BillsEWhis.KiDivinoFinitoDeTeste = BillsEWhis.DivinoSaiDoPlanetaDeTeste = false;
			BillsEWhis.MenuSemValidacaoDeTeste = BillsEWhis.CasaVazaDeTeste = BillsEWhis.DesafioSemFuryDeTeste = false;
			BillsEWhis.FracaoDeTeste = 0;
			BillsEWhis.WhisNoTrilhaoDeTeste = BillsEWhis.FuryDoCatalogoDeTeste = BillsEWhis.FuryDoBillsPraTodosDeTeste = false;
			BillsEWhis.EsperaDeTeste = esperaGuardada;
			PoderNoFioDeBillsDeTeste = false;
			TrajeTodaVezDeTeste = false;
			RoteiroNaoSeCalaDeTeste = PostoDoWhisPeloPontoLivreDeTeste = PostoSemClareiraDeTeste = SemRumoAoChegarDeTeste = false;
			SaidaSoDePertoDeTeste = BichoAcordaOBillsDeTeste = BillsEWhis.FimSemFolegoDeTeste = false;
			BillsEWhis.HakaiDesligadoDeTeste = BillsEWhis.SemKitNaTerraDeTeste = BillsEWhis.FuryNaTerraDeTeste = BillsEWhis.KitNoTreinoDeTeste = false;
			BillsEWhis.TerraSemAcompanharDeTeste = BillsEWhis.TerraSemSatisfacaoDeTeste = BillsEWhis.DesafioSemViradaDeTeste = false;
			BillsEWhis.SatisfazerEmDeTeste = 0;
			BillsEWhis.WhisColadoNaLutaDeTeste = BillsEWhis.WhisNaoVoltaDeTeste = BillsEWhis.WhisTocavelNaLutaDeTeste = false;
			BillsEWhis.WhisCaladoDeTeste = BillsEWhis.WhisRepeteDeTeste = BillsEWhis.BillsVoltaNumPassoDeTeste = false;
			AdiantoDoRelogioDeTeste = paredeGuardada;
			EscutaDeBills = escutaAntes;
			EscutaDasSagas = sagasAntes;
			EscutaDeAvisos = avisosAntes;
			EscutaDeFalas = falasAntes;
			EscutaDeAnuncios = anunciosAntes;
			EscutaDeEfeitos = efeitosAntes;

			try
			{
				// OS DOIS SAEM DO MUNDO E A HISTORIA VOLTA COMO ESTAVA (na memoria e no disco).
				ZerarBills();
				_visita = visitaGuardada;
				_relogioDivino = relogioGuardado;
				if (tinhaArquivo) SalvarBills();
				else try { System.IO.File.Delete(CaminhoDaVisita); } catch { /* a pasta e da bancada */ }

				foreach (ServerPlayer corpo in forjados) BwRecolher(corpo);

				_tronos.Clear();
				foreach ((string cargo, string dono) in tronosGuardados) _tronos[cargo] = dono;
				SalvarCargos();
				// O RELOGIO DO TITULO (carencia, tarefas) volta do que estava no disco: coroar e destituir o zeraram.
				try
				{
					if (tituloGuardado != null) System.IO.File.WriteAllBytes(ArquivoDoTitulo, tituloGuardado);
					else if (System.IO.File.Exists(ArquivoDoTitulo)) System.IO.File.Delete(ArquivoDoTitulo);
				}
				catch { /* a pasta e da bancada */ }
				CarregarTitulo();
				if (boo != null) boo.Fase = booGuardado;
				_adiantoDoCeu = ceuGuardado;

				// O HOST VOLTA COMO ESTAVA: a ficha, as disciplinas, a mochila, a forma, o lugar.
				pl.Combate.Curar();
				f.BP = bpGuardado;
				f.GravMastered = gravidadeGuardada;
				f.godki = godkiGuardado;
				f.zenkaiGuardado = zenkaiGuardado;
				f.TrajeDoDeusRecebido = trajeGuardado;
				f.CasaDeBillsOuvida = casaOuvidaGuardada;
				f.dead = mortoGuardado;
				f.KO = koGuardado;
				pl.Combate.Letal = letalGuardado;
				pl.Knockback = knockbackGuardado;
				(pl.UltraInstinct.Aprendida, pl.UltraInstinct.Real, pl.UltraInstinct.Atual, pl.UltraInstinct.Ligada) = uiGuardado;
				(pl.PoderDaDestruicao.Aprendida, pl.PoderDaDestruicao.Real, pl.PoderDaDestruicao.Atual, pl.PoderDaDestruicao.Ligada) = ueGuardado;
				pl.Disciplina = disciplinaGuardada;
				AplicarDisciplina(pl);
				pl.Mochila.Pilhas.Clear();
				pl.Mochila.Pilhas.AddRange(mochilaGuardada);
				pl.Visual.Roupa.Clear();
				pl.Visual.Roupa.AddRange(roupaGuardada);
				pl.ChefesVistos = chefesGuardados;
				pl.Forma.Entrar(formaGuardada);
				pl.Forma.Liberadas = liberadasGuardadas;
				pl.Forma.EstreiaVista = estreiasGuardadas;
				pl.CenaSegundos = 0;
				AplicarForma(pl);

				if (!pl.Zone.Equals(zonaGuardada)) BwLevar(pl, zonaGuardada, posGuardada);
				else pl.Pos = posGuardada;
				pl.ChunkAtual = chunkGuardada;
				pl.PlanetaDeOrigem = origemGuardada;
				f.Tick(agoraMs: NowMs());
				f.Ki = Math.Min(kiGuardado, f.MaxKi);
				f.stamina = Math.Min(vigorGuardado, f.maxstamina);
				pl.Combate.SincronizarVida();
				ReconciliarDadiva(pl);
			}
			finally
			{
				GD.Print($"[bills] ================ {_bwOk} OK, {_bwFalhou} FALHA(S) ================");
			}
		}
	}

	// =====================================================================
	// 0) AS CONTAS PURAS -- os numeros do dono, a casa e o calendario sem mundo nenhum
	// =====================================================================
	private void BwAsContasPuras()
	{
		GD.Print("[bills] ---- 0) os numeros do dono e as contas puras");

		// (2026-10-23) OS NUMEROS DO DONO DE HOJE -- *"dobre o bp do boss bills"*, fechado em duas respostas: *"bills teria 1 tri
		// mas ao ativar o fury multiplica por 77x, whis seria 100 tri"* e "Na Terra o dobro (300 bi)". UMA REGUA POR NUMERO, com o
		// numero ESCRITO nela (e nao lido da constante: a regua que le a propria constante passa com ela mutada). Os codigos
		// (23T., 23F., 23W., 23J.) sao os que a contraprova por mutacao procura nas FALHAS -- cada mutante tem de reprovar os seus.
		AfirmarBw("23T1. o poder dele a 100% e UM TRILHAO, e na Terra ele luta com 30% disso: TREZENTOS BILHOES (dono, 2026-10-23: o dobro dos 15% de antes)",
				  BillsEWhis.PoderTotal == 1e12 && Math.Abs(BillsEWhis.PoderNaTerra - 300e9) < 1,
				  $"{BillsEWhis.PoderTotal:N0} / {BillsEWhis.PoderNaTerra:N0}");
		AfirmarBw("23F1. a Fury DELE multiplica por 77x (dono, 2026-10-23) -- e a do catalogo, a que o jogador com o titulo veste, continua 72x",
				  BillsEWhis.MultDaFuryDoBills == 77 && KitDoDeus.FuryMult == 72
				  && Catalogo.Def(BillsEWhis.IdDaFury) is { } furyDoCatalogo && furyDoCatalogo.Mult.Length == 1 && furyDoCatalogo.Mult[0] == 72,
				  $"a do Bills {BillsEWhis.MultDaFuryDoBills}x, a do catalogo {KitDoDeus.FuryMult}x");
		AfirmarBw("23W1. o Whis em repouso tem CEM TRILHOES (dono, 2026-10-23: antes dividia o trilhao do Bills) -- e o repouso do Bills continua o trilhao",
				  BillsEWhis.PoderDoWhis == 100e12 && BillsEWhis.PoderDeRepouso(QuemFala.Whis) == 100e12 && BillsEWhis.PoderDeRepouso(QuemFala.Bills) == 1e12,
				  $"Whis {BillsEWhis.PoderDeRepouso(QuemFala.Whis):N0}, Bills {BillsEWhis.PoderDeRepouso(QuemFala.Bills):N0}");
		AfirmarBw("o Whis de treino tem o TRIPLO do poder expresso de quem treina, sem teto -- e o Bills, o DOBRO, ate os 100 tri (o dono, 2026-10-25)",
				  Math.Abs(BillsEWhis.PoderDoTreino(1000) - 3000) < 1e-9 && Math.Abs(BillsEWhis.PoderDoBillsNoTreino(1000) - 2000) < 1e-9
				  && BillsEWhis.PoderDoBillsNoTreino(80e12) == 100e12 && BillsEWhis.PoderDoTreino(80e12) == 240e12);
		// (a familia do ensino le as constantes: e aqui que os numeros do dono ficam cravados)
		AfirmarBw("o ensino e pelo TEMPO de treino (o dono, 2026-10-25): MEIA HORA pra o mestre comecar a ensinar, UMA HORA pra tecnica ser do aluno",
				  BillsEWhis.SegundosPraComecarAEnsinar == 30 * 60 && BillsEWhis.SegundosPraLiberar == 60 * 60,
				  $"{BillsEWhis.SegundosPraComecarAEnsinar:0} s e {BillsEWhis.SegundosPraLiberar:0} s");
		AfirmarBw("o mes in-game tem 28 dias (WorldClock.dm:19), e a espera e de UM mes",
				  BillsEWhis.DiasPorMes == 28 && BillsEWhis.DiasAteAVisita == 28);
		AfirmarBw("existe <=> cargo vago (a funcao pura): vago = existe, ocupado = nao existe",
				  BillsEWhis.Existe(true) && !BillsEWhis.Existe(false));

		// O CALENDARIO, SEM MUNDO: os quatro ramos da funcao pura.
		var e = new EstadoDaVisita();
		AfirmarBw("sem Boo vencido o calendario nao faz nada",
				  BillsEWhis.Passo(e, booVencido: false, hoje: 100, terraDePe: true) == PassoDaVisita.Nada && e.Fase == FaseDaVisita.Dormindo);
		AfirmarBw("Boo vencido: a historia acorda e a chegada fica marcada pra 28 dias depois",
				  BillsEWhis.Passo(e, true, 100, true) == PassoDaVisita.Despertou && e.Fase == FaseDaVisita.ACaminho && e.DiaDaChegada == 128,
				  $"{e.Fase} dia {e.DiaDaChegada}");
		AfirmarBw("no dia 127 ele AINDA NAO pousa (o prazo e um prazo)",
				  BillsEWhis.Passo(e, true, 127, true) == PassoDaVisita.Nada && e.Fase == FaseDaVisita.ACaminho);
		AfirmarBw("no dia 128, com a Terra DESTRUIDA, ele espera -- e o prazo vencido nao se perde",
				  BillsEWhis.Passo(e, true, 128, terraDePe: false) == PassoDaVisita.Nada && e.Fase == FaseDaVisita.ACaminho);
		AfirmarBw("...e pousa no primeiro passo em que a Terra existe",
				  BillsEWhis.Passo(e, true, 131, true) == PassoDaVisita.Pousou && e.Fase == FaseDaVisita.NaTerra);

		// A CASA: a mais pesada da regiao, igual em toda pergunta, e diferente noutro universo.
		IReadOnlyList<CasaDeBills> casas = BillsEWhis.Casas(SeedDoUniverso);
		double maior = 0;
		int mundos = 0;
		for (int sy = -BillsEWhis.RaioDaBuscaEmCelulas; sy <= BillsEWhis.RaioDaBuscaEmCelulas; sy++)
			for (int sx = -BillsEWhis.RaioDaBuscaEmCelulas; sx <= BillsEWhis.RaioDaBuscaEmCelulas; sx++)
			{
				if (Sistemas.Do(SeedDoUniverso, sx, sy) is not { } s) continue;
				for (int k = 0; k < s.Orbitas; k++)
				{
					if (k == s.OrbitaPreFeita) continue;
					mundos++;
					maior = Math.Max(maior, MundoProcedural.GravidadeDaSeed(s.Planeta(k).Seed));
				}
			}
		AfirmarBw($"a casa e o mundo gerado de MAIOR GRAVIDADE dos {mundos} da regiao ({maior:0}x)",
				  casas.Count > 0 && casas[0].Gravidade == maior && maior >= 41, $"casa {(casas.Count > 0 ? casas[0].Gravidade : 0):0}x");
		AfirmarBw("...a lista vem em ordem (da mais pesada pra baixo) e guarda reservas pra quando a primeira for destruida",
				  casas.Count == BillsEWhis.CasasGuardadas && casas.Zip(casas.Skip(1)).All(p => p.First.Gravidade >= p.Second.Gravidade),
				  string.Join(" ", casas.Select(c => $"{c.Gravidade:0}x")));
		if (casas.Count == 0) return;

		CasaDeBills casa = casas[0];
		AfirmarBw("...o endereco bate com a carta: a celula e a orbita devolvem ESTE corpo",
				  Sistemas.Do(SeedDoUniverso, casa.Sx, casa.Sy) is { } sis && sis.Planeta(casa.K).Seed == casa.Corpo.Seed
				  && CorpoGerado.DaZona(SeedDoUniverso, Espaco.ZonaDe(casa.Corpo)) is { } volta && volta.Sx == casa.Sx && volta.Sy == casa.Sy && volta.K == casa.K);
		AfirmarBw("...e a mesma pergunta da a mesma casa (funcao pura da semente), e outro universo da outra",
				  BillsEWhis.Casa(SeedDoUniverso)?.Corpo.Seed == casa.Corpo.Seed
				  && BillsEWhis.Casa(SeedDoUniverso ^ 0x5EED0FAD1FFUL)?.Corpo.Seed != casa.Corpo.Seed);
		AfirmarBw("com a primeira destruida, a casa passa a ser a SEGUNDA da lista",
				  casas.Count > 1 && BillsEWhis.Casa(SeedDoUniverso, p => p.Seed == casa.Corpo.Seed)?.Corpo.Seed == casas[1].Corpo.Seed);
		AfirmarBw($"as coordenadas saem como a carta as escreve: \"{BillsEWhis.Coordenadas(casa)}\"",
				  BillsEWhis.Coordenadas(casa) == $"Sistema {casa.Sx}:{casa.Sy}, órbita #{casa.K}");

		// OS POSTOS, NUM MAPA DE BANCADA: uma lingua de chao de UM tile de largura (o caso medido na `--diagbills`:
		// o pouso entre dois lagos) e, a quatro tiles dali, uma fileira firme onde os dois cabem lado a lado.
		const int ladoDoLago = 64;
		var barradas = new byte[ladoDoLago * ladoDoLago / 8];
		for (int y = 0; y < ladoDoLago; y++)
			for (int x = 0; x < ladoDoLago; x++)
			{
				bool chao = (x == 32 && y is >= 20 and <= 44) || (y == 30 && x is >= 36 and <= 40);
				if (!chao) barradas[(y * ladoDoLago + x) >> 3] |= (byte)(1 << ((y * ladoDoLago + x) & 7));
			}
		ZoneCollision lago = ZoneCollision.Montar(ladoDoLago, ladoDoLago, barradas);
		(Vec2 postoB, Vec2 postoW) = PostosLadoALado(lago, lago.CentroDaCelula(32, 32), null);
		AfirmarBw("OS POSTOS, numa lingua de chao de um tile: os dois vao pra fileira firme mais perto, NA MESMA LINHA e a dois tiles um do outro",
				  postoB.Equals(lago.CentroDaCelula(36, 30)) && postoW.Equals(lago.CentroDaCelula(38, 30)),
				  $"Bills ({postoB.X:0},{postoB.Y:0}) Whis ({postoW.X:0},{postoW.Y:0})");
		PostoDoWhisPeloPontoLivreDeTeste = true;
		try
		{
			(Vec2 velhoB, Vec2 velhoW) = PostosLadoALado(lago, lago.CentroDaCelula(32, 32), null);
			AfirmarBw("(defeito injetado: o posto do Whis e 'o ponto livre mais perto do lado dele') na lingua de um tile os dois ficam COLADOS, fora de linha -- e a afirmacao de cima reprova",
					  !(velhoW.Y == velhoB.Y && Math.Abs(velhoW.X - velhoB.X - 2 * ZoneCollision.TileSize) < 0.5f),
					  $"Bills ({velhoB.X:0},{velhoB.Y:0}) Whis ({velhoW.X:0},{velhoW.Y:0})");
		}
		finally { PostoDoWhisPeloPontoLivreDeTeste = false; }

		// A CLAREIRA, NUM CAMPO ABERTO COM UMA ARVORE: a fileira pedida e toda de chao firme, mas ha um tronco duas
		// fileiras abaixo dela -- a copa cobriria quem parasse ali (o outro caso medido na `--diagbills`).
		var comArvore = new byte[ladoDoLago * ladoDoLago / 8];
		comArvore[(34 * ladoDoLago + 33) >> 3] |= (byte)(1 << ((34 * ladoDoLago + 33) & 7));
		ZoneCollision campo = ZoneCollision.Montar(ladoDoLago, ladoDoLago, comArvore);
		bool CopaEmCima(Vec2 bills)
		{
			int cx = (int)MathF.Floor(bills.X / ZoneCollision.TileSize), cy = (int)MathF.Floor(bills.Y / ZoneCollision.TileSize);
			for (int dy = 0; dy <= BillsEWhis.ClareiraFileiras; dy++)
				for (int dx = -BillsEWhis.ClareiraColunas; dx <= 2 + BillsEWhis.ClareiraColunas; dx++)
					if (campo.BlockedCell(cx + dx, cy + dy)) return true;
			return false;
		}
		(Vec2 claroB, Vec2 claroW) = PostosLadoALado(campo, campo.CentroDaCelula(32, 32), null);
		AfirmarBw("OS POSTOS FOGEM DA COPA: com um tronco duas fileiras abaixo da fileira pedida, os dois vao pra clareira mais perto -- lado a lado, sem nada que barre na janela da copa",
				  !CopaEmCima(claroB) && claroW.Y == claroB.Y && Math.Abs(claroW.X - claroB.X - 2 * ZoneCollision.TileSize) < 0.5f
				  && (claroB - campo.CentroDaCelula(32, 32)).Length <= 8 * ZoneCollision.TileSize,
				  $"Bills ({claroB.X / ZoneCollision.TileSize:0.0},{claroB.Y / ZoneCollision.TileSize:0.0}) tiles; o tronco esta em (33,34)");
		PostoSemClareiraDeTeste = true;
		try
		{
			(Vec2 cobertoB, _) = PostosLadoALado(campo, campo.CentroDaCelula(32, 32), null);
			AfirmarBw("(defeito injetado: a primeira fileira firme serve) os dois ficam na fileira pedida, DEBAIXO da copa -- e a afirmacao de cima reprova",
					  CopaEmCima(cobertoB) && cobertoB.Equals(campo.CentroDaCelula(32, 32)));
		}
		finally { PostoSemClareiraDeTeste = false; }

		// O ARQUIVO: ele tem dono na limpeza, e conta nenhuma alcanca o nome dele.
		AfirmarBw("o arquivo da visita esta INSCRITO na limpeza total (e por isso reservado)",
				  _sistemasDoMundo.Exists(s => s.Meu(NomeDoArquivoDaVisita)) && AccountStore.ArquivosReservados.Contains(NomeDoArquivoDaVisita));
		AfirmarBw("...e conta nenhuma -- nem uma chamada 'bills' ou 'visita-de-bills' -- cai no nome dele",
				  AccountStore.NomeDeArquivo("bills") + ".json" != NomeDoArquivoDaVisita
				  && AccountStore.NomeDeArquivo("visita-de-bills") + ".json" != NomeDoArquivoDaVisita,
				  AccountStore.NomeDeArquivo("visita-de-bills"));

		// AS FALAS NAO DIZEM NUMERO DE PODER (a regra principal do BP): nenhuma tem um algarismo sequer fora dos marcadores.
		var todas = new List<string>
		{
			BillsEWhis.AvisoDoDespertar, BillsEWhis.AvisoDaChegada, BillsEWhis.WhisTranquiliza, BillsEWhis.FalaDeVoltarACochilar,
			BillsEWhis.AvisoDaDerrota, BillsEWhis.WhisEncerraAVisita, BillsEWhis.AvisoDaVisitaEncerrada, BillsEWhis.NoticiaDaCasa,
			BillsEWhis.AvisoDaMudanca, BillsEWhis.BillsDorme, BillsEWhis.WhisComecaOTreino, BillsEWhis.WhisComecaComInstinto,
			BillsEWhis.WhisDerrubouOAluno, BillsEWhis.WhisFoiDerrubado, BillsEWhis.WhisAcabouOTempo, BillsEWhis.WhisAlunoParou,
			BillsEWhis.WhisAlunoFugiu, BillsEWhis.WhisIntrometido, BillsEWhis.WhisOcupado, BillsEWhis.BillsComecaOTreino,
			BillsEWhis.BillsComecaComDestruicao, BillsEWhis.BillsDerrubouOAluno, BillsEWhis.BillsFoiDerrubadoNoTreino,
			BillsEWhis.BillsAcabouOTempo, BillsEWhis.BillsAlunoParou, BillsEWhis.BillsAlunoFugiu, BillsEWhis.BillsIntrometido,
			BillsEWhis.BillsOcupado, BillsEWhis.AvisoDoDesafio, BillsEWhis.BillsVenceuODesafio, BillsEWhis.BillsAcabouOPrazo,
			BillsEWhis.BillsDesafianteSumiu, BillsEWhis.BillsDesafioAnulado, BillsEWhis.AvisoDoDesafioAnulado,
			BillsEWhis.AvisoDoTituloDefendido, BillsEWhis.BillsSemKiDivino, BillsEWhis.BillsDesafioCedo, BillsEWhis.BillsFundido,
			BillsEWhis.WhisSemKiDivino, BillsEWhis.BillsSemKiDivinoNoTreino, BillsEWhis.AvisoDoTreinoSemKiDivino,
			BillsEWhis.ViaDoTitulo, BillsEWhis.RumoNaTerra, BillsEWhis.RumoDosDois, BillsEWhis.RumoDoBills, BillsEWhis.RumoDoWhis,
		};
		todas.Add(BillsEWhis.BillsApagouODesafiante);
		todas.AddRange(BillsEWhis.FalasDeApagar);
		todas.AddRange(BillsEWhis.PalpitesDeComida);
		todas.AddRange(BillsEWhis.FalasDeAcordar);
		todas.AddRange(BillsEWhis.FalasDeDerrubar);
		todas.AddRange(BillsEWhis.WhisRecebe);
		todas.AddRange(BillsEWhis.WhisDesvia);
		todas.AddRange(BillsEWhis.BillsProvoca);
		foreach (Fala[] roteiro in (Fala[][])[BillsEWhis.FalasDaChegada, BillsEWhis.FalasDaDerrota, BillsEWhis.FalasDoDesafio, BillsEWhis.FalasDaCoroacao])
			todas.AddRange(roteiro.Select(x => x.Texto));
		foreach (string tipo in (string[])[BillsEWhis.TipoWhis, BillsEWhis.TipoBills, BillsEWhis.TipoEmTreino, BillsEWhis.TipoEmDesafio])
			foreach (Interacoes.Acao a in Interacoes.De(tipo)) { todas.Add(a.Rotulo); todas.Add(a.Dica); }

		string? comNumero = todas.Find(t => t.Any(char.IsDigit));
		AfirmarBw($"nenhuma das {todas.Count} falas e rotulos de menu tem um ALGARISMO (ninguem diz poder em numero)",
				  comNumero == null, comNumero ?? "");
		AfirmarBw("...e nenhuma fala passa do que cabe numa linha de chat",
				  todas.All(t => t.Length <= Protocol.MaxFala));
	}

	// =====================================================================
	// 0b) O KIT NO CEREBRO -- a escolha de cada habilidade, com a percepcao na mao (sem mundo nenhum)
	// =====================================================================
	private void BwOKitNoCerebro(ServerPlayer pl)
	{
		GD.Print("[bills] ---- 0b) o kit do Deus da Destruicao no cerebro: QUANDO ele pede cada habilidade (percepcao sintetica, sem mundo)");
		const float T = ZoneCollision.TileSize;
		const double dt = 1.0 / 30;
		Fighter f = pl.Ficha;

		// ---- as chaves do dono, uma por luta ----
		AfirmarBw("as duas chaves do Hakai estao LIGADAS (o kit completo): a da luta da Terra e a do desafio, cada uma com o seu nome",
				  BillsEWhis.OBillsExecuta(noDesafio: false) && BillsEWhis.OBillsExecuta(noDesafio: true));
		BillsEWhis.HakaiDesligadoDeTeste = true;
		AfirmarBw("(as chaves viradas) com o Hakai desligado nenhuma das duas lutas executa",
				  !BillsEWhis.OBillsExecuta(noDesafio: false) && !BillsEWhis.OBillsExecuta(noDesafio: true));
		BillsEWhis.HakaiDesligadoDeTeste = false;

		// ---- os dois tiros, do jeito que a IA os le ----
		AfirmarBw("o PRECO que a IA le dos dois tiros e a conta do proprio verb: 40 x BaseDrain o Fury, 60 x BaseDrain a esfera",
				  f.BaseDrain() > 0 && Math.Abs(KitDoDeusNaIa.Furia.CustoDeKi(f) - KitDoDeus.FuriaKi * f.BaseDrain()) < 1e-9
				  && Math.Abs(KitDoDeusNaIa.Esfera.CustoDeKi(f) - KitDoDeus.EsferaKi * f.BaseDrain()) < 1e-9,
				  $"BaseDrain {f.BaseDrain():0.###}: {KitDoDeusNaIa.Furia.CustoDeKi(f):0.##} / {KitDoDeusNaIa.Esfera.CustoDeKi(f):0.##}");
		AfirmarBw("...os ids sao os dos verbs do kit, a janela da esfera e mais curta que a do Fury (ela so sai de perto), e nenhuma passa do alcance fisico dos tiros",
				  KitDoDeusNaIa.Furia.Id == KitDoDeus.VerbFuria && KitDoDeusNaIa.Esfera.Id == KitDoDeus.VerbEsfera
				  && KitDoDeusNaIa.Esfera.AlcanceMaxTiles < KitDoDeusNaIa.Furia.AlcanceMaxTiles
				  && KitDoDeusNaIa.Furia.AlcanceMaxTiles <= KitDoDeus.AlcanceDosTiros);

		var osDois = new Arsenal([Resolvido(KitDoDeusNaIa.Furia, f), Resolvido(KitDoDeusNaIa.Esfera, f)]);
		var soOFury = new Arsenal([Resolvido(KitDoDeusNaIa.Furia, f)]);
		Cerebro Novo(bool kit, Arsenal tiros) =>
			new() { Inteligencia = 0.9, Poderes = new Capacidades { KitDoDeus = kit, DeLonge = tiros, TemComQueAparar = true } };
		Percepcao Ver(float tiles, bool caido = false, bool hakai = false, int seguro = 0, bool vindo = false, bool andando = false, double ki = 1e9) => new()
		{
			DoAlvo = new Vec2(tiles * T, 0), TemAlvo = true, IdDoAlvo = 77, AlvoCaido = caido, AlvoSeMovendo = andando,
			VidaFrac = 1, KiFrac = ki > 0 ? 1 : 0, Ki = ki, FolegoFrac = 1, MeuPoder = 100, PoderDoAlvo = 50, VidaDoAlvo = 1, LinhaLivre = true,
			HakaiPegaOAlvo = hakai, Segurando = seguro, HaKiPraAnular = vindo,
		};
		// O QUE O CEREBRO PEDE, tique a tique, vendo a mesma cena por `segundos`: (quando, o comando).
		List<(double Em, Comando C)> Ver30(Cerebro c, Percepcao p, double segundos)
		{
			var rng = new Random(11);
			var visto = new List<(double, Comando)>();
			for (double t = 0; t < segundos; t += dt) visto.Add((t, c.Pensar(p, dt, rng)));
			return visto;
		}
		List<string> Pedidos(Cerebro c, Percepcao p, double segundos) =>
			[.. Ver30(c, p, segundos).Where(x => x.C.Habilidade is { Length: > 0 }).Select(x => x.C.Habilidade!)];

		// ---- QUANDO ATIRA: a escolha e a de todo NPC que atira, entre as duas linhas do kit ----
		List<string> longe = Pedidos(Novo(true, osDois), Ver(12), 3);
		AfirmarBw("QUANDO ATIRA -- alvo de pe a doze tiles: o Destruction God's Fury (a esfera nao alcanca a janela dela)",
				  longe.Count > 0 && longe.TrueForAll(h => h == KitDoDeus.VerbFuria), string.Join(",", longe));
		List<string> perto = Pedidos(Novo(true, osDois), Ver(5), 3);
		AfirmarBw("...alvo PARADO a cinco tiles: a Destroyer Sphere (cabe na metade de dentro da janela, e e o tiro maior)",
				  perto.Count > 0 && perto[0] == KitDoDeus.VerbEsfera, string.Join(",", perto));
		List<string> correndo = Pedidos(Novo(true, osDois), Ver(5, andando: true), 3);
		AfirmarBw("...o MESMO alvo a cinco tiles, mas ANDANDO: o Fury (a esfera e lenta de mirar; o risco dela passa da tolerancia)",
				  correndo.Count > 0 && correndo.TrueForAll(h => h == KitDoDeus.VerbFuria), string.Join(",", correndo));
		List<string> semEsfera = Pedidos(Novo(true, soOFury), Ver(5), 3);
		AfirmarBw("...e com a esfera FORA do arsenal (o Hakai desligado pra luta) o tiro e o Fury, mesmo de perto",
				  semEsfera.Count > 0 && semEsfera.TrueForAll(h => h == KitDoDeus.VerbFuria), string.Join(",", semEsfera));

		// ---- QUANDO ANULA ----
		List<string> anula = Pedidos(Novo(true, Arsenal.Vazio), Ver(12, vindo: true), 1.2);
		AfirmarBw("QUANDO ANULA -- ha ki alheio vindo que a anulacao apagaria: o pedido sai no PRIMEIRO tique, e de novo a cada meio segundo enquanto a percepcao disser sim (a recarga de verdade e do verb)",
				  anula.Count is 2 or 3 && anula.TrueForAll(h => h == KitDoDeus.VerbAnular), string.Join(",", anula));
		AfirmarBw("...e sem ki vindo ele nao gasta o gesto", !Pedidos(Novo(true, Arsenal.Vazio), Ver(12), 1.2).Contains(KitDoDeus.VerbAnular));
		AfirmarBw("(controle: um cerebro SEM o kit) a mesma percepcao nao pede anulacao nenhuma",
				  !Pedidos(Novo(false, Arsenal.Vazio), Ver(12, vindo: true), 1.2).Contains(KitDoDeus.VerbAnular));

		// ---- QUANDO AGARRA E PETELECA ----
		List<(double Em, Comando C)> colado = Ver30(Novo(true, Arsenal.Vazio), Ver(1, ki: 0), 7);
		(double Em, Comando C) bote = colado.Find(x => x.C.Habilidade == KitDoDeusNaIa.VerbAgarrar);
		AfirmarBw("QUANDO AGARRA -- colado num alvo de pe: UM pedido do `agarrar` do jogador, e so depois dos primeiros segundos de soco",
				  colado.Count(x => x.C.Habilidade == KitDoDeusNaIa.VerbAgarrar) == 1 && bote.Em >= Cerebro.SegundosAteOPrimeiroPeteleco - 0.1
				  && colado.Exists(x => x.Em < bote.Em && (x.C.Leve || x.C.Pesado)), $"agarrou aos {bote.Em:0.00} s");
		AfirmarBw("(controle: sem o kit) sete segundos colado e nenhum agarrao", !Ver30(Novo(false, Arsenal.Vazio), Ver(1, ki: 0), 7).Exists(x => x.C.Habilidade == KitDoDeusNaIa.VerbAgarrar));
		List<(double Em, Comando C)> quaseNaMao = Ver30(Novo(true, Arsenal.Vazio), Ver(1.5f, ki: 0), 7);
		AfirmarBw("...a um tile e meio (onde o soco, que tem arranque, ja alcanca e a MAO ainda nao): na hora do bote ele da o passo que falta em vez de pedir um agarrao que nao pegaria ninguem",
				  !quaseNaMao.Exists(x => x.C.Habilidade == KitDoDeusNaIa.VerbAgarrar)
				  && quaseNaMao.Exists(x => x.Em > Cerebro.SegundosAteOPrimeiroPeteleco && x.C.Rumo.X > 0.9f && !x.C.Leve && !x.C.Pesado));

		List<(double Em, Comando C)> naMao = Ver30(Novo(true, Arsenal.Vazio), Ver(0.5f, seguro: 77), 1.2);
		(double Em, Comando C) flick = naMao.Find(x => x.C.Habilidade is { Length: > 0 });
		AfirmarBw("...e PETELECA -- com alguem nos bracos o corpo PARA (sem passo, que arremessaria; sem soco, que estrangularia) e, depois do instante de se ver o agarrao, pede o POWER FLICK",
				  flick.C.Habilidade == KitDoDeus.VerbFlick && flick.Em >= Cerebro.SegundosComAPresaNaMao - 0.05
				  && naMao.TrueForAll(x => x.C.Rumo.LengthSquared < 1e-6f && !x.C.Leve && !x.C.Pesado), $"aos {flick.Em:0.00} s");
		AfirmarBw("...quem esta nos bracos E O ALVO e o Hakai o pega: em vez do peteleco, o HAKAI (ele e um movimento de agarrao)",
				  Pedidos(Novo(true, Arsenal.Vazio), Ver(0.5f, seguro: 77, hakai: true), 1.2).FirstOrDefault() == KitDoDeus.VerbHakai);
		List<string> boteErrado = Pedidos(Novo(true, Arsenal.Vazio), Ver(0.5f, seguro: 55), 1.2);
		AfirmarBw("...o bote pegou OUTRO corpo (nao e quem ele enfrenta): nada de peteleco -- ele pede o `agarrar` de novo, duas vezes (o segundo toque levanta, o terceiro SOLTA)",
				  boteErrado.Count == 2 && boteErrado.TrueForAll(h => h == KitDoDeusNaIa.VerbAgarrar), string.Join(",", boteErrado));
		AfirmarBw("...e nem o alvo no ponto do Hakai muda isso: com OUTRO nos bracos, ninguem e executado pela mao errada",
				  Pedidos(Novo(true, Arsenal.Vazio), Ver(0.5f, seguro: 55, caido: true, hakai: true), 1.2).TrueForAll(h => h == KitDoDeusNaIa.VerbAgarrar));
		List<(double Em, Comando C)> preso = Ver30(Novo(true, Arsenal.Vazio), Ver(0.5f, seguro: 77, ki: 0), Cerebro.PrazoComAPresaNaMao + 2);
		AfirmarBw("...e se o gesto nunca sai (o verb recusando), ele larga de mao: passado o prazo o plano volta -- e o primeiro passo arremessa quem ele segurava",
				  preso.Exists(x => x.Em > Cerebro.PrazoComAPresaNaMao && (x.C.Rumo.LengthSquared > 1e-6f || x.C.Leve || x.C.Pesado)));
		AfirmarBw("(controle: sem o kit) alguem nos bracos nao tira pedido de peteleco",
				  !Pedidos(Novo(false, Arsenal.Vazio), Ver(0.5f, seguro: 77), 1.2).Contains(KitDoDeus.VerbFlick));

		// ---- QUANDO EXECUTA ----
		Cerebro juiz = Novo(true, osDois);
		List<string> naMaoDele = Pedidos(juiz, Ver(1, caido: true, hakai: true), 1.2);
		AfirmarBw("QUANDO EXECUTA -- o alvo CAIDO, no ponto do Hakai e ao alcance da mao: o plano vira EXECUTAR e o pedido e o HAKAI",
				  juiz.Atual == Plano.Executar && naMaoDele.Count > 0 && naMaoDele.TrueForAll(h => h == KitDoDeus.VerbHakai), string.Join(",", naMaoDele));
		List<string> deLonge = Pedidos(Novo(true, osDois), Ver(6, caido: true, hakai: true), 1.2);
		AfirmarBw("...o mesmo alvo a seis tiles, com a esfera no arsenal: a DESTROYER SPHERE (o Hakai a distancia)",
				  deLonge.Count > 0 && deLonge.TrueForAll(h => h == KitDoDeus.VerbEsfera), string.Join(",", deLonge));
		List<(double Em, Comando C)> foraDaMao = Ver30(Novo(true, osDois), Ver(1.5f, caido: true, hakai: true), 1.2);
		AfirmarBw("...o caido a um tile e meio (fora da mao, e perto demais pra esfera): ele ANDA ate la em vez de pedir um Hakai que nao acharia ninguem",
				  foraDaMao.TrueForAll(x => x.C.Habilidade is not { Length: > 0 }) && foraDaMao.Exists(x => x.C.Rumo.X > 0.9f));
		List<(double Em, Comando C)> andando = Ver30(Novo(true, soOFury), Ver(6, caido: true, hakai: true), 1.2);
		AfirmarBw("...e sem a esfera ele ANDA ate o caido (nenhum pedido, o rumo e o do alvo)",
				  andando.TrueForAll(x => x.C.Habilidade is not { Length: > 0 }) && andando.Exists(x => x.C.Rumo.X > 0.9f));
		Cerebro manso = Novo(true, osDois);
		AfirmarBw("(controle) caido FORA do ponto do Hakai: nada -- o plano e o de sempre (alvo no chao, a luta acabou)",
				  Pedidos(manso, Ver(1, caido: true), 1.2).Count == 0 && manso.Atual == Plano.Nada);
		Cerebro semKit = Novo(false, osDois);
		AfirmarBw("(controle: sem o kit) o MESMO alvo no ponto do Hakai nao vira execucao",
				  Pedidos(semKit, Ver(1, caido: true, hakai: true), 1.2).Count == 0 && semKit.Atual == Plano.Nada);

		// ---- os comentarios do Whis: a ordem em que saem ----
		var sorte = new Random(3);
		int n = BillsEWhis.PalpitesDeComida.Length, ultimo = -1;
		bool rodadaInteira = true, emendaLimpa = true;
		for (int rodada = 0; rodada < 40; rodada++)
		{
			int[] ordem = BillsEWhis.SacolaDePalpites(n, ultimo, sorte);
			rodadaInteira &= ordem.Length == n && ordem.Distinct().Count() == n && ordem.All(i => i >= 0 && i < n);
			emendaLimpa &= ordem[^1] != ultimo;
			ultimo = ordem[0];   // (quem usa tira do FIM: o ultimo dito de uma rodada e o primeiro da lista)
		}
		AfirmarBw($"os comentarios do Whis saem em RODADAS: os {n} uma vez cada antes de qualquer um repetir, e a emenda de uma rodada na outra tambem nao repete (40 rodadas)",
				  n >= 8 && rodadaInteira && emendaLimpa && BillsEWhis.PalpitesDeComida.Distinct().Count() == n);
	}

	// =====================================================================
	// 1) A LINHA DO TEMPO -- Boo cai, um mes passa (com um reinicio no meio), ele pousa
	// =====================================================================
	private void BwALinhaDoTempo(ServerPlayer pl, EstadoDoElo boo)
	{
		GD.Print("[bills] ---- 1) a linha do tempo: a saga de Boo, o mes in-game e o reinicio");

		BwPassar(1);
		AfirmarBw("com a saga de Boo em curso nada acontece: a historia dorme e ninguem esta no mundo",
				  _visita.Fase == FaseDaVisita.Dormindo && _bills.Corpo == null && _whis.Corpo == null);

		boo.Fase = FaseDaSaga.Consumada;
		BwPassar(1);
		AfirmarBw("o vilao que VENCE nao o acorda (o pedido e 'apos os jogadores terem derrotado')",
				  _visita.Fase == FaseDaVisita.Dormindo);

		boo.Fase = FaseDaSaga.Vencida;
		long hoje = DiaDoMundo;
		EscutaDasSagas!.Clear();
		BwPassar(1);
		AfirmarBw("Boo VENCIDO acorda a historia: a chegada fica marcada pra daqui a 28 dias in-game",
				  _visita.Fase == FaseDaVisita.ACaminho && _visita.DiaDaChegada == hoje + 28,
				  $"{_visita.Fase}, chegada no dia {_visita.DiaDaChegada} (hoje {hoje})");
		AfirmarBw("...o mundo ouviu que alguma coisa acordou", EscutaDasSagas.Contains(BillsEWhis.AvisoDoDespertar));
		AfirmarBw("...e a fase esta no DISCO, nao so na memoria", BwFaseNoDisco() == FaseDaVisita.ACaminho, $"{BwFaseNoDisco()}");

		for (int d = 1; d <= 10; d++) BwUmDia();
		AfirmarBw("dez dias depois ele AINDA NAO chegou", _visita.Fase == FaseDaVisita.ACaminho && _bills.Corpo == null);

		// ---- o reinicio: a memoria some e volta do disco ----
		long chegada = _visita.DiaDaChegada;
		CarregarBills();
		AfirmarBw("depois de um REINICIO a contagem continua de onde estava (a fase e o dia vem do disco)",
				  _visita.Fase == FaseDaVisita.ACaminho && _visita.DiaDaChegada == chegada, $"{_visita.Fase} dia {_visita.DiaDaChegada}");

		for (int d = 11; d <= 27; d++) BwUmDia();
		AfirmarBw("no dia 27 ele ainda nao pousou (o prazo e um prazo: o teto dispara)",
				  _visita.Fase == FaseDaVisita.ACaminho && _bills.Corpo == null && DiaDoMundo == chegada - 1,
				  $"dia {DiaDoMundo}, chegada {chegada}");

		EscutaDasSagas.Clear();
		EscutaDeFalas!.Clear();
		BwUmDia();
		AfirmarBw("no dia 28 ele POUSA: a fase vira 'na Terra' e os dois estao no mundo",
				  _visita.Fase == FaseDaVisita.NaTerra && _bills.Corpo != null && _whis.Corpo != null, $"{_visita.Fase}");
		AfirmarBw("...o mundo inteiro ouviu a chegada", EscutaDasSagas.Contains(BillsEWhis.AvisoDaChegada));
		AfirmarBw("...e a fase nova esta no disco", BwFaseNoDisco() == FaseDaVisita.NaTerra);
		if (_bills.Corpo is not { } b || _whis.Corpo is not { } w) return;

		AfirmarBw("os dois estao NA TERRA, e o Whis esta AO LADO do Bills: na mesma linha, a dois tiles",
				  b.Zone.Equals(TerraDaVisita) && w.Zone.Equals(TerraDaVisita)
				  && Math.Abs(w.Pos.Y - b.Pos.Y) < 0.5f && Math.Abs(w.Pos.X - b.Pos.X - BillsEWhis.TilesEntreOsDois * ZoneCollision.TileSize) < 0.5f,
				  $"Bills ({b.Pos.X:0},{b.Pos.Y:0}) Whis ({w.Pos.X:0},{w.Pos.Y:0})");
		AfirmarBw("o corpo do Bills e a FOLHA dele (a raca-marcadora) e ele veste o TRAJE; o Whis nao veste peca nenhuma",
				  b.Race == BillsEWhis.RacaDoBills && w.Race == BillsEWhis.RacaDoWhis
				  && _visual?.CorpoSprite(b.Visual, b.Race, b.Genero) == BillsEWhis.FolhaDoCorpo(BillsEWhis.RacaDoBills)
				  && _visual?.CorpoSprite(w.Visual, w.Race, w.Genero) == BillsEWhis.FolhaDoCorpo(BillsEWhis.RacaDoWhis)
				  && b.Visual.Roupa.Count == 1 && b.Visual.Roupa[0].Caminho == _visual?.Peca(BillsEWhis.Traje)
				  && w.Visual.Roupa.Count == 0,
				  $"roupa do Bills: {string.Join(",", b.Visual.Roupa.Select(r => r.Caminho))} | catalogo: {_visual?.Peca(BillsEWhis.Traje)}");
		AfirmarBw("...sem cabelo e sem olhos de gente por cima (a folha ja traz a cara)",
				  !Jandirus.Core.Appearance.VisualCatalog.TemCabelo(b.Race) && !Jandirus.Core.Appearance.VisualCatalog.CorpoTemRosto(b.Visual, b.Race)
				  && !Jandirus.Core.Appearance.VisualCatalog.TemCabelo(w.Race) && !Jandirus.Core.Appearance.VisualCatalog.CorpoTemRosto(w.Visual, w.Race));

		BwPassar(BillsEWhis.FalasDaChegada.Length * BillsEWhis.SegundosEntreFalas + 3);
		AfirmarBw($"os dois falaram ao chegar ({BillsEWhis.FalasDaChegada.Length} linhas, cada uma na boca certa)",
				  BillsEWhis.FalasDaChegada.All(x => EscutaDeFalas.Any(e => e.Texto == x.Texto && e.Quem == (x.Quem == QuemFala.Bills ? b.Id : w.Id))),
				  $"{EscutaDeFalas.Count} fala(s) ouvidas");

		// ---- o reinicio com ele NA TERRA: os corpos somem, a fase volta do disco, e eles renascem la ----
		int idAntigo = b.Id;
		CarregarBills();
		AfirmarBw("um reinicio tira os corpos do mundo...", !_players.ContainsKey(idAntigo) && _bills.Corpo == null);
		BwPassar(1);
		AfirmarBw("...e no segundo seguinte os dois estao DE VOLTA na Terra (a fase mandou; nao ha 'retomar' pra esquecer)",
				  _visita.Fase == FaseDaVisita.NaTerra && _bills.Corpo is { } b2 && b2.Zone.Equals(TerraDaVisita) && _whis.Corpo != null);

		// ---- a parada do servidor no mesmo processo: o mundo esvazia POR FORA, sem avisar este sistema ----
		if (_bills.Corpo is { } b3 && _whis.Corpo is { } w3)
		{
			Agendar(60, () => AfirmarBw("(um roteiro que sobrevivesse a parada falaria aqui -- e nao pode)", false));
			foreach (ServerPlayer corpo in (ServerPlayer[])[b3, w3]) { _players.Remove(corpo.Id); ZoneList(corpo.Zone.Hash).Remove(corpo); }
			BwPassar(1);
			AfirmarBw("com o mundo esvaziado por fora (a parada no mesmo processo), os dois renascem como num reinicio",
					  _bills.Corpo != null && !ReferenceEquals(_bills.Corpo, b3) && _players.ContainsKey(_bills.Corpo.Id) && _whis.Corpo != null);
			AfirmarBw("...e o que era de cena morreu junto (nenhum roteiro agendado atravessa a parada)", _roteiroDivino.Count == 0);
		}
	}

	// =====================================================================
	// 2) A LUTA NA TERRA -- 30% do poder (dono, 2026-10-23), so contra quem bate, e ele so derruba
	// =====================================================================
	private void BwALutaNaTerra(ServerPlayer pl, List<ServerPlayer> forjados)
	{
		GD.Print("[bills] ---- 2) a luta na Terra");
		if (_bills.Corpo is not { } b || _whis.Corpo is not { } w) { AfirmarBw("(montagem) os dois estao na Terra", false); return; }

		// ---- o numero, conferido NO SERVIDOR (dono, 2026-10-23: "Na Terra o dobro (300 bi)"; e o Whis, "100 tri") ----
		static bool ComOsDaTerra(ServerPlayer x) => Math.Abs(x.Ficha.BP - 300e9) < 1 && Math.Abs(x.Papel!.BpAtual - 300e9) < 1;
		static bool ComOsDoWhis(ServerPlayer x) => Math.Abs(x.Ficha.BP - 100e12) < 1 && Math.Abs(x.Papel!.BpAtual - 100e12) < 1;
		AfirmarBw("23T2. o poder BASE dele na Terra e 300 BILHOES (30% de um trilhao: o dobro dos 15% de antes, dono 2026-10-23) -- na ficha e no pino do papel",
				  ComOsDaTerra(b), $"{b.Ficha.BP:N0} / pino {b.Papel!.BpAtual:N0}");
		AfirmarBw("23T3. ...e descansado o poder EXPRESSO dele e esse mesmo numero (a ficha e neutra: nada multiplica por fora)",
				  BwPerto(b.Ficha.expressedBP, 300e9, 0.02), $"{b.Ficha.expressedBP:N0}");
		AfirmarBw("23W2. o Whis ao lado dele, PARADO, tem os CEM TRILHOES do repouso dele (dono, 2026-10-23) -- na ficha e no pino; nao divide mais o trilhao do Bills",
				  ComOsDoWhis(w), $"{w.Ficha.BP:N0} / pino {w.Papel!.BpAtual:N0}");
		b.Ficha.BP *= 3;
		TickDoRoteiro();
		AfirmarBw("23T4. empurrar o poder dele pra cima e desfeito no tique seguinte (o pino de chefe)",
				  Math.Abs(b.Ficha.BP - 300e9) < 1, $"{b.Ficha.BP:N0}");

		// O CONTRA-EXEMPLO E A REGRA DE ANTES DE 2026-10-23 -- os 15% na Terra e o Whis no trilhao do Bills --, pelos dois botoes que
		// as proprias linhas da regra leem (`PoderNaTerra`, `PoderDeRepouso`): as MESMAS reguas, no corpo que nasce, reprovam.
		BillsEWhis.FracaoDeTeste = 0.15;
		BillsEWhis.WhisNoTrilhaoDeTeste = true;
		try
		{
			CarregarBills();
			BwPassar(1);
			AfirmarBw("(defeito injetado: a fracao de antes, 15%) o Bills que nasce fica nos 150 bilhoes -- a regua 23T2 REPROVA",
					  _bills.Corpo is { } velho && !ComOsDaTerra(velho) && Math.Abs(velho.Ficha.BP - 150e9) < 1, $"{_bills.Corpo?.Ficha.BP:N0}");
			AfirmarBw("(defeito injetado: o Whis repousando no trilhao do Bills, como antes) o Whis que nasce fica com 1 trilhao -- a regua 23W2 REPROVA",
					  _whis.Corpo is { } velhoW && !ComOsDoWhis(velhoW) && Math.Abs(velhoW.Ficha.BP - 1e12) < 1, $"{_whis.Corpo?.Ficha.BP:N0}");
		}
		finally { BillsEWhis.FracaoDeTeste = 0; BillsEWhis.WhisNoTrilhaoDeTeste = false; }
		CarregarBills();
		BwPassar(1);
		b = _bills.Corpo!;
		w = _whis.Corpo!;
		AfirmarBw("23T5. (sem os defeitos) ele renasce com os 300 bilhoes", ComOsDaTerra(b), $"{b.Ficha.BP:N0}");
		AfirmarBw("23W3. ...e o Whis, com os cem trilhoes", ComOsDoWhis(w), $"{w.Ficha.BP:N0}");

		// ---- (2026-10-23) O QUE O JOGADOR LE DELES NA TERRA: o scouter e o Sense, pelas funcoes de producao ----
		var lidos = BwOQueSeLeDeles(b, w, forjados);
		AfirmarBw("(controle) O SCOUTER NAO LE NENHUM DOS DOIS, hoje como antes: o ki divino que eles usam sempre nao aparece no vidro (e acima de 100 milhoes ele marcaria ??? de todo jeito)",
				  lidos.BillsNoScan == null && lidos.WhisNoScan == null, $"Bills {lidos.BillsNoScan is not null}, Whis {lidos.WhisNoScan is not null}");
		AfirmarBw("23T8. o SENSE de quem tem ki divino sente o Bills a 300 BILHOES: a porcentagem e o expresso dele contra o de quem sente (o dobro de antes)",
				  lidos.BillsNoSense is { } sb && BwPerto(sb.PoderRelativo, 300e9 / lidos.PoderDeQuemSente * 100, 0.03),
				  $"{lidos.BillsNoSense?.PoderRelativo}% de quem sente ({lidos.PoderDeQuemSente:N0})");
		// (2026-10-24) os cem trilhoes sao o BASE: o Whis esta SEMPRE no Ultra Instinto Perfeito (o dono: *"o whis deveria sempre estar na
		// forma ultra instinto perfeito mas sem efeito visual nenhum"*), e o Sense le o expresso -- o base vezes a forma
		AfirmarBw("23W4. ...e o Whis, parado ao lado dele, com os CEM TRILHOES de base e o Ultra Instinto Perfeito por cima: o Sense le o expresso dele",
				  lidos.WhisNoSense is { } sw && w.Forma.Atual == BillsEWhis.FormaDoWhis && Math.Abs(w.Ficha.BP - 100e12) < 1
				  && w.Ficha.expressedBP > 100e12 * 2 && BwPerto(sw.PoderRelativo, w.Ficha.expressedBP / lidos.PoderDeQuemSente * 100, 0.03),
				  $"{lidos.WhisNoSense?.PoderRelativo}% de quem sente ({lidos.PoderDeQuemSente:N0}); forma {w.Forma.Atual}, base {w.Ficha.BP:N0}, "
				+ $"expresso {w.Ficha.expressedBP:N0}");

		// ---- acordado no MEIO da fala de chegada: o resto dela se cala (medido na `--diagbills`: saia intercalado) ----
		ServerPlayer despertador = BwForjar("Despertador", "Human", TerraDaVisita, new Vec2(b.Pos.X - 64, b.Pos.Y - 64), 2e9, forjados);
		RoteiroNaoSeCalaDeTeste = true;
		try
		{
			PousarNaTerra();
			BwPassar(1.6);
			MarcarAgressao(b, despertador);
			BwPassar(0.2);
			AfirmarBw("(defeito injetado: o roteiro nao se cala) acordado no meio da fala de chegada, as linhas dela continuam na fila -- sairiam por cima da briga",
					  _bills.Modo == ModoDivino.Lutando && _roteiroDivino.Count > 0, $"{_roteiroDivino.Count} na fila");
		}
		finally { RoteiroNaoSeCalaDeTeste = false; }
		CarregarBills();
		BwPassar(1);
		b = _bills.Corpo!;
		w = _whis.Corpo!;
		PousarNaTerra();
		BwPassar(1.6);
		int naFila = _roteiroDivino.Count;
		MarcarAgressao(b, despertador);
		BwPassar(0.2);
		AfirmarBw("ACORDADO NO MEIO DA FALA DE CHEGADA, o resto dela se cala: a fila do roteiro esvazia (ninguem recita por cima da briga)",
				  naFila > 0 && _bills.Modo == ModoDivino.Lutando && _roteiroDivino.Count == 0, $"{naFila} na fila antes, {_roteiroDivino.Count} depois");
		PousarNaTerra();
		BwPassar(1.6);
		naFila = _roteiroDivino.Count;
		b.Combate.Nocautear(12);
		BwPassar(0.1);
		AfirmarBw("...e DERRUBADO no meio dela, so sobra na fila a despedida (levantar, as sete linhas e a partida): nenhuma linha da chegada",
				  naFila > 0 && _visita.Fase == FaseDaVisita.EmCasa && _roteiroDivino.Count == BillsEWhis.FalasDaDerrota.Length + 2,
				  $"{naFila} na fila antes, {_roteiroDivino.Count} depois");
		BwRecolher(despertador);
		forjados.Remove(despertador);

		// (a derrota de cima foi so pra olhar a fila: a historia volta pra "na Terra", e os dois renascem la)
		ZerarBills();
		_visita.Fase = FaseDaVisita.NaTerra;
		SalvarBills();
		BwPassar(1);
		b = _bills.Corpo!;
		w = _whis.Corpo!;

		// ---- parado: o Bills dorme e DA pra bater; o Whis nunca ----
		AfirmarBw("o Bills COCHILA: sem mente (estatua), mas atacavel -- e o convite",
				  _bills.Modo == ModoDivino.Cochilando && b.Cerebro == null && !b.Combate.Intocavel);
		AfirmarBw("o Whis esta parado e e INTOCAVEL (ninguem o enfrenta por conta propria)",
				  _whis.Modo == ModoDivino.Parado && w.Cerebro == null && w.Combate.Intocavel);
		AfirmarBw("os dois nao perdem membro, e o golpe deles DERRUBA (nao e letal)",
				  b.Combate.MembrosFirmes && w.Combate.MembrosFirmes && !b.Combate.Letal && !w.Combate.Letal);

		// ---- ninguem por perto e atacado: um novato a tres tiles nao e presa ----
		ServerPlayer novato = BwForjar("Novato", "Human", TerraDaVisita, new Vec2(b.Pos.X + 96, b.Pos.Y), 10, forjados);
		BwPassar(2);
		AfirmarBw("um novato parado a tres tiles NAO e atacado (ele nao caca ninguem)",
				  _bills.Modo == ModoDivino.Cochilando && b.Cerebro == null && b.Papel!.PresaDoRoteiro == 0);

		// ---- SO GENTE o acorda: um corpo do mundo (com papel de NPC) que o acerte nao entra na briga ----
		ServerPlayer? bicho = NascerNpc("cidadao", TerraDaVisita, new Vec2(b.Pos.X + 64, b.Pos.Y + 64), 7_101_199);
		if (bicho == null) AfirmarBw("(montagem) um NPC do mundo nasceu ao lado dele", false);
		else
		{
			b.UltimoAgressor = bicho.Id;
			BwPassar(0.2);
			AfirmarBw("um NPC DO MUNDO que o acerte NAO o tira do cochilo (o pedido e 'caso os players derrotem ele')",
					  _bills.Modo == ModoDivino.Cochilando && b.Cerebro == null && _desafiantesNaTerra.Count == 0);
			BichoAcordaOBillsDeTeste = true;
			try
			{
				b.UltimoAgressor = bicho.Id;
				BwPassar(0.2);
				AfirmarBw("(defeito injetado: qualquer corpo o acorda) o NPC entra na briga e o Bills parte pra cima dele -- a afirmacao de cima reprova",
						  _bills.Modo == ModoDivino.Lutando && _desafiantesNaTerra.Contains(bicho.Id));
			}
			finally { BichoAcordaOBillsDeTeste = false; }
			RemoverNpc(bicho);
			CarregarBills();
			BwPassar(1);
			b = _bills.Corpo!;
			w = _whis.Corpo!;
		}

		// ---- quem bate acorda: pelo SOCO (o funil de agressao) ----
		ServerPlayer a1 = BwForjar("Valente", "Human", TerraDaVisita, new Vec2(b.Pos.X - 64, b.Pos.Y), 2e9, forjados);
		EscutaDeFalas!.Clear();
		MarcarAgressao(b, a1);
		BwPassar(0.2);
		AfirmarBw("quem BATE nele o acorda: ele ganha mente e a presa dele e quem bateu",
				  _bills.Modo == ModoDivino.Lutando && b.Cerebro != null && PresaDoNpc(b)?.Id == a1.Id, $"{_bills.Modo}, presa {PresaDoNpc(b)?.Name}");
		AfirmarBw("...e ele reclama de ter sido acordado (uma das falas de acordar, na boca dele)",
				  EscutaDeFalas.Any(e => e.Quem == b.Id && BillsEWhis.FalasDeAcordar.Contains(e.Texto)));
		AfirmarBw("...o novato ao lado CONTINUA fora da briga", PresaDoNpc(b)?.Id != novato.Id);

		// ---- e pelo caminho que so escreve o autor (`UltimoAgressor`, sem rancor) -- e ele revida do mesmo jeito ----
		// (2026-12-10, o pedido 379) Era o caminho do RAIO; hoje o impacto do tiro de ki passa pelo funil e acende o rancor tambem. A cena
		// continua valendo pelos escritores crus que sobram: o `DestructionExplosion`, a `RajadaDoDisplay` quando o dano sai cedo e
		// (2026-12-11, o pedido 380) o impacto do tiro de ARMA, que ficou como era.
		ServerPlayer a2 = BwForjar("Atirador", "Human", TerraDaVisita, new Vec2(b.Pos.X + 320, b.Pos.Y), 2e9, forjados);
		b.RancorAte = 0;
		b.UltimoAgressor = a2.Id;
		BwPassar(0.2);
		AfirmarBw("quem o acerta de LONGE (ki: so o `UltimoAgressor`, sem rancor de soco) tambem vira presa",
				  PresaDoNpc(b)?.Id == a2.Id, $"presa {PresaDoNpc(b)?.Name}");

		// ---- quem ele derruba sai da briga; quem sobra, continua ----
		EscutaDeFalas.Clear();
		a2.Combate.Nocautear(60);
		BwPassar(0.2);
		AfirmarBw("derrubado o atirador, a presa volta a ser quem ainda esta de pe na briga",
				  PresaDoNpc(b)?.Id == a1.Id, $"presa {PresaDoNpc(b)?.Name}");
		AfirmarBw("...e ele comenta a queda", EscutaDeFalas.Any(e => e.Quem == b.Id && BillsEWhis.FalasDeDerrubar.Contains(e.Texto)));

		// ---- o territorio: quem sai dele deixa de ser perseguido ----
		Vec2 antes = a1.Pos;
		a1.Pos = new Vec2(_bills.Posto.X + (BillsEWhis.TerritorioTiles + 5) * ZoneCollision.TileSize, _bills.Posto.Y);
		BwPassar(0.2);
		AfirmarBw("quem sai do territorio (40 tiles do cochilo) deixa de ser perseguido -- ele nao e arrastado pelo mapa",
				  b.Papel!.PresaDoRoteiro == 0 && b.Cerebro == null);
		a1.Pos = antes;
		BwPassar(0.2);
		AfirmarBw("...e voltando ao territorio a briga continua", PresaDoNpc(b)?.Id == a1.Id);

		// ---- todo mundo no chao: ele volta a dormir INTEIRO, no posto ----
		b.Combate.Corpo.Partes[0].Vida *= 0.5;
		b.Combate.SincronizarVida();
		b.Pos = new Vec2(_bills.Posto.X + 200, _bills.Posto.Y);
		a1.Combate.Nocautear(60);
		BwPassar(BillsEWhis.SegundosAteVoltarACochilar - 1);
		AfirmarBw("sem ninguem de pe ele ESPERA uns segundos antes de desistir da briga (ainda nao voltou)",
				  _bills.Modo == ModoDivino.Lutando && b.Cerebro == null);
		BwPassar(1.1);
		AfirmarBw("...e entao DESISTE da briga: larga o kit e VOLTA ANDANDO pro cochilo (ou ja chegou, se o caminho era curto)",
				  _bills.Modo is ModoDivino.Voltando or ModoDivino.Cochilando && b.Cerebro == null && !EhDeusDaDestruicao(b), $"{_bills.Modo}");
		for (int i = 0; i < 30 * 14 && _bills.Modo != ModoDivino.Cochilando; i++) TickDeBills(Protocol.TickSeconds);
		AfirmarBw("...e chegando la volta a cochilar: no posto, inteiro e sem mente",
				  _bills.Modo == ModoDivino.Cochilando && (b.Pos - _bills.Posto).Length < 1 && b.Ficha.HP >= 99.9 && b.Cerebro == null,
				  $"{_bills.Modo}, HP {b.Ficha.HP:0.0}, a {(b.Pos - _bills.Posto).Length:0} px do posto");
		AfirmarBw("...e quem levantar ao lado dele NAO e atacado de novo (so volta a briga quem bater de novo)",
				  ((Func<bool>)(() => { a1.Combate.Levantar(); BwPassar(0.5); return b.Papel!.PresaDoRoteiro == 0 && b.Cerebro == null && _bills.Modo == ModoDivino.Cochilando; }))());

		// ---- ele nao morre: o golpe que mataria o DERRUBA ----
		foreach (BodyPart p in b.Combate.Corpo.Partes) p.Vida = 0;
		b.Combate.SincronizarVida();
		bool morreu = b.Combate.Morrer();
		AfirmarBw("o golpe que MATARIA o derruba: `Morrer` e negado, ele cai nocauteado e continua vivo",
				  !morreu && !b.Ficha.dead && b.Ficha.KO, $"morreu={morreu} dead={b.Ficha.dead} KO={b.Ficha.KO}");
		b.Combate.Levantar();
		RestaurarODivino(b);
	}

	// =====================================================================
	// AS FERRAMENTAS DAS LUTAS DE VERDADE (o kit e o Whis): o MUNDO anda, e nao so o tique deles
	// =====================================================================

	/// <summary>O relogio de parede da bancada (as cargas, as recargas e os gestos do kit sao em milissegundos).</summary>
	private long _bwRelogioBase;
	private double _bwAndado;

	/// <summary>A faixa de chao firme das cenas da Terra, achada uma vez.</summary>
	private Vec2? _bwCorredor;

	/// <summary>Em algum tique das lutas da Terra o Bills esteve na Fury?</summary>
	private bool _bwViuAFury;

	/// <summary>
	/// Tantos segundos de MUNDO pelos tiques de producao, na ordem do `Tick()`: as grades, o combate, o tique deles,
	/// AS MENTES (`TickDosCorposSemDono` -- e daqui que sai TODA decisao do Bills: a bancada nunca aperta um verb do
	/// kit por ele), o arremesso, o agarrao, os tiros e o pulso que solta os tiros do kit. Para no tique em que
	/// `ateQue` responde sim, e devolve se respondeu.
	/// </summary>
	private bool BwLutar(double segundos, Func<bool>? ateQue = null)
	{
		int n = Math.Max(1, (int)Math.Round(segundos / Protocol.TickSeconds));
		for (int i = 0; i < n; i++)
		{
			_bwAndado += Protocol.TickSeconds * 1000.0;
			AdiantoDoRelogioDeTeste = _bwRelogioBase + (long)_bwAndado;
			MontarAsGrades();
			TickCombate(Protocol.TickSeconds);
			TickDeBills(Protocol.TickSeconds);
			TickDosCorposSemDono(Protocol.TickSeconds);
			TickDoEmpurrao();
			TickDoAgarrao(Protocol.TickSeconds);
			TickDosProjeteis(Protocol.TickSeconds);
			PulsoDoKitDoDeus();
			if (_visita.Fase == FaseDaVisita.NaTerra && _bills.Corpo is { } b && b.Forma.Atual == BillsEWhis.IdDaFury) _bwViuAFury = true;
			if (ateQue != null && ateQue()) return true;
		}
		return false;
	}

	/// <summary>Os tiros VIVOS deste dono, na zona dele, com este dom (o do Fury derruba a guarda; o da esfera e o Hakai).</summary>
	private int BwTiros(ServerPlayer dono, DomDeProjetil dom) =>
		ProjeteisDaZona(dono.Zone.Hash).Count(p => p.Vivo && p.Dono == dono.Id && p.Dom == dom);

	private void BwLimparOsTiros(ZoneKey zona)
	{
		foreach (Projetil p in ProjeteisDaZona(zona.Hash).ToList())
			if (p.Vivo) Matar(p, FimDeProjetil.Apagou);
		TickDosProjeteis(Protocol.TickSeconds);
	}

	/// <summary>O que este corpo pode atirar de longe AGORA, do jeito que o cerebro dele le (os ids, na ordem).</summary>
	private string BwArsenal(ServerPlayer npc)
	{
		Arsenal a = LerCapacidades(npc).DeLonge;
		return string.Join(", ", Enumerable.Range(0, a.Quantas).Select(i => a[i].Id));
	}

	/// <summary>
	/// A PONTA OESTE de uma faixa de chao firme na Terra, o mais perto do cochilo dele: tres fileiras, tres celulas pra
	/// oeste dela e `tiles` pra leste. As cenas de tiro precisam de linha livre, e o posto de verdade so garante a clareira.
	/// </summary>
	private Vec2? BwCorredorNaTerra(int tiles)
	{
		if (MapaDaZonaOuCatalogo(TerraDaVisita) is not { } mapa) return null;
		const float T = ZoneCollision.TileSize;
		int cx0 = (int)MathF.Floor(_bills.Posto.X / T), cy0 = (int)MathF.Floor(_bills.Posto.Y / T);
		for (int r = 0; r <= 70; r++)
			for (int dy = -r; dy <= r; dy++)
				for (int dx = -r; dx <= r; dx++)
				{
					if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
					bool livre = true;
					for (int i = -3; i <= tiles && livre; i++)
						for (int j = -1; j <= 1 && livre; j++)
							livre = mapa.ServeDeChao(cx0 + dx + i, cy0 + dy + j);
					if (livre) return mapa.CentroDaCelula(cx0 + dx, cy0 + dy);
				}
		return null;
	}

	/// <summary>
	/// (2026-10-30) O PEDIDO 176 -- o dono: *"Bills assim como vilões de saga, deveria ter stats acima do jogador mais forte, e por ser um dos
	/// chefes mais fortes  skills no maximo"*, depois do relato do one shot (um SSJ4 de 100 bilhoes, uma tecnica customizada de potencia 12 e o
	/// Shattering the Limit). O mais forte do servidor e o HOST, com os oito atributos no teto (R 39,9: o `E` no pico do teto suave, ~10) -- um
	/// corpo forjado sem dono na tela nao conta como jogador. Tres reguas: os oito stats de combate do Bills 25% acima dos dele (o 1,25x do
	/// atributo cru o deixava IGUAL), as skills de armadura de ki no nivel 100 (e a armadura que vem delas), e a batida do caso do dono.
	/// Os atributos e as pericias do host voltam no fim, e o piso do Bills com eles.
	/// </summary>
	private void BwOPedido176(ServerPlayer pl)
	{
		GD.Print("[bills] ---- 2e) (o pedido 176) o Bills acima do mais forte, com as skills no maximo");
		if (BwCenaNaTerra() is not { } cena) { AfirmarBw("(montagem) a cena da Terra do pedido 176", false); return; }
		ServerPlayer b = cena.B;
		Fighter fb = b.Ficha, fj = pl.Ficha;
		var crus = (fj.physoff, fj.physdef, fj.technique, fj.kioff, fj.kidef, fj.kiskill, fj.speed, fj.magiskill);
		var pericias = (fj.kidefenseskill, fj.beamskill, fj.kieffusionskill);
		double expressoDoBills = fb.expressedBP;
		try
		{
			fj.FixarAtributos(39.9, 39.9, 39.9, 39.9, 39.9, 39.9, 39.9, 39.9);
			fj.kidefenseskill = fj.beamskill = fj.kieffusionskill = 100;
			DarODobroAoChefe(b);
			// O TANQUE DA ARMADURA DE KI ENCHE UM PONTO POR STATIFY (o `superkiarmor` ate o `kiarmor`): no jogo o Bills nasce com o servidor e ja
			// esta cheio quando alguem o acorda; aqui, cem passos.
			for (int i = 0; i < 100; i++) fb.Statify();

			double[] dele = [fb.Ephysoff, fb.Ephysdef, fb.Etechnique, fb.Ekioff, fb.Ekidef, fb.Ekiskill, fb.Espeed, fb.Emagiskill];
			double[] doForte = [fj.Ephysoff, fj.Ephysdef, fj.Etechnique, fj.Ekioff, fj.Ekidef, fj.Ekiskill, fj.Espeed, fj.Emagiskill];
			string L(double[] v) => string.Join("/", v.Select(x => x.ToString("0.00")));
			AfirmarBw("(o pedido 176) **O BILLS FICA 25% ACIMA DO MAIS FORTE NOS STATS DE COMBATE** (os oito): contra o jogador NO TETO (o stat de combate ~10), o 1,25x do atributo cru o deixava igual a ele",
					  Enumerable.Range(0, 8).All(i => dele[i] >= 1.25 * doForte[i] - 1e-6), $"Bills {L(dele)} x o mais forte {L(doForte)}");

			// A SKILL DE ARMADURA QUE ELE PODE TER: a Basic Ki Effusion (sub-arvore Effusive Mastery). A Basic Ki Efficiency traria o buff
			// Efficiency pro cerebro e fica de fora (ver a regua de baixo); a Perfect Defense Mastery e tier 6 numa sub-arvore que para no tier 4 --
			// trancada pra todo mundo neste port.
			string faltam = b.Livro.Sabe("/datum/skill/mind/Basic_Ki_Effusion") && b.Niveis.Nivel("/datum/skill/mind/Basic_Ki_Effusion") >= 100 ? "" : "Basic_Ki_Effusion";
			AfirmarBw("(o pedido 176) **AS SKILLS DELE NO MAXIMO**: as maestrias e passivas das arvores dele no nivel 100 -- a Basic Ki Effusion inclusive, na sub-arvore Effusive Mastery --, e a armadura de ki dele chega a 20 (era 0)",
					  faltam.Length == 0 && fb.kiarmor >= 19 && fb.Esuperkiarmor >= 19,
					  $"faltam [{faltam}]; kiarmor {fb.kiarmor:0.#}, armadura no combate {fb.Esuperkiarmor:0.#}; {b.Livro.Aprendidas.Count} skills");

			// E NENHUMA TECNICA NOVA PRO CEREBRO: a vocacao inteira trazia dezesseis de longe (o Masenko, a Death Ball, o Kienzan, a Hellzone...) e
			// trinta e sete de perto (o Wolf Fang Fist, o Zanzoken Rush, o Hold, a Ki Blade...) -- e ele largava o kit do Deus da Destruicao e
			// passeava a luta pelo mapa (as r1 e r2 do ag/billsforte derrubaram as cenas do kit e a do Whis assim).
			string[] novidades = ["Masenko", "Death_Ball", "Kienzan", "Hellzone_Grenade", "Wolf_Fang_Fist", "Zanzoken_Rush", "Hold", "Ki_Blade", "Efficiency"];
			string sabe = string.Join(", ", novidades.Where(v => SabeTecnica(b, v)));
			AfirmarBw("(o pedido 176) ...e NENHUMA TECNICA NOVA PRO CEREBRO: ele luta como lutava -- o kit do Deus da Destruicao, sem o Masenko, a Death Ball, o Wolf Fang Fist, o Zanzoken Rush, o Hold, a Ki Blade e o Efficiency das sub-arvores",
					  sabe.Length == 0, $"sabe [{sabe}]; arsenal de longe [{BwArsenal(b)}]");

			// O CASO DO DONO: o raio de potencia 12 com o Shattering the Limit (o BP do tiro em dobro) de um SSJ4 de 100 bilhoes -- o host no teto,
			// com as pericias de raio em 100 --, no Bills da Terra de 300 bilhoes. Por ponto do botao de ki (o pedido 177 o baixou pra 1).
			fb.expressedBP = BillsEWhis.PoderNaTerra;
			double mods = Projetil.ModsDoTiro(fj, TipoDeProjetil.Beam) * 12;
			double batida = DanoDeKi.Final(mods, 12, 0, 2 * 100e9, b.Combate, bloqueando: false);
			AfirmarBw("(o pedido 176) **O CASO DO DONO NAO E MAIS UM GOLPE SO**: a batida do raio de potencia 12 com o Shattering the Limit, de um SSJ4 de 100 bilhoes no teto dos stats, tira do Bills da Terra menos de 30 por ponto do botao de ki (eram 120-170 num membro de 100)",
					  batida < 30 * DanoDeKi.DanoGlobalDeKi, $"{batida:0.0} por batida (botao de ki {DanoDeKi.DanoGlobalDeKi:0.##})");
		}
		finally
		{
			(fj.physoff, fj.physdef, fj.technique, fj.kioff, fj.kidef, fj.kiskill, fj.speed, fj.magiskill) = crus;
			(fj.kidefenseskill, fj.beamskill, fj.kieffusionskill) = pericias;
			fj.Statify();
			fb.expressedBP = expressoDoBills;
			DarODobroAoChefe(b);   // o piso volta a ser o de quem joga de verdade
		}
	}

	/// <summary>
	/// 2f) (2026-10-30, o pedido 181) AS BOLAS DE KI DO BILLS: a esfera do Hakai PEQUENA, e a bola que elas sao -- o dono, *"As bolas de ki q
	/// o bills jogar devem ter o mesmo efeito da esfera de destruicao porem pequenas e dando menos dano e funcionando como uma bola de ki
	/// normal, so mudando a skin dela"*. O funil e o de producao (`Disparar`, com o verb da tecnica): a Basic Blast do Bills, a do Whis (o
	/// mesmo palco, e nao e o Bills) e o Ki Wave do Bills (um raio, que fica como era).
	/// </summary>
	private void BwOPedido181()
	{
		GD.Print("[bills] ---- 2f) (o pedido 181) as bolas de ki do Bills vestem a esfera do Hakai, pequena");
		if (BwCenaNaTerra() is not { } cena) { AfirmarBw("(montagem) a cena da Terra do pedido 181", false); return; }
		(ServerPlayer b, ServerPlayer w) = (cena.B, cena.W);
		var bola = new ReceitaDeProjetil { Tipo = TipoDeProjetil.Blast, BaseDano = 1, Velocidade = 1 };
		Projetil doBills = Disparar(b, bola, rumoDado: new Vec2(1, 0), verbo: "Basic_Blast");
		Projetil doWhis = Disparar(w, bola, rumoDado: new Vec2(1, 0), verbo: "Basic_Blast");
		Projetil raio = Disparar(b, new ReceitaDeProjetil { Tipo = TipoDeProjetil.Beam, BaseDano = 1, Velocidade = 1 }, rumoDado: new Vec2(1, 0),
								 verbo: "Ki_Wave");
		AfirmarBw("(o pedido 181) **AS BOLAS DE KI DO BILLS VESTEM A ESFERA DO HAKAI, PEQUENA**: a Basic Blast dele sai com a `HakaiFuria` (a "
				  + "menor), e e a bola de sempre -- o dano, o tamanho, sem engolir ninguem; a do Whis e o Ki Wave do Bills ficam como eram",
				  doBills.Arte == ArteDeKi.HakaiFuria && Math.Abs(doBills.BaseDano - 1) < 1e-9 && Math.Abs(doBills.EscalaVisual - 1) < 1e-9
				  && !doBills.EsferaGrande && !doBills.Engole && doWhis.Arte != ArteDeKi.HakaiFuria && raio.Arte != ArteDeKi.HakaiFuria,
				  $"Bills {doBills.Arte} (base {doBills.BaseDano}, escala {doBills.EscalaVisual}); Whis {doWhis.Arte}; Ki Wave do Bills {raio.Arte}");
		BwLimparOsTiros(TerraDaVisita);
	}

	/// <summary>
	/// A CENA DA TERRA, do zero: os tiros somem, os dois renascem (o Bills cochilando), e os POSTOS vao pra faixa de
	/// chao firme -- o do Bills NO MEIO dela (doze tiles livres a oeste, catorze a leste: quem a cena poe a leste dele
	/// tem linha livre, e o Whis, que recua pro lado em que esta, tem chao pra recuar sem atravessar a luta), o do
	/// Whis a `whisEm` tiles dele na mesma fileira. Nulo se nao montou.
	/// </summary>
	private (ServerPlayer B, ServerPlayer W, Vec2 Ponta)? BwCenaNaTerra(float whisEm = -1)
	{
		const float T = ZoneCollision.TileSize;
		BwLimparOsTiros(TerraDaVisita);
		CarregarBills();
		BwPassar(1);
		if (_bills.Corpo is not { } b || _whis.Corpo is not { } w) return null;
		_bwCorredor ??= BwCorredorNaTerra(26);
		if (_bwCorredor is not { } oeste) return null;
		Vec2 ponta = oeste + new Vec2(12 * T, 0);

		_bills.Posto = ponta;
		b.Pos = ponta;
		_whis.Posto = ponta + new Vec2(whisEm * T, 0);
		w.Pos = _whis.Posto;
		_ladoDoBills = null;
		return (b, w, ponta);
	}

	// =====================================================================
	// 2b) O KIT NA TERRA -- cada habilidade, pedida pelo CEREBRO dele e cumprida pelos verbs do kit
	// =====================================================================
	private void BwOKitNaTerra(List<ServerPlayer> forjados)
	{
		GD.Print("[bills] ---- 2b) o kit do Deus da Destruicao na luta da Terra (30%, sem a Fury): cada habilidade pelo caminho da IA");
		const float T = ZoneCollision.TileSize;
		var cena = new List<ServerPlayer>();
		ServerPlayer b = null!, w = null!;
		Vec2 ponta = default;
		List<string> avisos = [];
		List<string>? avisosDeAntes = EscutaDeAvisos;

		// (2026-10-23) OS CORPOS DESTAS CENAS ACOMPANHAM O PODER DELE NA TERRA. Elas foram escritas contra o Bills de 150 bilhoes
		// (2026-10-11), e o que medem depende da RAZAO de poder (o dano do soco e quem cai, a guarda, o criterio da anulacao e o do
		// Hakai): com os 300 bilhoes de hoje e os corpos no numero velho, o bote da cena (e2) passou a pegar o proprio Parrudo, e nao o
		// curioso parado na frente dele (rodada r1 do agente `billswhis`, duas vezes, em dois universos). A escala devolve a cada cena
		// a razao com que ela foi escrita: o que estas reguas medem e o kit, e nao o numero dele (esse e das reguas 23T).
		double escalaDasCenas = BillsEWhis.PoderNaTerra / 150e9;
		ServerPlayer Por(string nome, Vec2 onde, double bp)
		{
			ServerPlayer c = BwForjar(nome, "Human", TerraDaVisita, onde, bp * escalaDasCenas, forjados);
			cena.Add(c);
			return c;
		}
		bool Cena()
		{
			DevolverOReunir();
			foreach (ServerPlayer c in cena) { BwRecolher(c); forjados.Remove(c); }
			cena.Clear();
			avisos = [];
			EscutaDeAvisos = avisos;
			if (BwCenaNaTerra() is not { } nova) { AfirmarBw("(montagem) a cena da Terra: os dois renascidos, e uma faixa de chao firme perto do cochilo", false); return false; }
			(b, w, ponta) = nova;
			return true;
		}
		// SEM KI **E SEM SABER REUNI-LO** (v0.2.1, item 22). O Ki zerado e o jeito desta familia de dizer "ele nao
		// atira: a cena e a do corpo a corpo". Desde a regra *"se afastar e carregar o ki pra continuar lutando"*, um
		// cerebro de Ki baixo e vigor cheio LARGA a luta pra carregar -- e a cena que media o agarrao via um Bills de
		// costas, no plano `Recuperar`. Entao a cena tira as duas coisas, e `Cena()` devolve o saber ao corpo.
		double sabiaReunir = 0;
		ServerPlayer? semReunir = null;
		void DevolverOReunir()
		{
			if (semReunir != null) semReunir.Ficha.MeditateGivesKiRegen = sabiaReunir;
			semReunir = null;
		}
		void SemKi()
		{
			if (semReunir != b)
			{
				DevolverOReunir();
				semReunir = b;
				sabiaReunir = b.Ficha.MeditateGivesKiRegen;
			}
			b.Ficha.Ki = 0;
			b.Ficha.MeditateGivesKiRegen = 0;
		}
		void DePe(ServerPlayer c) { if (c.Ficha.HP < 70 && !c.Ficha.KO && !c.Ficha.dead) c.Combate.Curar(); }

		_bwViuAFury = false;
		// (2026-10-25) AS CENAS DO KIT PESAM O KIT, com o poder fixo de quando foram escritas: o Bills que acompanha quem o enfrenta (o
		// "Parrudo" desta familia passa do trilhao, e o faria vestir o Ultra Ego) tem a familia dele, a 2d (`BwATerraQueAcompanha`). E os
		// QUATRO MINUTOS tambem: uma cena longa daqui o deixaria satisfeito no meio dela (a r1 da furiabills viu isso na 2c).
		BillsEWhis.TerraSemAcompanharDeTeste = BillsEWhis.TerraSemSatisfacaoDeTeste = true;
		try
		{
			// ---------------------------------------------------------------- (a) acordado: o kit armado, sem a Fury
			if (!Cena()) return;
			AfirmarBw("(controle) COCHILANDO ele nao carrega o kit: o corpo nao responde como o Deus, e o arsenal so tem o que ele sabe de livro",
					  _bills.Modo == ModoDivino.Cochilando && !EhDeusDaDestruicao(b) && !LerCapacidades(b).KitDoDeus && !BwArsenal(b).Contains(KitDoDeus.VerbFuria),
					  BwArsenal(b));

			ServerPlayer saco = Por("Saco", ponta + new Vec2(12 * T, 0), 100e9);
			MarcarAgressao(b, saco);
			BwLutar(0.1);
			string arsenal = BwArsenal(b);
			AfirmarBw("ACORDADO NA TERRA ele carrega o KIT do Deus da Destruicao: o corpo responde como o Deus (sem escrever no trono), o cerebro sabe do kit, e os DOIS tiros entram no arsenal ao lado do que ele sabe de livro",
					  _bills.Modo == ModoDivino.Lutando && EhDeusDaDestruicao(b) && TronoVago(BillsEWhis.CargoDoBills) && LerCapacidades(b).KitDoDeus
					  && arsenal.Contains(KitDoDeus.VerbFuria) && arsenal.Contains(KitDoDeus.VerbEsfera) && !SemHakai(b), arsenal);
			AfirmarBw("23T6. ...e SEM A FURY (\"menos o fury\"): a forma e a de repouso, e o poder continua cravado nos 30% (300 bilhoes, dono 2026-10-23) -- o base e o expresso",
					  b.Forma.Atual == Catalogo.IdDoPiso(Perfil(b)) && Math.Abs(b.Ficha.BP - 300e9) < 1 && BwPerto(b.Ficha.expressedBP, 300e9, 0.03),
					  $"forma '{b.Forma.Atual}', base {b.Ficha.BP:N0}, expresso {b.Ficha.expressedBP:N0}");

			// ---------------------------------------------------------------- (b) quando atira: o Fury
			double ki0 = b.Ficha.Ki;
			bool viuEsfera = false;
			bool atirou = BwLutar(8, () => { viuEsfera |= BwTiros(b, DomDeProjetil.Hakai) > 0; return BwTiros(b, DomDeProjetil.DerrubaAGuarda) > 0; });
			AfirmarBw("QUANDO ATIRA -- alvo de pe a doze tiles (na janela do Fury, fora da da esfera), linha livre: o cerebro pede o DESTRUCTION GOD'S FURY, o verb cobra o Ki e a bola nasce com o dom de derrubar a guarda",
					  atirou && !viuEsfera && b.Ficha.Ki < ki0, $"plano {b.Cerebro?.Atual}, ki {ki0:0.#} -> {b.Ficha.Ki:0.#} de {b.Ficha.MaxKi:0.#}, arsenal [{arsenal}]");

			// ---------------------------------------------------------------- (c) quando atira: a esfera
			if (!Cena()) return;
			ServerPlayer parado = Por("Parado", ponta + new Vec2(5 * T, 0), 100e9);
			MarcarAgressao(b, parado);
			bool esfera = BwLutar(8, () => BwTiros(b, DomDeProjetil.Hakai) > 0);
			AfirmarBw("...e com o alvo PARADO a cinco tiles (a metade de dentro da janela dela) o tiro escolhido e a DESTROYER SPHERE: a bola nasce com o dom do HAKAI",
					  esfera, $"plano {b.Cerebro?.Atual}, ki {b.Ficha.Ki:0.#} de {b.Ficha.MaxKi:0.#}, arsenal [{BwArsenal(b)}]");

			BillsEWhis.HakaiDesligadoDeTeste = true;
			try
			{
				if (!Cena()) return;
				parado = Por("Parado", ponta + new Vec2(5 * T, 0), 100e9);
				MarcarAgressao(b, parado);
				viuEsfera = false;
				bool fury = BwLutar(8, () => { viuEsfera |= BwTiros(b, DomDeProjetil.Hakai) > 0; return BwTiros(b, DomDeProjetil.DerrubaAGuarda) > 0; });
				BwLutar(3, () => { viuEsfera |= BwTiros(b, DomDeProjetil.Hakai) > 0; return false; });
				AfirmarBw("(a chave `HakaiNaTerra` virada) a MESMA cena sem o Hakai: a esfera sai do arsenal (ela E o Hakai a distancia) e o tiro que nasce e o Fury -- nenhuma esfera em onze segundos",
						  fury && !viuEsfera && SemHakai(b) && !BwArsenal(b).Contains(KitDoDeus.VerbEsfera) && BwArsenal(b).Contains(KitDoDeus.VerbFuria), BwArsenal(b));
			}
			finally { BillsEWhis.HakaiDesligadoDeTeste = false; }

			// ---------------------------------------------------------------- (d) quando anula
			if (!Cena()) return;
			saco = Por("Saco", ponta + new Vec2(14 * T, 0), 100e9);
			MarcarAgressao(b, saco);
			BwLutar(1.2, () => { SemKi(); return false; });   // (sem Ki ele nao atira: nenhum tiro dele no caminho do que vem)
			ServerPlayer fraco = Por("AtiradorFraco", ponta + new Vec2(9 * T, T), 50e9);
			ServerPlayer forte = Por("AtiradorForte", ponta + new Vec2(9 * T, -T), 300e9);   // (o dobro do Bills da Terra, pela escala da cena)
			var bola = new ReceitaDeProjetil { Tipo = TipoDeProjetil.Blast, BaseDano = 0.05, Velocidade = 1, AlcanceTiles = 60, Deflectivel = false };
			double hp0 = b.Ficha.HP;
			Projetil doFraco = Disparar(fraco, bola, rumoDado: new Vec2(-1, 0), deOnde: b.Pos + new Vec2(6 * T, 0));
			BwLutar(1.5, () => { SemKi(); return !doFraco.Vivo; });
			bool recarga = _kitDoDeus.TryGetValue(b.Id, out EstadoDoKit? kit) && kit.AnulacaoProntaEmMs > NowMs();
			AfirmarBw("QUANDO ANULA -- um ataque de ki MAIS FRACO vindo pra cima dele: o cerebro pede a ENERGY NULLIFICATION, o tiro deixa de existir antes de encostar e a recarga de cinco minutos arma",
					  doFraco is { Vivo: false, Fim: FimDeProjetil.Apagou } && recarga && Disse(avisos, "DEIXAM DE EXISTIR") && b.Ficha.HP >= hp0 - 1e-6,
					  $"fim {doFraco.Fim}, recarga {recarga}, HP {hp0:0.0} -> {b.Ficha.HP:0.0} | {Ultimos(avisos)}");

			// (a recarga agora esta armada: pra a segunda prova o relogio do kit volta -- o que se mede e o CRITERIO, nao a recarga)
			if (kit != null) kit.AnulacaoProntaEmMs = 0;
			Projetil doForte = Disparar(forte, bola, rumoDado: new Vec2(-1, 0), deOnde: b.Pos + new Vec2(6 * T, 0));
			BwLutar(1.5, () => { SemKi(); return !doForte.Vivo; });
			AfirmarBw("...e o ataque que carrega MAIS poder que ele NAO e anulado (o criterio do verb): o cerebro nem gasta o gesto, e a recarga nao arma",
					  (doForte.Vivo || doForte.Fim != FimDeProjetil.Apagou) && kit is { AnulacaoProntaEmMs: 0 }, $"vivo {doForte.Vivo}, fim {doForte.Fim}");

			// ---------------------------------------------------------------- (e) quando agarra e peteleca
			if (!Cena()) return;
			ServerPlayer parrudo = Por("Parrudo", ponta + new Vec2(T, 0), 900e9);
			MarcarAgressao(b, parrudo);
			b.Knockback = false;   // (os socos dele nao arremessam nesta cena: o alvo fica onde esta ate o peteleco)
			bool agarrou = false, soltou = false;
			double inicio = _bwAndado, agarrouAos = -1;
			Vec2 noBote = default, doBills = default;
			// (v0.2.1) SEM O REPERTORIO DE LUTA NAS DUAS CENAS DO BOTE (esta e a de baixo): o Bills sabe punhos nomeados,
			// e o punho nomeado ANDA ate o alvo marcado e agarra por conta propria -- o que se mede aqui e a receita do
			// KIT (quando ele agarra, e o que faz com quem agarrou). A chave volta no `finally` da cena de baixo e no
			// do metodo.
			Cerebro.SemRepertorioDeTeste = true;
			BwLutar(18, () =>
			{
				SemKi();   // (sem Ki ele nao atira: a cena e a do corpo a corpo)
				DePe(parrudo);
				if (!agarrou && parrudo.AgarradoPorId == b.Id)
				{
					agarrou = true;
					agarrouAos = (_bwAndado - inicio) / 1000;
					noBote = parrudo.Pos;
					doBills = b.Pos;
				}
				soltou |= agarrou && parrudo.AgarradoPorId == 0;
				return soltou;
			});
			int tiquesDoVoo = parrudo.TiquesIniciaisDoVoo, noAr = parrudo.TiquesDeVoo;
			double forcaDoVoo = parrudo.ForcaDoVoo;
			string naFrente = string.Join(",", ZoneList(TerraDaVisita.Hash).Where(o => o != parrudo && o != b && (o.Pos - noBote).Length < 4 * T).Select(o => o.Name));
			float voou = 0;
			BwLutar(1.2, () => { SemKi(); voou = Math.Max(voou, (parrudo.Pos - noBote).Length); return false; });
			AfirmarBw("QUANDO AGARRA E PETELECA -- colado num alvo de pe (e sem Ki pra atirar): depois de uns segundos de soco o cerebro pede o AGARRAR do jogador e, com a presa nos bracos, o POWER FLICK -- ela e solta e ARREMESSADA com os numeros do kit (nove tiques, a forca e o poder dele)",
					  agarrou && soltou && Disse(avisos, "PETELECO") && agarrouAos >= Cerebro.SegundosAteOPrimeiroPeteleco - 0.6
					  && tiquesDoVoo == KitDoDeus.FlickTiquesDeVoo && Math.Abs(forcaDoVoo - b.Ficha.expressedBP) <= b.Ficha.expressedBP * 0.05 && voou > 2 * T,
					  $"agarrou aos {agarrouAos:0.0} s (Bills em {doBills.X:0},{doBills.Y:0}; presa em {noBote.X:0},{noBote.Y:0}; por perto: [{naFrente}]), voo de {tiquesDoVoo} tiques (no ar: {noAr}), forca {forcaDoVoo:N0}, voou {voou / T:0.0} tiles, plano {b.Cerebro?.Atual} | {Ultimos(avisos.Where(t => t.Contains("PETELECO") || t.Contains("agarra")).ToList())}");

			// ---------------------------------------------------------------- (e2) o bote que pega OUTRO corpo
			if (!Cena()) return;
			parrudo = Por("Parrudo", ponta + new Vec2(1.1f * T, 0), 900e9);
			ServerPlayer curioso = Por("Curioso", ponta + new Vec2(0.7f * T, 0), 900e9);   // (nunca bateu nele: esta so no caminho)
			MarcarAgressao(b, parrudo);
			b.Knockback = false;
			bool pegouOCurioso = false, largou = false;
			// (2026-10-12) SEM A PISCADA DA IA NESTA CENA: quem tem a After Image agora some e aparece nas COSTAS da
			// presa (`PiscarPelaIa`), e o Bills que chega por tras do Parrudo nunca tem o Curioso na frente. O que se
			// mede aqui e o que o bote faz quando pega o corpo errado -- e pra isso ele tem de chegar ANDANDO.
			IaNaoPiscaDeTeste = true;
			// (2026-10-23) o retrato do PRIMEIRO bote, pro detalhe: quem ele pegou e onde estavam os tres (a r1 do `billswhis` viu o bote
			// pegar o Parrudo sem dizer por que)
			string primeiroBote = "";
			double inicioDoBote = _bwAndado;
			try
			{
				BwLutar(18, () =>
				{
					SemKi();
					DePe(parrudo);
					if (primeiroBote.Length == 0 && (curioso.AgarradoPorId == b.Id || parrudo.AgarradoPorId == b.Id))
						primeiroBote = $"1o bote no {(curioso.AgarradoPorId == b.Id ? "Curioso" : "Parrudo")} aos {(_bwAndado - inicioDoBote) / 1000:0.0} s: "
									   + $"Bills ({b.Pos.X:0},{b.Pos.Y:0}) virado {b.Facing}, Curioso ({curioso.Pos.X:0},{curioso.Pos.Y:0}) "
									   + $"intocavel {curioso.Combate.Intocavel} KO {curioso.Ficha.KO} HP {curioso.Ficha.HP:0.0}, "
									   + $"Parrudo ({parrudo.Pos.X:0},{parrudo.Pos.Y:0}) HP {parrudo.Ficha.HP:0.0}";
					pegouOCurioso |= curioso.AgarradoPorId == b.Id;
					largou |= pegouOCurioso && curioso.AgarradoPorId == 0;
					return largou;
				});
				BwLutar(1, () => { SemKi(); return false; });
			}
			finally { IaNaoPiscaDeTeste = Cerebro.SemRepertorioDeTeste = false; }
			AfirmarBw("...e o peteleco e SO de quem ele enfrenta: se o bote pega OUTRO corpo que estava na frente (um curioso que nunca bateu nele), ele o LARGA pelo proprio verb -- sem peteleco, sem arremesso e sem ferida",
					  pegouOCurioso && largou && curioso.TiquesIniciaisDoVoo == 0 && curioso.Ficha.HP >= 99.9 && !Disse(avisos, "PETELECO") && !_desafiantesNaTerra.Contains(curioso.Id),
					  $"pegou={pegouOCurioso}, largou={largou}, voo armado {curioso.TiquesIniciaisDoVoo}, HP {curioso.Ficha.HP:0.0} | {primeiroBote} | {Ultimos(avisos.Where(t => t.Contains("PETELECO") || t.Contains("solta") || t.Contains("levanta")).ToList())}");

			// ---------------------------------------------------------------- (f) quando executa: o Hakai, pela mao
			// ---------------------------------------------------------------- (f) quando executa: o Hakai, pela mao
			if (!Cena()) return;
			ServerPlayer cond = Por("Condenado", ponta + new Vec2(T, 0), 100e9);
			MarcarAgressao(b, cond);
			BwLutar(0.1);
			TorsoEm(cond, 0.10);
			cond.Combate.Nocautear(30);
			EscutaDeFalas!.Clear();
			bool virouPresa = false;
			bool apagou = BwLutar(8, () => { SemKi(); virouPresa |= cond.Ficha.KO && b.Papel!.PresaDoRoteiro == cond.Id; return cond.Ficha.dead; });
			AfirmarBw("QUANDO EXECUTA -- quem cai na briga NO PONTO DO HAKAI (o torso em 10%, o poder abaixo de tres quartos do dele) CONTINUA sendo presa: o cerebro troca o plano pra executar, pede o HAKAI e o alvo e APAGADO -- a morte de verdade",
					  virouPresa && apagou && cond.Ficha.dead && Disse(avisos, "HAKAI!"),
					  $"presa={virouPresa}, morto={cond.Ficha.dead}, torso {FracaoDoTorso(cond):0.00}, plano {b.Cerebro?.Atual} | {Ultimos(avisos.Where(t => t.Contains("HAKAI")).ToList())}");
			AfirmarBw("...com a MARCA do Hakai na alma: o Enma cobra o DOBRO pra traze-la de volta",
					  cond.Ficha.hakai_mark && Math.Abs(PrecoDoEnmaPara(cond) - Alem.PrecoDoReviveDoEnma * KitDoDeus.HakaiPrecoDoRevive) < 1e-6, $"preco {PrecoDoEnmaPara(cond):N0}");
			BwLutar(2.5);
			AfirmarBw("...e o Bills resmunga depois de apagar (uma das falas de apagar, na boca dele)",
					  EscutaDeFalas.Any(e => e.Quem == b.Id && BillsEWhis.FalasDeApagar.Contains(e.Texto)));

			// ---------------------------------------------------------------- (g) quando executa: a esfera, de longe
			if (!Cena()) return;
			ServerPlayer distante = Por("CondenadoDeLonge", ponta + new Vec2(6 * T, 0), 100e9);
			MarcarAgressao(b, distante);
			BwLutar(0.1);
			TorsoEm(distante, 0.10);
			distante.Combate.Nocautear(30);
			viuEsfera = false;
			BwLutar(12, () => { viuEsfera |= BwTiros(b, DomDeProjetil.Hakai) > 0; return distante.Ficha.dead || FracaoDoTorso(distante) > 0.16; });
			AfirmarBw("...o MESMO caido a seis tiles: o pedido e a DESTROYER SPHERE (o Hakai a distancia) -- e ou ela o apaga, com a marca, ou o impacto levanta o torso acima do criterio (a regra do kit: mede-se DEPOIS do dano)",
					  viuEsfera && (distante.Ficha.dead ? distante.Ficha.hakai_mark : FracaoDoTorso(distante) > 0.15),
					  $"esfera={viuEsfera}, morto={distante.Ficha.dead}, torso {FracaoDoTorso(distante):0.00}");

			// ---------------------------------------------------------------- (h) a chave do dono desliga
			BillsEWhis.HakaiDesligadoDeTeste = true;
			try
			{
				if (!Cena()) return;
				cond = Por("Poupado", ponta + new Vec2(T, 0), 100e9);
				MarcarAgressao(b, cond);
				BwLutar(0.1);
				TorsoEm(cond, 0.10);
				cond.Combate.Nocautear(30);
				virouPresa = false;
				BwLutar(4, () => { SemKi(); virouPresa |= cond.Ficha.KO && b.Papel!.PresaDoRoteiro == cond.Id; return cond.Ficha.dead; });
				AfirmarBw("(a chave `HakaiNaTerra` virada) a MESMA queda sem o Hakai: quem caiu so caiu -- nao vira presa, nao e apagado, e o Bills fica parado esperando alguem de pe (a afirmacao do Hakai reprova)",
						  !cond.Ficha.dead && !virouPresa && !OHakaiPega(b, cond) && b.Cerebro == null && EhDeusDaDestruicao(b), $"morto={cond.Ficha.dead}, presa={virouPresa}");
			}
			finally { BillsEWhis.HakaiDesligadoDeTeste = false; }

			// ---------------------------------------------------------------- (i) os dois criterios sao os do kit
			if (!Cena()) return;
			ServerPlayer inteiro = Por("TorsoInteiro", ponta + new Vec2(T, 0), 100e9);
			ServerPlayer gigante = Por("ForteDemais", ponta + new Vec2(T, T), 20e12);
			MarcarAgressao(b, inteiro);
			BwLutar(0.1);
			MarcarAgressao(b, gigante);
			BwLutar(0.1);
			TorsoEm(inteiro, 0.60);
			inteiro.Combate.Nocautear(30);
			TorsoEm(gigante, 0.10);
			gigante.Combate.Nocautear(30);
			BwLutar(4, () => { SemKi(); return inteiro.Ficha.dead || gigante.Ficha.dead; });
			AfirmarBw("os DOIS criterios sao os do kit: caido com o torso em 60% nao e executado, e caido com o torso em 10% mas com mais de tres quartos do poder dele tambem nao",
					  !inteiro.Ficha.dead && !gigante.Ficha.dead && b.Papel!.PresaDoRoteiro == 0 && gigante.Ficha.expressedBP > b.Ficha.expressedBP * KitDoDeus.HakaiFracaoDeBp,
					  $"expresso do forte {gigante.Ficha.expressedBP:N0} contra {b.Ficha.expressedBP:N0}");

			// ---------------------------------------------------------------- (j) quem esta de pe vem antes
			if (!Cena()) return;
			ServerPlayer dePe = Por("AindaDePe", ponta + new Vec2(9 * T, 0), 20e12);
			ServerPlayer caido = Por("Caido", ponta + new Vec2(T, T), 100e9);
			MarcarAgressao(b, caido);
			BwLutar(0.1);
			MarcarAgressao(b, dePe);
			BwLutar(0.1);
			TorsoEm(caido, 0.10);
			caido.Combate.Nocautear(40);
			bool caidoFoiPresa = false;
			BwLutar(3, () => { SemKi(); DePe(dePe); caidoFoiPresa |= b.Papel!.PresaDoRoteiro == caido.Id; return false; });
			AfirmarBw("ENQUANTO HA ALGUEM DE PE NA BRIGA, quem caiu no ponto do Hakai NAO e a presa: quem ainda luta segura o Bills longe do companheiro",
					  !caido.Ficha.dead && !caidoFoiPresa && b.Papel!.PresaDoRoteiro == dePe.Id, $"presa {b.Papel!.PresaDoRoteiro} (de pe {dePe.Id}, caido {caido.Id})");
			AfirmarBw("...e quem caiu SAI da lista de quem esta na briga na hora, mesmo com o ultimo agressor de pe (era \"derrubado\" de novo a cada tique)",
					  !_desafiantesNaTerra.Contains(caido.Id) && _caidosNaTerra.Contains(caido.Id) && _desafiantesNaTerra.Contains(dePe.Id));
			dePe.Pos = new Vec2(_bills.Posto.X + (BillsEWhis.TerritorioTiles + 5) * T, _bills.Posto.Y);
			bool depois = BwLutar(14, () => { SemKi(); return caido.Ficha.dead; });
			AfirmarBw("...e quando nao sobra ninguem de pe no territorio, o Bills VOLTA ate o caido e o apaga",
					  depois && caido.Ficha.hakai_mark, $"morto={caido.Ficha.dead}, a {(caido.Pos - b.Pos).Length / T:0.0} tiles dele");

			// ---------------------------------------------------------------- (k) o God's Temper (a passiva)
			if (!Cena()) return;
			saco = Por("Saco", ponta + new Vec2(14 * T, 0), 100e9);
			for (int i = 0; i < 12; i++) FerirUmMembroG10(b, saco, 0.01, letal: false);
			AfirmarBw("(controle) COCHILANDO, doze danos sem guarda nao disparam surto nenhum: o God's Temper e do kit, e o kit e da luta",
					  !TemBuff(b, KitDoDeus.IdDoTemper));
			MarcarAgressao(b, saco);
			BwLutar(0.2, () => { SemKi(); return false; });
			double off0 = b.Ficha.Tphysoff;
			for (int tentativa = 0; tentativa < 10 && !TemBuff(b, KitDoDeus.IdDoTemper); tentativa++)
			{
				if (b.Combate.Bloqueando) { BwLutar(0.3, () => { SemKi(); return false; }); continue; }
				for (int i = 0; i < KitDoDeus.TemperGolpes; i++) FerirUmMembroG10(b, saco, 0.01, letal: false);
			}
			AfirmarBw("O GOD'S TEMPER (a passiva) -- ACORDADO, dez danos seguidos sem guarda e a ira transborda: o surto de ataque e defesa do kit entra no corpo dele",
					  _bills.Modo == ModoDivino.Lutando && TemBuff(b, KitDoDeus.IdDoTemper) && b.Ficha.Tphysoff > off0 && Disse(avisos, "ira do Deus"),
					  $"Tphysoff {off0:0.###} -> {b.Ficha.Tphysoff:0.###} | {Ultimos(avisos.Where(t => t.Contains("ira")).ToList())}");
			AfirmarBw("23T7. ...e o surto NAO mexe no poder: o base continua nos 30% (o que sobe e o ataque e a defesa fisica, por dez segundos)",
					  Math.Abs(b.Ficha.BP - 300e9) < 1, $"{b.Ficha.BP:N0}");

			// ---------------------------------------------------------------- (l) nunca a Fury
			AfirmarBw("em NENHUM tique das lutas da Terra desta bancada o Bills esteve na Fury (\"menos o fury\")", !_bwViuAFury);
			BillsEWhis.FuryNaTerraDeTeste = true;
			try
			{
				if (!Cena()) return;
				saco = Por("Saco", ponta + new Vec2(12 * T, 0), 100e9);
				MarcarAgressao(b, saco);
				BwLutar(0.2);
				AfirmarBw("(defeito injetado: a luta da Terra TAMBEM veste a Fury) a forma dele vira a Fury e o poder expresso salta dos 30% -- as duas afirmacoes do \"menos o fury\" reprovam",
						  b.Forma.Atual == BillsEWhis.IdDaFury && _bwViuAFury && b.Ficha.expressedBP > 300e9 * 2, $"forma '{b.Forma.Atual}', expresso {b.Ficha.expressedBP:N0}");
			}
			finally { BillsEWhis.FuryNaTerraDeTeste = false; _bwViuAFury = false; }

			// ---------------------------------------------------------------- (m) sem o kit, nada disso acontece
			BillsEWhis.SemKitNaTerraDeTeste = true;
			try
			{
				if (!Cena()) return;
				saco = Por("Saco", ponta + new Vec2(12 * T, 0), 100e9);
				MarcarAgressao(b, saco);
				bool doKit = BwLutar(8, () => BwTiros(b, DomDeProjetil.DerrubaAGuarda) + BwTiros(b, DomDeProjetil.Hakai) > 0);
				AfirmarBw("(defeito injetado: ele acorda SEM o kit) oito segundos com o alvo na janela e nenhum tiro do kit: o corpo nao e o Deus, o cerebro nao sabe de kit e o arsenal nao tem os dois -- as afirmacoes de tiro reprovam",
						  !doKit && _bills.Modo == ModoDivino.Lutando && !EhDeusDaDestruicao(b) && !LerCapacidades(b).KitDoDeus && !BwArsenal(b).Contains(KitDoDeus.VerbFuria), BwArsenal(b));

				doFraco = Disparar(Por("AtiradorFraco", ponta + new Vec2(9 * T, T), 50e9), bola, rumoDado: new Vec2(-1, 0), deOnde: b.Pos + new Vec2(6 * T, 0));
				BwLutar(1.5, () => { SemKi(); return !doFraco.Vivo; });
				AfirmarBw("(o mesmo defeito) o ataque fraco que vinha NAO e anulado: ele chega (ou passa), e nenhuma recarga arma",
						  !(doFraco is { Vivo: false, Fim: FimDeProjetil.Apagou }) && !_kitDoDeus.ContainsKey(b.Id), $"vivo {doFraco.Vivo}, fim {doFraco.Fim}");

				if (!Cena()) return;
				parrudo = Por("Parrudo", ponta + new Vec2(T, 0), 900e9);
				MarcarAgressao(b, parrudo);
				b.Knockback = false;
				agarrou = false;
				BwLutar(10, () => { SemKi(); DePe(parrudo); agarrou |= parrudo.AgarradoPorId == b.Id; return agarrou; });
				AfirmarBw("(o mesmo defeito) dez segundos colado num alvo de pe e nenhum agarrao: sem o kit nao ha peteleco pra dar",
						  !agarrou);

				cond = Por("Condenado", ponta + new Vec2(T, T), 100e9);
				MarcarAgressao(b, cond);
				BwLutar(0.1);
				TorsoEm(cond, 0.10);
				cond.Combate.Nocautear(30);
				parrudo.Pos = new Vec2(_bills.Posto.X + (BillsEWhis.TerritorioTiles + 5) * T, _bills.Posto.Y);
				BwLutar(4, () => { SemKi(); return cond.Ficha.dead; });
				AfirmarBw("(o mesmo defeito) quem cai no ponto do Hakai so cai: ninguem o executa",
						  !cond.Ficha.dead && b.Papel!.PresaDoRoteiro == 0);
			}
			finally { BillsEWhis.SemKitNaTerraDeTeste = false; }
		}
		finally
		{
			BillsEWhis.HakaiDesligadoDeTeste = BillsEWhis.SemKitNaTerraDeTeste = BillsEWhis.FuryNaTerraDeTeste = false;
			BillsEWhis.TerraSemAcompanharDeTeste = BillsEWhis.TerraSemSatisfacaoDeTeste = false;
			Cerebro.SemRepertorioDeTeste = false;
			DevolverOReunir();   // (o corpo dele segue pras familias seguintes: sai daqui sabendo reunir Ki como entrou)
			EscutaDeAvisos = avisosDeAntes;
			foreach (ServerPlayer c in cena) { BwRecolher(c); forjados.Remove(c); }
			BwLimparOsTiros(TerraDaVisita);
		}
	}

	// =====================================================================
	// 2c) O WHIS NA TERRA -- ao lado fora da luta; de longe, intocavel e falando de comida durante ela
	// =====================================================================
	private void BwOWhisNaTerra(List<ServerPlayer> forjados)
	{
		GD.Print("[bills] ---- 2c) o Whis: segue o Bills fora da luta, assiste de longe (intocavel, comentando comida) durante ela, e volta no fim");
		const float T = ZoneCollision.TileSize;
		var cena = new List<ServerPlayer>();
		ServerPlayer b = null!, w = null!;
		Vec2 ponta = default;

		ServerPlayer Por(string nome, Vec2 onde, double bp)
		{
			ServerPlayer c = BwForjar(nome, "Human", TerraDaVisita, onde, bp, forjados);
			cena.Add(c);
			return c;
		}
		// (o Whis a OESTE do Bills quando o Bills vai andar pra leste, e a LESTE quando a briga e a oeste: nos dois casos
		// o caminho dele nao passa por dentro de ninguem, e o que se mede e a caminhada)
		bool Cena(float whisEm)
		{
			foreach (ServerPlayer c in cena) { BwRecolher(c); forjados.Remove(c); }
			cena.Clear();
			if (BwCenaNaTerra(whisEm) is not { } nova) { AfirmarBw("(montagem) a cena da Terra pro Whis", false); return false; }
			(b, w, ponta) = nova;
			return true;
		}
		float Tiles(Vec2 x, Vec2 y) => (x - y).Length / T;
		void DePe(ServerPlayer c) { if (c.Ficha.HP < 70 && !c.Ficha.KO && !c.Ficha.dead) c.Combate.Curar(); }

		// OS PASSOS DE UM CORPO, tique a tique: andou? qual foi o maior passo? (um salto de varios tiles e teleporte, nao caminhada)
		bool andouW = false, andouB = false, tocavel = false;
		float maiorPassoW = 0, maiorPassoB = 0;
		Vec2 antesW = default, antesB = default;
		void Zerar() { andouW = andouB = tocavel = false; maiorPassoW = maiorPassoB = 0; antesW = w.Pos; antesB = b.Pos; }
		void Olhar()
		{
			andouW |= w.Moving;
			andouB |= b.Moving;
			tocavel |= !w.Combate.Intocavel;
			maiorPassoW = Math.Max(maiorPassoW, (w.Pos - antesW).Length);
			maiorPassoB = Math.Max(maiorPassoB, (b.Pos - antesB).Length);
			antesW = w.Pos;
			antesB = b.Pos;
		}

		// O QUE O WHIS DISSE, com a hora (o relogio do sistema deles) em que a bancada ouviu.
		var ditas = new List<(double Em, string Texto)>();
		int ouvidas = 0;
		void Colher()
		{
			for (; ouvidas < EscutaDeFalas!.Count; ouvidas++)
				if (EscutaDeFalas[ouvidas].Quem == w.Id) ditas.Add((_relogioDivino, EscutaDeFalas[ouvidas].Texto));
		}
		void Assistir(double segundos, Func<bool>? ate = null)
		{
			int n = (int)Math.Round(segundos / Protocol.TickSeconds);
			for (int i = 0; i < n; i++)
			{
				TickDeBills(Protocol.TickSeconds);
				Colher();
				if (ate != null && ate()) return;
			}
		}

		// (2026-10-25) AS CENAS DO WHIS PESAM O WHIS: o rival de vinte trilhoes delas faria o Bills subir de fase (familia 2d) -- isoladas. E
		// fora dos QUATRO MINUTOS: os treze comentarios de comida sao uma briga de mais de quatro minutos, e a r1 da furiabills viu o Bills
		// se dar por satisfeito no meio deles (a satisfacao tem a familia dela, a 2d).
		BillsEWhis.TerraSemAcompanharDeTeste = BillsEWhis.TerraSemSatisfacaoDeTeste = true;
		try
		{
			if (!Cena(-BillsEWhis.TilesEntreOsDois)) return;
			AfirmarBw("(montagem) parados, o Whis esta a dois tiles do Bills -- sem mente, intocavel e no modo de objeto",
					  Math.Abs(Tiles(w.Pos, b.Pos) - BillsEWhis.TilesEntreOsDois) < 0.1f && _whis.Modo == ModoDivino.Parado && w.Cerebro == null && w.Combate.Intocavel);

			// ---------------------------------------------------------------- 1) fora de luta, ele SEGUE
			b.Pos = ponta + new Vec2(9 * T, 0);   // (o Bills, ainda cochilando, aparece nove tiles adiante)
			Zerar();
			bool aoLado = BwLutar(14, () => { Olhar(); return !w.Moving && Math.Abs(Tiles(w.Pos, b.Pos) - BillsEWhis.TilesEntreOsDois) < 0.6f; });
			AfirmarBw("FORA DE LUTA ELE SEGUE: com o Bills nove tiles adiante, o Whis VAI ANDANDO ate o lado dele e para a dois tiles -- sem mente, e intocavel o caminho inteiro",
					  aoLado && andouW && maiorPassoW < 1.5f * T && !tocavel && w.Cerebro == null && _whis.Modo == ModoDivino.Parado && !_whisAssiste,
					  $"a {Tiles(w.Pos, b.Pos):0.0} tiles, andou={andouW}, maior passo {maiorPassoW:0.0} px");

			BillsEWhis.WhisNaoVoltaDeTeste = true;
			b.Pos = ponta;
			BwLutar(4);
			AfirmarBw("(defeito injetado: o Whis nao vai pro lado do Bills) o Bills volta ao posto e o Whis fica onde estava, a nove tiles -- a afirmacao de cima reprova",
					  Tiles(w.Pos, b.Pos) > 6, $"a {Tiles(w.Pos, b.Pos):0.0} tiles");
			BillsEWhis.WhisNaoVoltaDeTeste = false;
			bool noPosto = BwLutar(14, () => !w.Moving && (w.Pos - _whis.Posto).Length < 1);
			AfirmarBw("(sem o defeito) ele volta andando pro lado do Bills, que esta no posto: o posto dele", noPosto, $"a {(w.Pos - _whis.Posto).Length:0.0} px do posto");

			// ---------------------------------------------------------------- 2) a luta comeca: de longe
			if (!Cena(BillsEWhis.TilesEntreOsDois)) return;
			ServerPlayer rival = Por("Rival", ponta + new Vec2(-T, 0), 20e12);
			EscutaDeFalas!.Clear();
			ouvidas = 0;
			MarcarAgressao(b, rival);
			b.Knockback = false;   // (os socos dele nao arremessam nesta cena: a luta fica no lugar, e o mirante tambem)
			double inicioDaLuta = _relogioDivino;
			Zerar();
			// (2026-10-30, o pedido 176) O KI ZERADO A FORCA (o Bills sem Ki nao atira) NAO PODE VIRAR RECARGA: com as passivas de Ki no maximo ele
			// sabe carregar, e o cerebro recuava seis tiles pra encher o tanque -- ate perto do mirante (a r3 e a r4 do ag/billsforte, a 5,8 tiles).
			// Em jogo o Ki dele nao acaba (`KiDeChefe`), entao a recarga nunca e pedida; aqui ela e desligada pela chave de bancada do cerebro.
			Cerebro.SoCarregaNoCriticoDeTeste = true;
			bool deLonge;
			try
			{
				deLonge = BwLutar(16, () =>
				{
					b.Ficha.Ki = 0;
					DePe(rival);
					Olhar();
					Colher();
					return _whisAssiste && !w.Moving && (w.Pos - _miranteDoWhis).Length < 1
						   && Tiles(w.Pos, b.Pos) >= BillsEWhis.TilesPertoDemais && Tiles(w.Pos, rival.Pos) >= BillsEWhis.TilesPertoDemais;
				});
			}
			finally { Cerebro.SoCarregaNoCriticoDeTeste = false; }
			Jandirus.Core.World.Facing praLuta = MoveRules.FacingFrom(b.Pos - w.Pos, w.Facing);
			AfirmarBw("COMECOU A LUTA (alguem bateu no Bills): o Whis SE AFASTA andando e fica vendo de longe -- a pelo menos seis tiles do Bills e de quem o enfrenta (o mirante e a nove do meio da luta), virado pra ela",
					  deLonge && andouW && maiorPassoW < 1.5f * T && w.Facing == praLuta,
					  $"chegou={deLonge}, a {Tiles(w.Pos, b.Pos):0.0} tiles do Bills e {Tiles(w.Pos, rival.Pos):0.0} do rival, a {(w.Pos - _miranteDoWhis).Length:0.0} px do mirante, andando={w.Moving}, andou={andouW}, maior passo {maiorPassoW:0.0} px, virado pra {w.Facing} (a luta fica a {praLuta}); o Bills no plano {b.Cerebro?.Atual} ({b.Cerebro?.Porque})");
			AfirmarBw("...INTOCAVEL do primeiro passo ao mirante: o modo dele continua o de objeto, sem mente",
					  !tocavel && _whis.Modo == ModoDivino.Parado && w.Cerebro == null && w.Combate.Intocavel);

			// ---------------------------------------------------------------- 3) ninguem o alcanca
			ServerPlayer abusado = Por("Abusado", w.Pos + new Vec2(-0.8f * T, 0), 20e12);
			abusado.Facing = Jandirus.Core.World.Facing.East;
			double hpW = w.Ficha.HP;
			bool naMira = ReferenceEquals(AlvoNaFrente(abusado), w), noBote = ReferenceEquals(CorpoNaFrente(abusado), w);
			// (o defeito e medido ANTES do soco, com os dois onde a cena os pos: o soco que nao acha ninguem na frente
			// ainda pode arrancar atras de outro corpo, e ai quem bate ja nao esta mais colado no Whis)
			BillsEWhis.WhisTocavelNaLutaDeTeste = true;
			bool comODefeito = !w.Combate.Intocavel && ReferenceEquals(AlvoNaFrente(abusado), w);
			BillsEWhis.WhisTocavelNaLutaDeTeste = false;
			Atacar(abusado, Protocol.Golpe.Leve);
			Assistir(0.2);
			AfirmarBw("...e ninguem o alcanca: colado nele e de frente, o golpe nao o acha, o agarrao nao o pega e o soco nao tira vida dele",
					  !naMira && !noBote && w.Ficha.HP >= hpW && w.UltimoAgressor != abusado.Id, $"mira={naMira}, bote={noBote}, HP {w.Ficha.HP:0.0}");
			AfirmarBw("(defeito injetado: assistindo, ele pode ser atingido) o MESMO golpe passa a acha-lo -- a afirmacao de cima reprova",
					  comODefeito);
			BwRecolher(abusado);
			cena.Remove(abusado);
			forjados.Remove(abusado);

			// ---------------------------------------------------------------- 4) ...comentando comida
			// (daqui em diante so o tique DELES anda: ninguem bate em ninguem, e a luta fica de pe o tempo que for)
			if (rival.Ficha.KO) rival.Combate.Levantar();
			rival.Combate.Curar();
			rival.Pos = ponta + new Vec2(-T, 0);
			Assistir(0.1);
			AfirmarBw("(montagem) a luta continua de pe pra medir os comentarios: o Bills acordado, o rival de pe, o Whis assistindo",
					  _bills.Modo == ModoDivino.Lutando && b.Papel!.PresaDoRoteiro == rival.Id && _whisAssiste, $"{_bills.Modo}");
			int n = BillsEWhis.PalpitesDeComida.Length;
			Assistir(60 * 8, () => ditas.Count > n);
			List<string> textos = [.. ditas.Select(d => d.Texto)];
			AfirmarBw($"ELE COMENTA COMIDA: {n + 1} comentarios seguidos, todos da lista dele -- e nenhuma outra fala saiu da boca dele durante a luta",
					  ditas.Count == n + 1 && textos.TrueForAll(t => BillsEWhis.PalpitesDeComida.Contains(t)), $"{ditas.Count} fala(s): {string.Join(" | ", textos.Take(3))}");
			AfirmarBw($"...SEM REPETIR em sequencia: os {n} primeiros sao os {n} da lista, cada um uma vez, e o seguinte nao e o que acabou de ser dito",
					  ditas.Count > n && textos.Take(n).Distinct().Count() == n && textos[n] != textos[n - 1]);
			double menor = double.MaxValue, maior = 0;
			for (int i = 1; i < ditas.Count; i++)
			{
				menor = Math.Min(menor, ditas[i].Em - ditas[i - 1].Em);
				maior = Math.Max(maior, ditas[i].Em - ditas[i - 1].Em);
			}
			AfirmarBw("...ESPACADOS: o primeiro uns cinco segundos depois de a luta comecar, e entre um e o seguinte nunca menos de dezoito segundos (nem mais de vinte e oito)",
					  ditas.Count > 1 && ditas[0].Em - inicioDaLuta is > 4.5 and < 6.5 && menor >= BillsEWhis.SegundosEntrePalpites - 0.1
					  && maior <= BillsEWhis.SegundosEntrePalpites + BillsEWhis.FolgaEntrePalpites + 0.2,
					  $"primeiro aos {(ditas.Count > 0 ? ditas[0].Em - inicioDaLuta : -1):0.0} s; intervalos de {menor:0.0} a {maior:0.0} s");
			AfirmarBw("...e nenhum comentario tem um algarismo: ele fala de comida, nao de poder",
					  textos.TrueForAll(t => !t.Any(char.IsDigit)));

			BillsEWhis.WhisRepeteDeTeste = true;
			int antesDoDefeito = ditas.Count;
			Assistir(70, () => ditas.Count >= antesDoDefeito + 2);
			AfirmarBw("(defeito injetado: ele repete o mesmo comentario) os dois seguintes saem IGUAIS ao ultimo -- a afirmacao do \"sem repetir\" reprova",
					  ditas.Count >= antesDoDefeito + 2 && ditas[^1].Texto == ditas[^2].Texto && ditas[^2].Texto == ditas[antesDoDefeito - 1].Texto);
			BillsEWhis.WhisRepeteDeTeste = false;
			BillsEWhis.WhisCaladoDeTeste = true;
			int antesDoSilencio = ditas.Count;
			Assistir(45);
			AfirmarBw("(defeito injetado: ele assiste calado) quarenta e cinco segundos de luta e nenhum comentario -- a afirmacao de cima reprova",
					  ditas.Count == antesDoSilencio);
			BillsEWhis.WhisCaladoDeTeste = false;

			// ---------------------------------------------------------------- 5) a luta acaba: os dois voltam, a pe
			b.Pos = ponta + new Vec2(5 * T, 0);   // (a briga levou o Bills pra cinco tiles do cochilo)
			rival.Pos = new Vec2(_bills.Posto.X + (BillsEWhis.TerritorioTiles + 5) * T, _bills.Posto.Y);
			BwLutar(BillsEWhis.SegundosAteVoltarACochilar - 1);
			AfirmarBw("sem ninguem de pe no territorio o Bills ESPERA: ainda acordado, ainda com o kit -- e o Whis ainda de longe",
					  _bills.Modo == ModoDivino.Lutando && EhDeusDaDestruicao(b) && _whisAssiste);
			bool desistiu = BwLutar(3, () => _bills.Modo == ModoDivino.Voltando);
			AfirmarBw("...e entao DESISTE da briga: larga o kit na hora (o corpo deixa de ser o Deus, o cerebro some) e fica no modo de quem volta, ainda a cinco tiles do cochilo -- e ainda da pra bater nele",
					  desistiu && !EhDeusDaDestruicao(b) && b.Cerebro == null && !LerCapacidades(b).KitDoDeus && !BwArsenal(b).Contains(KitDoDeus.VerbFuria)
					  && Tiles(b.Pos, _bills.Posto) > 4 && !b.Combate.Intocavel, $"{_bills.Modo}, a {Tiles(b.Pos, _bills.Posto):0.0} tiles do posto");
			Zerar();
			bool emCasa = BwLutar(18, () => { Olhar(); return _bills.Modo == ModoDivino.Cochilando && !w.Moving && (w.Pos - _whis.Posto).Length < 1; });
			AfirmarBw("O BILLS VOLTA A PE pro cochilo e O WHIS VOLTA PRO LADO DELE: os dois andaram (nenhum salto), o Bills dorme inteiro no posto e o Whis para a dois tiles, virado pra frente, intocavel",
					  emCasa && andouB && andouW && maiorPassoB < 1.5f * T && maiorPassoW < 1.5f * T && (b.Pos - _bills.Posto).Length < 1 && b.Ficha.HP >= 99.9
					  && !_whisAssiste && w.Facing == Jandirus.Core.World.Facing.South && !tocavel,
					  $"Bills: {_bills.Modo}, andou={andouB}, maior passo {maiorPassoB:0.0} px | Whis: a {(w.Pos - _whis.Posto).Length:0.0} px do posto, andou={andouW}, maior passo {maiorPassoW:0.0} px");

			// ---------------------------------------------------------------- 6) os contra-exemplos da volta e do mirante
			BillsEWhis.BillsVoltaNumPassoDeTeste = true;
			rival.Pos = ponta + new Vec2(-T, 0);
			MarcarAgressao(b, rival);
			BwLutar(0.3);
			b.Pos = ponta + new Vec2(5 * T, 0);
			rival.Pos = new Vec2(_bills.Posto.X + (BillsEWhis.TerritorioTiles + 5) * T, _bills.Posto.Y);
			Zerar();
			bool dormiu = BwLutar(BillsEWhis.SegundosAteVoltarACochilar + 6, () => { Olhar(); return _bills.Modo == ModoDivino.Cochilando; });
			AfirmarBw("(defeito injetado: ele volta num passo so, como era) o Bills APARECE no posto sem andar -- um salto de cinco tiles, e a afirmacao da volta a pe reprova",
					  dormiu && !andouB && maiorPassoB > 3 * T, $"andou={andouB}, maior passo {maiorPassoB:0.0} px");
			BillsEWhis.BillsVoltaNumPassoDeTeste = false;
			BwLutar(14, () => !w.Moving && (w.Pos - _whis.Posto).Length < 1);

			BillsEWhis.WhisColadoNaLutaDeTeste = true;
			rival.Pos = ponta + new Vec2(-T, 0);
			MarcarAgressao(b, rival);
			BwLutar(8, () => { b.Ficha.Ki = 0; DePe(rival); return false; });
			AfirmarBw("(defeito injetado: o Whis continua colado no Bills durante a luta) oito segundos de briga e ele esta a menos de seis tiles dos dois -- a afirmacao do \"de longe\" reprova",
					  _bills.Modo == ModoDivino.Lutando && !_whisAssiste && Tiles(w.Pos, b.Pos) < BillsEWhis.TilesPertoDemais, $"a {Tiles(w.Pos, b.Pos):0.0} tiles");
			BillsEWhis.WhisColadoNaLutaDeTeste = false;
		}
		finally
		{
			BillsEWhis.WhisColadoNaLutaDeTeste = BillsEWhis.WhisNaoVoltaDeTeste = BillsEWhis.WhisTocavelNaLutaDeTeste = false;
			BillsEWhis.WhisCaladoDeTeste = BillsEWhis.WhisRepeteDeTeste = BillsEWhis.BillsVoltaNumPassoDeTeste = false;
			BillsEWhis.TerraSemAcompanharDeTeste = BillsEWhis.TerraSemSatisfacaoDeTeste = false;
			foreach (ServerPlayer c in cena) { BwRecolher(c); forjados.Remove(c); }
			BwLimparOsTiros(TerraDaVisita);

			// A HISTORIA SEGUE DA TERRA, com os dois nos postos DE VERDADE (os da cena eram da faixa de chao firme).
			CarregarBills();
			BwPassar(1);
		}
	}

	// =====================================================================
	// 2d) A TERRA QUE ACOMPANHA (2026-10-25) -- o poder sobe com quem o enfrenta, as fases e os quatro minutos
	// =====================================================================
	private void BwATerraQueAcompanha(List<ServerPlayer> forjados)
	{
		GD.Print("[bills] ---- 2d) a Terra que acompanha (2026-10-25): +50% do pico de quem o enfrenta, o Ultra Ego, a Fury e os quatro minutos");
		const float T = ZoneCollision.TileSize;
		var cena = new List<ServerPlayer>();
		ServerPlayer b = null!, rival = null!;
		Vec2 ponta = default;
		bool Cena()
		{
			foreach (ServerPlayer c in cena) { BwRecolher(c); forjados.Remove(c); }
			cena.Clear();
			if (BwCenaNaTerra() is not { } nova) { AfirmarBw("(montagem) a cena da Terra: os dois renascidos, e uma faixa de chao firme perto do cochilo", false); return false; }
			(b, _, ponta) = nova;
			rival = BwForjar("Rival", "Human", TerraDaVisita, ponta + new Vec2(14 * T, 0), 1e9, forjados);
			cena.Add(rival);
			return true;
		}
		// O RIVAL NO PODER PEDIDO, de pe, longe (o Bills sem Ki nao atira: ele anda ate o rival, e a medida sai antes do soco), e na briga
		void NoPoder(double bp)
		{
			rival.Ficha.BP = bp;
			rival.Ficha.Statify();
			rival.Ficha.PowerLevel();
			rival.Pos = ponta + new Vec2(14 * T, 0);
			if (rival.Ficha.KO) rival.Combate.Levantar();
			rival.Combate.Curar();
			MarcarAgressao(b, rival);
		}
		bool Medir(double segundos, Func<bool>? ateQue = null)
		{
			bool r = BwLutar(segundos, () =>
			{
				b.Ficha.Ki = 0;
				if (rival.Ficha.KO) { rival.Combate.Levantar(); rival.Combate.Curar(); }
				return ateQue != null && ateQue();
			});
			// O KI DE VOLTA AO CHEIO pra medir: zerado ele nao atira (a medida sai antes do soco), mas o Ki abaixo da metade tira poder
			// (`RazaoDoKiNoPoder`, piso 0,6) -- e em jogo o dele nao acaba (`ManterOsInfinitos`). A r2 da furiabills mediu 60% nas fases.
			b.Ficha.Ki = b.Ficha.MaxKi;
			b.Ficha.PowerLevel();
			return r;
		}
		bool NaBase() => b.Forma.Atual == Catalogo.IdDoPiso(Perfil(b));

		try
		{
			// ---------------------------------------------------------------- (a) sobe, e nao desce
			if (!Cena()) return;
			NoPoder(400e9);
			Medir(0.4);
			double pico = rival.Ficha.expressedBP;
			AfirmarBw("**O BILLS DA TERRA SOBE COM QUEM O ENFRENTA** (o dono: 'ele sobe caso um player passe disso, ate superar em 50% o bp desse player'): um rival de 400 bilhoes o acorda, e o expresso dele vai a 50% acima do do rival -- na forma de sempre",
					  _bills.Modo == ModoDivino.Lutando && BwPerto(b.Ficha.expressedBP, BillsEWhis.FolgaNaTerra * pico, 0.03) && NaBase(),
					  $"rival {pico:N0}, Bills {b.Ficha.expressedBP:N0} (base {b.Ficha.BP:N0}), forma '{b.Forma.Atual}'");
			double alto = b.Ficha.expressedBP;
			NoPoder(50e9);
			Medir(0.4);
			AfirmarBw("...e NAO DESCE: o rival perde poder (ou sai da forma), e ele fica 50% acima do TETO que o rival teve na briga",
					  BwPerto(b.Ficha.expressedBP, alto, 0.03) && NaBase(), $"rival agora {rival.Ficha.expressedBP:N0}, Bills {b.Ficha.expressedBP:N0} (era {alto:N0})");

			// ---------------------------------------------------------------- (b) o Ultra Ego, com o poder abaixado de proposito
			EscutaDeFalas!.Clear();
			NoPoder(2e12);
			Medir(0.4);
			pico = rival.Ficha.expressedBP;
			AfirmarBw("**PASSOU DO MAXIMO DELE (o trilhao), ELE VESTE O ULTRA EGO** -- e abaixa o poder de proposito: o expresso fica 50% acima do rival, com o base abaixo do trilhao; e ele avisa",
					  b.Forma.Atual == BillsEWhis.FormaDoBillsNoTreino && BwPerto(b.Ficha.expressedBP, BillsEWhis.FolgaNaTerra * pico, 0.03)
					  && b.Ficha.BP < BillsEWhis.PoderTotal && EscutaDeFalas.Any(e => e.Quem == b.Id && e.Texto == BillsEWhis.BillsVesteOEgoNaTerra),
					  $"rival {pico:N0}, Bills {b.Ficha.expressedBP:N0} (base {b.Ficha.BP:N0}), forma '{b.Forma.Atual}'");

			// ---------------------------------------------------------------- (c) a Fury, e o padrao acima dela
			NoPoder(80e12);
			Medir(0.4);
			pico = rival.Ficha.expressedBP;
			AfirmarBw("**PASSOU DO MAXIMO DELE NO ULTRA EGO (66 trilhoes), ELE ENTRA NA FURY** -- e acima dela e o padrao: o teto dela, 77 trilhoes (o trilhao inteiro na Fury dele), e quem passar disso o derruba",
					  b.Forma.Atual == BillsEWhis.IdDaFury && BwPerto(b.Ficha.expressedBP, BillsEWhis.PoderTotal * BillsEWhis.MultDaFuryDoBills, 0.02)
					  && Math.Abs(b.Ficha.BP - BillsEWhis.PoderTotal) < 1 && pico > b.Ficha.expressedBP,
					  $"rival {pico:N0}, Bills {b.Ficha.expressedBP:N0} (base {b.Ficha.BP:N0}), forma '{b.Forma.Atual}'");

			// ---------------------------------------------------------------- (d) o contra-exemplo: a Terra de antes
			BillsEWhis.TerraSemAcompanharDeTeste = true;
			try
			{
				if (!Cena()) return;
				NoPoder(400e9);
				Medir(0.4);
				AfirmarBw("(defeito injetado: a Terra de antes, sem acompanhar) o MESMO rival de 400 bilhoes e ele fica nos 300 bilhoes, na forma de sempre -- a regua da subida REPROVA",
						  BwPerto(b.Ficha.expressedBP, BillsEWhis.PoderNaTerra, 0.03) && NaBase(), $"{b.Ficha.expressedBP:N0}");
			}
			finally { BillsEWhis.TerraSemAcompanharDeTeste = false; }

			// ---------------------------------------------------------------- (e) os quatro minutos (encurtados), e a casa que continua escondida
			// (a bancada segue com a visita na Terra e a casa escondida -- a familia 3 a revela: o resto do roteiro da satisfacao, as coordenadas
			// e o aviso do mundo, se cala depois da medida, e a visita volta como estava)
			(FaseDaVisita Fase, long Dia, string Por) visita = (_visita.Fase, _visita.DiaDaChegada, _visita.DerrubadoPor);
			BillsEWhis.SatisfazerEmDeTeste = 1.5;
			try
			{
				if (!Cena()) return;
				NoPoder(100e9);
				EscutaDeFalas!.Clear();
				bool satisfeito = Medir(3, () => _visita.Fase == FaseDaVisita.EmCasa);
				int agendadas = _roteiroDivino.Count;
				BwPassar(1.2);
				AfirmarBw("**QUATRO MINUTOS DE BRIGA E ELE SE DA POR SATISFEITO** (o dono: 'se o player sobreviver 4 minutos de luta, o bills vai embora e fala qual o planeta dele'): vencido o relogio da briga (aqui encurtado) a visita acaba, a briga para e ele comeca a fala da satisfacao -- com as coordenadas e o aviso do mundo no fim do roteiro",
						  satisfeito && _visita.Fase == FaseDaVisita.EmCasa && _bills.Modo == ModoDivino.EmCena
						  && EscutaDeFalas.Any(e => e.Texto == BillsEWhis.FalasDeSatisfeito[0].Texto) && agendadas >= BillsEWhis.FalasDeSatisfeito.Length + 1,
						  $"satisfeito {satisfeito}, fase {_visita.Fase}, modo {_bills.Modo}, {agendadas} passo(s) agendado(s)");
			}
			finally
			{
				BillsEWhis.SatisfazerEmDeTeste = 0;
				CalarORoteiro();
				_visita.Fase = visita.Fase;
				_visita.DiaDaChegada = visita.Dia;
				_visita.DerrubadoPor = visita.Por;
				_cenaDivina = false;
				SalvarBills();
			}
			BillsEWhis.SatisfazerEmDeTeste = 1.5;
			BillsEWhis.TerraSemSatisfacaoDeTeste = true;
			try
			{
				if (!Cena()) return;
				NoPoder(100e9);
				Medir(3, () => _visita.Fase == FaseDaVisita.EmCasa);
				AfirmarBw("(defeito injetado: ele nunca se da por satisfeito -- a visita sem prazo de antes) o MESMO relogio vence e ele continua brigando na Terra -- a regua de cima REPROVA",
						  _visita.Fase == visita.Fase && _bills.Modo == ModoDivino.Lutando, $"fase {_visita.Fase}, modo {_bills.Modo}");
			}
			finally { BillsEWhis.SatisfazerEmDeTeste = 0; BillsEWhis.TerraSemSatisfacaoDeTeste = false; }

			// ---------------------------------------------------------------- (f) o ingles de tudo isso
			// (o dono: *"N esqueça de fazer versao ingles de tudo"*) -- pelo tradutor do jogo, com o dicionario do disco: os moldes crus, como o
			// robo `--diaglingua` os confere (`{{coordenadas}}` no dicionario e o `{coordenadas}` literal do molde)
			var ingles = Jandirus.Core.Lingua.Tradutor.DoJson(Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json"));
			string[] novas =
			[
				.. BillsEWhis.FalasDeSatisfeito.Select(f => f.Texto), BillsEWhis.AvisoDeSatisfeito, BillsEWhis.BillsVesteOEgoNaTerra,
				BillsEWhis.BillsEntraNaFuryNaTerra, .. BillsEWhis.FalasDaVirada.Select(f => f.Texto), BillsEWhis.AvisoDaVirada,
			];
			string[] semIngles = [.. novas.Where(s => ingles.Traduzir(s) == s)];
			AfirmarBw("**TUDO O QUE ELES PASSARAM A DIZER TEM INGLES** (o dono: 'N esqueca de fazer versao ingles de tudo'): as falas e os avisos da satisfacao, das fases da Terra e da virada do desafio estao no dicionario do jogo",
					  novas.Length == 11 && semIngles.Length == 0, semIngles.Length == 0 ? $"{novas.Length} linhas" : string.Join(" | ", semIngles));
		}
		finally
		{
			BillsEWhis.TerraSemAcompanharDeTeste = BillsEWhis.TerraSemSatisfacaoDeTeste = false;
			BillsEWhis.SatisfazerEmDeTeste = 0;
			_bwViuAFury = false;
			foreach (ServerPlayer c in cena) { BwRecolher(c); forjados.Remove(c); }
			BwLimparOsTiros(TerraDaVisita);

			// A HISTORIA SEGUE DA TERRA, com os dois nos postos DE VERDADE (os da cena eram da faixa de chao firme).
			CarregarBills();
			BwPassar(1);
		}
	}

	// =====================================================================
	// 3) A DERROTA -- a fala, as coordenadas, a casa revelada
	// =====================================================================
	private CasaDeBills? BwADerrota(ServerPlayer pl)
	{
		GD.Print("[bills] ---- 3) a derrota na Terra: a fala, as coordenadas e a mudanca pra casa");
		if (_bills.Corpo is not { } b || _whis.Corpo is not { } w) { AfirmarBw("(montagem) os dois estao na Terra", false); return null; }
		if (CasaAtual() is not { } casa) { AfirmarBw("(montagem) este universo tem uma casa pro Bills", false); return null; }
		string coordenadas = BillsEWhis.Coordenadas(casa), mundo = NomeDoMundo(casa.Corpo);

		// ---- ANTES da derrota ninguem conhece a casa: o pacote nao leva endereco ----
		EscutaDeBills!.Clear();
		_casaVistaPor.Clear();
		BwPassar(1);
		(bool Revelada, int Sx, int Sy, int K, ulong Seed, int Bytes)? antes = BwUltimaCasa(pl.Id);
		AfirmarBw("ANTES de ele cair, o pacote da casa diz 'nao revelada' e NAO leva endereco (2 bytes: o opcode e o nao)",
				  antes is { Revelada: false, Bytes: 2 }, $"{antes}");

		BillsEWhis.CasaVazaDeTeste = true;
		try
		{
			_casaVistaPor.Clear();
			BwPassar(1);
			AfirmarBw("(defeito injetado: a casa vaza antes da hora) o pacote passa a levar o endereco -- e a afirmacao de cima o pegaria",
					  BwUltimaCasa(pl.Id) is { Revelada: true });
		}
		finally { BillsEWhis.CasaVazaDeTeste = false; }
		_casaVistaPor.Clear();
		BwPassar(1);

		// ---- ele cai ----
		pl.Ficha.CasaDeBillsOuvida = 0;
		EscutaDeFalas!.Clear();
		EscutaDasSagas!.Clear();
		EscutaDeBills.Clear();
		MarcarAgressao(b, pl);
		b.Combate.Nocautear(12);
		BwPassar(0.1);
		AfirmarBw("nocauteado, a fase vira 'em casa' NA HORA -- e vai pro disco antes de qualquer fala",
				  _visita.Fase == FaseDaVisita.EmCasa && BwFaseNoDisco() == FaseDaVisita.EmCasa && _visita.DerrubadoPor == pl.Name,
				  $"{_visita.Fase} / disco {BwFaseNoDisco()} / por '{_visita.DerrubadoPor}'");
		AfirmarBw("...e os dois CONTINUAM na Terra enquanto falam (ninguem some no meio da frase), o Bills ja intocavel",
				  _cenaDivina && _bills.Corpo == b && b.Zone.Equals(TerraDaVisita) && b.Combate.Intocavel);
		BwPassar(1);
		AfirmarBw("...mesmo com o laco de quem-existe rodando", _bills.Corpo == b && _players.ContainsKey(b.Id));

		BwPassar(BillsEWhis.SegundosNoChao + 1 + BillsEWhis.FalasDaDerrota.Length * BillsEWhis.SegundosEntreFalas - 2);
		AfirmarBw("ele se levantou pra falar (de pe, inteiro)", !b.Ficha.KO || _bills.Corpo != b);
		AfirmarBw($"O BILLS DISSE AS COORDENADAS: \"{coordenadas}\"",
				  EscutaDeFalas.Any(e => e.Quem == b.Id && e.Texto.Contains(coordenadas)), $"{EscutaDeFalas.Count} fala(s)");
		AfirmarBw("...e o Whis as repetiu, com o nome do mundo na carta",
				  EscutaDeFalas.Any(e => e.Quem == w.Id && e.Texto.Contains(coordenadas) && e.Texto.Contains(mundo)));
		AfirmarBw($"...as {BillsEWhis.FalasDaDerrota.Length} linhas da despedida sairam, na ordem",
				  EscutaDeFalas.Where(e => e.Quem == b.Id || e.Quem == w.Id).Select(e => e.Texto)
					  .SequenceEqual(BillsEWhis.FalasDaDerrota.Select(x => BillsEWhis.Preencher(x.Texto, coordenadas, mundo))),
				  string.Join(" | ", EscutaDeFalas.Select(e => e.Texto.Length > 24 ? e.Texto[..24] : e.Texto)));

		BwPassar(BillsEWhis.SegundosEntreFalas + 3);
		AfirmarBw("acabada a fala, os dois SAIRAM da Terra",
				  !_players.ContainsKey(b.Id) && !_players.ContainsKey(w.Id) && !ZoneList(TerraDaVisita.Hash).Contains(b));
		AfirmarBw("...o mundo inteiro ouviu o endereco, com o nome de quem o derrubou",
				  EscutaDasSagas.Any(t => t.Contains(coordenadas) && t.Contains(pl.Name)), string.Join(" | ", EscutaDasSagas));

		(bool Revelada, int Sx, int Sy, int K, ulong Seed, int Bytes)? depois = BwUltimaCasa(pl.Id);
		AfirmarBw("...e o pacote da casa agora diz REVELADA, com a celula, a orbita e a semente do mundo certo",
				  depois is { Revelada: true } d && d.Sx == casa.Sx && d.Sy == casa.Sy && d.K == casa.K && d.Seed == casa.Corpo.Seed, $"{depois}");

		// ---- quem nao estava la: a noticia, uma vez por personagem ----
		AfirmarBw("quem estava online ja foi marcado como quem ouviu (a noticia de 'quem nao estava la' nao e pra ele)",
				  pl.Ficha.CasaDeBillsOuvida == casa.Corpo.Seed);
		pl.Ficha.CasaDeBillsOuvida = 0;
		_casaVistaPor.Clear();
		EscutaDeBills.Clear();
		EscutaDeAvisos = [];
		BwPassar(1);
		string noticia = BillsEWhis.Preencher(BillsEWhis.NoticiaDaCasa, coordenadas, mundo);
		AfirmarBw("QUEM NAO ESTAVA LA: no primeiro segundo depois de entrar, recebe o pacote da casa e a noticia por escrito",
				  BwUltimaCasa(pl.Id) is { Revelada: true } && EscutaDeAvisos.Contains(noticia), string.Join(" | ", EscutaDeAvisos));
		EscutaDeAvisos.Clear();
		BwPassar(3);
		AfirmarBw("...UMA vez so (a ficha guarda que ele ja ouviu)", !EscutaDeAvisos.Contains(noticia));
		EscutaDeAvisos = null;
		return casa;
	}

	// =====================================================================
	// 4) A CASA -- os dois parados, intocaveis, sob a gravidade deles
	// =====================================================================
	private void BwACasa(ServerPlayer pl, CasaDeBills casa, ZoneKey zona)
	{
		GD.Print("[bills] ---- 4) a casa: parados como um objeto");
		BwPassar(1);
		if (_bills.Corpo is not { } b || _whis.Corpo is not { } w)
		{
			AfirmarBw("com o mundo da casa pronto, os dois nascem la no segundo seguinte", false, $"bills={_bills.Corpo != null} whis={_whis.Corpo != null}");
			return;
		}

		AfirmarBw($"os dois estao NA CASA ({zona}), e nao mais na Terra",
				  b.Zone.Equals(zona) && w.Zone.Equals(zona) && Espaco.ZonaDe(casa.Corpo).Equals(zona));
		AfirmarBw("PARADOS: sem mente, sem presa, intocaveis -- e o Whis ao lado do Bills",
				  _bills.Modo == ModoDivino.Parado && _whis.Modo == ModoDivino.Parado && b.Cerebro == null && w.Cerebro == null
				  && b.Combate.Intocavel && w.Combate.Intocavel && !b.Moving && !w.Moving
				  && (w.Pos - b.Pos).Length <= (BillsEWhis.TilesEntreOsDois + 2.5f) * ZoneCollision.TileSize);
		ZoneCollision? chaoDaCasa = MundoDaZona(zona)?.Colisao;
		int celX = (int)MathF.Floor(b.Pos.X / ZoneCollision.TileSize), celY = (int)MathF.Floor(b.Pos.Y / ZoneCollision.TileSize);
		AfirmarBw("LADO A LADO DE VERDADE: na mesma linha, a dois tiles um do outro, com chao firme nos tres tiles (num mundo de lagos 'o ponto livre mais perto' era a diagonal)",
				  chaoDaCasa != null && Math.Abs(w.Pos.Y - b.Pos.Y) < 0.5f
				  && Math.Abs(w.Pos.X - b.Pos.X - BillsEWhis.TilesEntreOsDois * ZoneCollision.TileSize) < 0.5f
				  && chaoDaCasa.ServeDeChao(celX, celY) && chaoDaCasa.ServeDeChao(celX + 1, celY) && chaoDaCasa.ServeDeChao(celX + 2, celY),
				  $"Bills ({b.Pos.X:0},{b.Pos.Y:0}) Whis ({w.Pos.X:0},{w.Pos.Y:0})");
		AfirmarBw("...longe do tile de pouso (todo mundo que chega cai nele)",
				  MundoDaZona(zona)?.Chegada is { } chegada && (b.Pos - chegada).Length >= 3 * ZoneCollision.TileSize
				  && (w.Pos - chegada).Length >= 3 * ZoneCollision.TileSize);
		AfirmarBw($"a gravidade daqui ({casa.Gravidade:0}x) nao os esmaga: nasceram aclimatados",
				  !Esmagamento.Esmaga(b.Ficha) && !Esmagamento.Esmaga(w.Ficha), $"maestria {b.Ficha.GravMastered:0}x / {w.Ficha.GravMastered:0}x");

		// INTOCAVEL DE VERDADE: o resolvedor de golpes (o de producao) devolve "nada" contra um corpo parado.
		double vida = b.Ficha.HP;
		GolpeResultado r = MeleeResolver.Resolver(pl.Combate, b.Combate, 0, _rng);
		AfirmarBw("um soco de verdade num deles parado nao encosta (o resolvedor de golpes o recusa)",
				  r.Dano == 0 && b.Ficha.HP == vida && r.Desfecho == default);

		// O QUE E DE CHEFE E NAO E DELES: a memoria de chefe visto (a copia na mente) e o embaralho do planeta frio.
		BwLevar(pl, zona, new Vec2(b.Pos.X, b.Pos.Y + 48));
		pl.ChefesVistos.Remove(BillsEWhis.MoldeDoBills);
		pl.ChefesVistos.Remove(BillsEWhis.MoldeDoWhis);
		TickDoRoteiro();
		AfirmarBw("ver os dois NAO os grava na memoria de chefes (nao ha copia deles pra enfrentar na mente)",
				  !pl.ChefesVistos.Contains(BillsEWhis.MoldeDoBills) && !pl.ChefesVistos.Contains(BillsEWhis.MoldeDoWhis));
		AfirmarBw("...e eles nao sao embaralhados quando o planeta esfria (sao de ficha de chefe)",
				  !PasseiaSozinho(b, null) && !PasseiaSozinho(w, null));

		// O RUMO, A QUEM CHEGA: uma vez por chegada (o host acabou de ser posto neste mundo, ao lado deles).
		_cientesDoRumo.Clear();
		EscutaDeAvisos = [];
		BwLevar(pl, zona, new Vec2(b.Pos.X - 20 * ZoneCollision.TileSize, b.Pos.Y));
		BwPassar(1);
		string rumoEsperado = BillsEWhis.RumoDosDois.Replace("{rumo}", RumoDe(pl.Pos, b.Pos));
		AfirmarBw($"QUEM CHEGA ao mundo deles ouve o RUMO (vinte tiles a oeste: \"{rumoEsperado}\")",
				  EscutaDeAvisos.Contains(rumoEsperado) && rumoEsperado.Contains("leste"), string.Join(" | ", EscutaDeAvisos));
		EscutaDeAvisos.Clear();
		BwPassar(3);
		AfirmarBw("...UMA vez por chegada: parado la, nao ouve de novo", !EscutaDeAvisos.Any(a => a.StartsWith("Bills e Whis estão", StringComparison.Ordinal)));
		BwLevar(pl, TerraDaVisita, PontoDeNascimento(TerraDaVisita));
		BwPassar(1);
		BwLevar(pl, zona, new Vec2(b.Pos.X, b.Pos.Y + ZoneCollision.TileSize));
		EscutaDeAvisos.Clear();
		BwPassar(1);
		AfirmarBw("...e quem SAI do mundo e volta ouve de novo (agora \"bem do seu lado\")",
				  EscutaDeAvisos.Any(a => a.StartsWith("Bills e Whis estão", StringComparison.Ordinal) && a.Contains("do seu lado")), string.Join(" | ", EscutaDeAvisos));
		SemRumoAoChegarDeTeste = true;
		try
		{
			_cientesDoRumo.Clear();
			EscutaDeAvisos.Clear();
			BwPassar(1);
			AfirmarBw("(defeito injetado: ninguem ouve o rumo) quem chega nao e avisado de pra que lado eles estao -- e as afirmacoes de cima reprovam",
					  !EscutaDeAvisos.Any(a => a.StartsWith("Bills e Whis estão", StringComparison.Ordinal)));
		}
		finally { SemRumoAoChegarDeTeste = false; }
		EscutaDeAvisos = null;

		// ELES RECEBEM A VISITA: cada um fala sozinho de vez em quando, com alguem por perto.
		EscutaDeFalas!.Clear();
		_whis.ProximaRecepcao = _bills.ProximaRecepcao = 0;
		BwPassar(1);
		AfirmarBw("com visita por perto o Whis recebe (uma das falas dele) e o Bills ronca (um emote)",
				  EscutaDeFalas.Any(e => e.Quem == w.Id && BillsEWhis.WhisRecebe.Contains(e.Texto))
				  && EscutaDeFalas.Any(e => e.Quem == b.Id && e.Canal == Protocol.Fala.Emote && e.Texto == BillsEWhis.BillsDorme),
				  string.Join(" | ", EscutaDeFalas.Select(e => $"{e.Canal}:{e.Texto}")));
		EscutaDeFalas.Clear();
		BwPassar(3);
		AfirmarBw("...e nao repetem a cada segundo (ha um intervalo)", EscutaDeFalas.Count == 0, $"{EscutaDeFalas.Count}");
	}

	// =====================================================================
	// 5b) A VISITA QUE CHEGA COM O TRONO JA OCUPADO -- ninguem anuncia um Bills que nao existe
	// =====================================================================
	private void BwAVisitaSemOBills(ServerPlayer pl)
	{
		GD.Print("[bills] ---- 5b) o dia da visita com o titulo ja na mao de um jogador");
		EstadoDaVisita guardada = _visita;
		ZerarBills();
		_tronos[BillsEWhis.CargoDoBills] = "conta_de_um_deus";
		try
		{
			_visita = new EstadoDaVisita { Fase = FaseDaVisita.ACaminho, DiaDaChegada = DiaDoMundo };
			EscutaDasSagas!.Clear();
			EscutaDeFalas!.Clear();
			BwPassar(1);
			AfirmarBw("chegado o dia com o titulo OCUPADO (so um admin consegue), o mundo NAO ouve 'Bills pousou na Terra' -- ele nao existe",
					  !EscutaDasSagas.Contains(BillsEWhis.AvisoDaChegada) && _bills.Corpo == null, string.Join(" | ", EscutaDasSagas));
			AfirmarBw("...a visita se encerra sem luta, o Whis (que existe) conta onde fica a casa, e a historia vai pra 'em casa'",
					  _visita.Fase == FaseDaVisita.EmCasa && _whis.Corpo is { } w
					  && EscutaDeFalas.Any(e => e.Quem == w.Id && e.Texto.Contains("Sistema", StringComparison.Ordinal)),
					  $"fase {_visita.Fase}, {EscutaDeFalas.Count} fala(s)");
			BwPassar(BillsEWhis.SegundosEntreFalas + 2);
			AfirmarBw("...e o endereco e anunciado ao mundo do mesmo jeito (a casa abre com o Whis)",
					  EscutaDasSagas.Any(t => t.Contains("A visita de Bills à Terra terminou", StringComparison.Ordinal)), string.Join(" | ", EscutaDasSagas));
		}
		finally
		{
			_tronos.Remove(BillsEWhis.CargoDoBills);
			ZerarBills();
			_visita = guardada;
			SalvarBills();
		}
		BwPassar(1);
		AfirmarBw("(montagem) de volta: os dois em casa, parados", _bills.Corpo != null && _whis.Corpo != null && _visita.Fase == FaseDaVisita.EmCasa);
	}

	// =====================================================================
	// 4b) A CASA DESTRUIDA -- eles se mudam pra seguinte da lista, e o mundo fica sabendo
	// =====================================================================
	private void BwACasaDestruida(ServerPlayer pl, CasaDeBills casa, ZoneKey zona)
	{
		GD.Print("[bills] ---- 4b) a casa destruida: eles se mudam");
		IReadOnlyList<CasaDeBills> casas = BillsEWhis.Casas(SeedDoUniverso);
		if (casas.Count < 2) { AfirmarBw("(montagem) ha uma segunda casa na lista deste universo", false); return; }
		CasaDeBills segunda = casas[1];
		ChaveDePlaneta chave = ChaveDePlaneta.De(casa.Corpo);

		pl.Ficha.CasaDeBillsOuvida = casa.Corpo.Seed;
		EscutaDasSagas!.Clear();
		EscutaDeBills!.Clear();
		EscutaDeAvisos = [];
		_mortos.Por(new EstadoDaMorte { Chave = chave.Texto, Nome = casa.Corpo.Nome, Fase = FaseDaMorte.Destruido, Motivo = "bancada do Bills" });
		try
		{
			BwPassar(1);
			AfirmarBw("A CASA FOI DESTRUIDA: os dois saem dela (a casa passa a ser a seguinte da lista, que ainda esta nascendo)",
					  CasaAtual()?.Corpo.Seed == segunda.Corpo.Seed && (_bills.Corpo == null || !_bills.Corpo.Zone.Equals(zona)));

			ZoneKey? nova = MundoDaCasaProntoDeTeste(segunda.Corpo);
			BwPassar(1);
			AfirmarBw($"...e reaparecem na SEGUNDA casa ({segunda.Corpo.Nome}, {segunda.Gravidade:0}x), parados e lado a lado",
					  nova is { } z && _bills.Corpo is { } b2 && _whis.Corpo is { } w2 && b2.Zone.Equals(z) && w2.Zone.Equals(z)
					  && _bills.Modo == ModoDivino.Parado && Math.Abs(w2.Pos.Y - b2.Pos.Y) < 0.5f);
			string novoEndereco = BillsEWhis.Coordenadas(segunda);
			AfirmarBw($"...o MUNDO ouve a mudanca, com o endereco novo ({novoEndereco})",
					  EscutaDasSagas.Any(t => t.Contains(novoEndereco) && t.Contains("se mudou")), string.Join(" | ", EscutaDasSagas));
			AfirmarBw("...o pacote da casa leva o endereco novo a quem esta online (a carta estelar troca a marca de lugar)",
					  BwUltimaCasa(pl.Id) is { Revelada: true } d && d.Seed == segunda.Corpo.Seed && d.Sx == segunda.Sx && d.Sy == segunda.Sy && d.K == segunda.K,
					  $"{BwUltimaCasa(pl.Id)}");
			AfirmarBw("...e quem ouviu o anuncio NAO recebe, por cima, a noticia de 'quem nao estava la'",
					  pl.Ficha.CasaDeBillsOuvida == segunda.Corpo.Seed && !EscutaDeAvisos.Any(a => a.StartsWith("Corre a notícia", StringComparison.Ordinal)),
					  string.Join(" | ", EscutaDeAvisos));
		}
		finally
		{
			_mortos.Tirar(chave);
			EscutaDeAvisos = null;
		}

		// O PLANETA VOLTA (um admin o restaurou): a casa e funcao pura do que existe, e eles voltam pra primeira.
		BwPassar(1);
		BwPassar(1);
		AfirmarBw("restaurado o planeta, a casa volta a ser a primeira -- e eles voltam pra la",
				  CasaAtual()?.Corpo.Seed == casa.Corpo.Seed && _bills.Corpo is { } b3 && b3.Zone.Equals(zona) && _whis.Corpo is { } w3 && w3.Zone.Equals(zona));
	}

	// =====================================================================
	// 5) EXISTE <=> CARGO VAGO
	// =====================================================================
	private void BwQuemExiste(ServerPlayer pl)
	{
		GD.Print("[bills] ---- 5) existe <=> cargo vago (cada um pelo cargo dele)");
		AfirmarBw("com os dois tronos vagos, os dois existem", _bills.Corpo != null && _whis.Corpo != null);

		_tronos[BillsEWhis.CargoDoWhis] = "conta_de_um_anjo";
		BwPassar(1);
		AfirmarBw("um jogador vira ANJO: o Whis deixa de existir -- e o Bills fica",
				  _whis.Corpo == null && _bills.Corpo != null && !_players.Values.Any(p => p.Race == BillsEWhis.RacaDoWhis));
		_tronos.Remove(BillsEWhis.CargoDoWhis);
		BwPassar(1);
		AfirmarBw("o cargo de Anjo VAGA de novo: o Whis volta (funcao pura do trono, sem estado a mais)", _whis.Corpo != null);

		_tronos[BillsEWhis.CargoDoBills] = "conta_de_um_deus";
		BwPassar(1);
		AfirmarBw("um jogador vira DEUS DA DESTRUICAO: o Bills deixa de existir -- e o Whis fica",
				  _bills.Corpo == null && _whis.Corpo != null && !_players.Values.Any(p => p.Race == BillsEWhis.RacaDoBills));

		BillsEWhis.ExisteSempreDeTeste = true;
		try
		{
			BwPassar(1);
			AfirmarBw("(defeito injetado: o corpo nao olha o trono) com o titulo na mao de um jogador o Bills continua no mundo",
					  _bills.Corpo != null);
		}
		finally { BillsEWhis.ExisteSempreDeTeste = false; }
		BwPassar(1);
		AfirmarBw("(sem o defeito) ele sai de novo", _bills.Corpo == null);

		_tronos.Remove(BillsEWhis.CargoDoBills);
		BwPassar(1);
		AfirmarBw("o titulo VAGA de novo: o Bills volta pra casa", _bills.Corpo is { } b && b.Zone.Equals(_whis.Corpo!.Zone));
	}

	// =====================================================================
	// 6) O MENU -- o servidor aponta, e confere cada pedido
	// =====================================================================
	private void BwOMenu(ServerPlayer pl, ZoneKey zona, List<ServerPlayer> forjados)
	{
		GD.Print("[bills] ---- 6) o menu da tecla E: o que o servidor aponta e o que ele recusa");
		if (_bills.Corpo is not { } b || _whis.Corpo is not { } w) { AfirmarBw("(montagem) os dois estao em casa", false); return; }
		pl.Ficha.GravMastered = 500;
		AplicarGravidade(pl);

		// ---- a tabela do menu ----
		AfirmarBw("o menu do Whis tem UMA opcao (treinar) e o do Bills tem DUAS (treinar e desafiar pelo titulo)",
				  Interacoes.De(BillsEWhis.TipoWhis).Select(a => a.Verbo).SequenceEqual([BillsEWhis.VerboTreinarComWhis])
				  && Interacoes.De(BillsEWhis.TipoBills).Select(a => a.Verbo).SequenceEqual([BillsEWhis.VerboTreinarComBills, BillsEWhis.VerboDesafiar]),
				  string.Join(", ", Interacoes.De(BillsEWhis.TipoBills).Select(a => a.Rotulo)));
		AfirmarBw("...e os quatro verbos cabem no canal de verbs (24 letras)",
				  ((string[])[BillsEWhis.VerboTreinarComWhis, BillsEWhis.VerboTreinarComBills, BillsEWhis.VerboDesafiar, BillsEWhis.VerboParar]).All(v => v.Length <= 24));

		// ---- o que o servidor APONTA ----
		BwLevar(pl, zona, new Vec2(w.Pos.X, w.Pos.Y + 40));
		EscutaDeBills!.Clear();
		_divinoApontado.Clear();
		BwPassar(0.3);
		AfirmarBw("ao lado do Whis, o servidor aponta o corpo DELE com o menu do Whis",
				  BwUltimoApontado(pl.Id) is { } ap && ap.Corpo == w.Id && ap.Tipo == BillsEWhis.TipoWhis && ap.Nome == "Whis", $"{BwUltimoApontado(pl.Id)}");
		BwLevar(pl, zona, new Vec2(b.Pos.X, b.Pos.Y + 40));
		BwPassar(0.3);
		AfirmarBw("ao lado do Bills, aponta o do Bills", BwUltimoApontado(pl.Id) is { } ap2 && ap2.Corpo == b.Id && ap2.Tipo == BillsEWhis.TipoBills);
		BwLevar(pl, zona, new Vec2(b.Pos.X, b.Pos.Y + 10 * ZoneCollision.TileSize));
		BwPassar(0.3);
		AfirmarBw("longe dos dois, o apontado e APAGADO (id zero)", BwUltimoApontado(pl.Id) is { Corpo: 0 });
		int pacotes = EscutaDeBills.Count;
		BwPassar(2);
		AfirmarBw("...e parado nao sai pacote nenhum (so quando a resposta muda)", EscutaDeBills.Count == pacotes, $"{EscutaDeBills.Count - pacotes} a mais");

		// A SESSAO QUE COMECA LONGE DOS DOIS: o cliente atravessa o relog com o apontado velho na memoria.
		_divinoApontado.Clear();
		pacotes = EscutaDeBills.Count;
		BwPassar(0.5);
		AfirmarBw("numa sessao nova, longe dos dois, sai UM 'nenhum' (e o que apaga o apontado velho do cliente) -- e so um",
				  EscutaDeBills.Count == pacotes + 1 && BwUltimoApontado(pl.Id) is { Corpo: 0 }, $"{EscutaDeBills.Count - pacotes} pacote(s)");

		// ---- os pedidos RECUSADOS (cada um com a frase, e nenhum abre luta) ----
		List<string> Pedir(string verbo) => Ouvir(() => ComandoDeInteracao(pl, verbo, ""));
		bool SemLuta() => _whis.Sessao == null && _bills.Sessao == null && _whis.Modo == ModoDivino.Parado && _bills.Modo == ModoDivino.Parado;

		// (2026-10-25) o treino pede o ki divino desperto: o aluno o tem aqui, e cada recusa abaixo e pela razao DELA (a do ki divino vem no fim)
		GodKiState? kiDivinoDoAluno = pl.Ficha.godki;
		pl.Ficha.godki = new GodKiState { awakened = true };

		List<string> longe = Pedir(BillsEWhis.VerboTreinarComWhis);
		AfirmarBw("LONGE (dez tiles): o pedido de treino e recusado, com a frase",
				  SemLuta() && Disse(longe, "longe demais"), Ultimos(longe));

		BillsEWhis.MenuSemValidacaoDeTeste = true;
		try
		{
			Pedir(BillsEWhis.VerboTreinarComWhis);
			AfirmarBw("(defeito injetado: o servidor nao confere o pedido) o MESMO pedido de longe abre a luta", _whis.Sessao != null);
		}
		finally
		{
			BillsEWhis.MenuSemValidacaoDeTeste = false;
			if (_whis.Sessao != null) EncerrarASessao(_whis, FimDaSessao.ParceiroParou);
		}

		BwLevar(pl, TerraDaVisita, PontoDeNascimento(TerraDaVisita));
		List<string> outroMundo = Pedir(BillsEWhis.VerboTreinarComBills);
		AfirmarBw("NOUTRO PLANETA (o pedido forjado da Terra): recusado -- 'nao esta neste mundo'",
				  SemLuta() && Disse(outroMundo, "não está neste mundo"), Ultimos(outroMundo));

		BwLevar(pl, zona, new Vec2(w.Pos.X, w.Pos.Y + 40));
		pl.Combate.Nocautear(60);
		List<string> caido = Pedir(BillsEWhis.VerboTreinarComWhis);
		AfirmarBw("CAIDO (nocauteado ao lado dele): recusado", SemLuta() && Disse(caido, "caído"), Ultimos(caido));
		pl.Combate.Levantar();
		pl.Combate.Curar();

		BwLevar(pl, zona, new Vec2(w.Pos.X + (w.Pos.X >= b.Pos.X ? 48 : -48), w.Pos.Y));
		List<string> errado = Pedir(BillsEWhis.VerboDesafiar);
		AfirmarBw("FORJADO: 'desafiar' mandado de quem esta ao alcance do WHIS e fora do alcance do Bills e recusado -- o alvo do verbo e o Bills",
				  SemLuta() && AoAlcanceDaTeclaE(pl, w) && !AoAlcanceDaTeclaE(pl, b) && Disse(errado, "Bills está longe demais"), Ultimos(errado));
		BwLevar(pl, zona, new Vec2(w.Pos.X, w.Pos.Y + 40));

		List<string> semLuta = Pedir(BillsEWhis.VerboParar);
		AfirmarBw("FORJADO: 'parar' sem luta nenhuma so devolve a frase", SemLuta() && Disse(semLuta, "não está em luta"), Ultimos(semLuta));

		pl.Ficha.GravMastered = 1;
		AplicarGravidade(pl);
		List<string> esmagado = Pedir(BillsEWhis.VerboTreinarComWhis);
		AfirmarBw("ESMAGADO (a gravidade daqui prende quem nao a aguenta): recusado -- nao ha como lutar sem se mexer",
				  SemLuta() && Disse(esmagado, "gravidade"), Ultimos(esmagado));
		pl.Ficha.GravMastered = 500;
		AplicarGravidade(pl);

		// ---- (2026-10-25) SEM O KI DIVINO DESPERTO, NADA DE TREINO (o dono: "so de pra treinar com bills e whis caso vc tenha god ki despertado") ----
		pl.Ficha.godki = new GodKiState { awakened = false, mastery = 0 };
		EscutaDeFalas!.Clear();
		BwLevar(pl, zona, new Vec2(w.Pos.X, w.Pos.Y + 40));
		List<string> semKiComOWhis = Pedir(BillsEWhis.VerboTreinarComWhis);
		BwLevar(pl, zona, new Vec2(b.Pos.X, b.Pos.Y + 40));
		List<string> semKiComOBills = Pedir(BillsEWhis.VerboTreinarComBills);
		AfirmarBw("**SEM O KI DIVINO DESPERTO, O TREINO NAO ABRE** (o dono, 2026-10-25): de perto, de pe e no lugar certo, o Whis e o Bills recusam a aula -- cada um com a fala dele, e o aviso",
				  SemLuta() && Disse(semKiComOWhis, "ki divino") && Disse(semKiComOBills, "ki divino")
				  && EscutaDeFalas.Any(e => e.Quem == w.Id && e.Texto == BillsEWhis.WhisSemKiDivino)
				  && EscutaDeFalas.Any(e => e.Quem == b.Id && e.Texto == BillsEWhis.BillsSemKiDivinoNoTreino),
				  Ultimos(semKiComOWhis) + " | " + Ultimos(semKiComOBills));
		BillsEWhis.TreinoSemKiDivinoDeTeste = true;
		try
		{
			Pedir(BillsEWhis.VerboTreinarComBills);
			AfirmarBw("(defeito injetado: o treino nao pede o ki divino) o MESMO pedido abre a aula -- e a regua de cima reprova", _bills.Sessao != null);
		}
		finally
		{
			BillsEWhis.TreinoSemKiDivinoDeTeste = false;
			if (_bills.Sessao != null) EncerrarASessao(_bills, FimDaSessao.ParceiroParou);
		}
		pl.Ficha.godki = kiDivinoDoAluno ?? new GodKiState();
		pl.Ficha.godki.awakened = true;   // daqui em diante o aluno tem o ki divino desperto: o treino pede
		BwLevar(pl, zona, new Vec2(w.Pos.X, w.Pos.Y + 40));

		AfirmarBw("verbo que nao e deste sistema nao e engolido por ele", !ComandoDeBills(pl, "abrir_tech", ""));
	}

	// =====================================================================
	// 7) O TREINO COM O WHIS -- o triplo, o Instinto que nao cansa, e nada de efeito visual
	// =====================================================================
	private void BwOTreinoComOWhis(ServerPlayer pl, ZoneKey zona, List<ServerPlayer> forjados)
	{
		GD.Print("[bills] ---- 7) o treino com o Whis");
		if (_bills.Corpo is not { } b || _whis.Corpo is not { } w) { AfirmarBw("(montagem) os dois estao em casa", false); return; }

		pl.Ficha.BP = 4e9;
		pl.Ficha.Statify();
		pl.Ficha.PowerLevel();
		pl.Combate.Letal = true;
		BwLevar(pl, zona, new Vec2(w.Pos.X, w.Pos.Y + 40));

		EscutaDeFalas!.Clear();
		EscutaDeAnuncios = [];
		EscutaDeEfeitos = [];
		List<string> ouviu = Ouvir(() => ComandoDeInteracao(pl, BillsEWhis.VerboTreinarComWhis, ""));
		AfirmarBw("o pedido de perto, de pe e no lugar certo ABRE o treino (pelo despacho de verbs de producao)",
				  _whis.Sessao is { Desafio: false, Lutando: true } s && ReferenceEquals(s.Parceiro, pl) && _whis.Modo == ModoDivino.NaSessao, Ultimos(ouviu));
		if (_whis.Sessao == null) return;

		AfirmarBw("...o Whis ganhou mente, a presa dele e SO quem pediu, e ele deixou de ser intocavel",
				  w.Cerebro != null && PresaDoNpc(w)?.Id == pl.Id && !w.Combate.Intocavel);
		AfirmarBw("...ele fala ao comecar, e o Bills ao lado continua parado e intocavel",
				  EscutaDeFalas.Any(e => e.Quem == w.Id && e.Texto == BillsEWhis.WhisComecaOTreino) && _bills.Modo == ModoDivino.Parado && b.Combate.Intocavel);
		AfirmarBw("...e o golpe LETAL de quem treina foi desligado (treino nao mata nem aleija)", !pl.Combate.Letal);

		// ---- (2026-10-31, o pedido 205) O WHIS NAO SE FERE: o golpe encosta (pelo funil unico do dano), e a vida dele fica ----
		BodyPart? membroDoWhis = w.Combate.Corpo.Partes.FirstOrDefault(p => p.Papel == Vitalidade.Membro && !p.Decepado);
		double vidaDoWhis = w.Combate.Corpo.Partes.Sum(p => p.Vida);
		bool encostou = membroDoWhis != null && w.Combate.Ferir(membroDoWhis, membroDoWhis.VidaMax * 0.9, letal: true);
		AfirmarBw("(o pedido 205) **O WHIS NAO SE FERE**: um golpe letal de 90% de um membro encosta, e a vida dele fica onde estava (vida infinita)",
				  encostou && Math.Abs(w.Combate.Corpo.Partes.Sum(p => p.Vida) - vidaDoWhis) < 1e-6 && !w.Ficha.KO,
				  $"encostou={encostou}, vida {vidaDoWhis:0.#} -> {w.Combate.Corpo.Partes.Sum(p => p.Vida):0.#}");

		// ---- (2026-10-25) SEMPRE 3x o EXPRESSO de agora, no Instinto Perfeito que nao aumenta o poder dele -- ele ACOMPANHA, nas duas direcoes ----
		double Vezes() => w.Ficha.expressedBP / Math.Max(pl.Ficha.expressedBP, 1);
		BwPassar(0.3);
		double pico = pl.Ficha.expressedBP;
		AfirmarBw("**O WHIS TEM 3x O PODER EXPRESSO DE QUEM TREINA** (o dono, 2026-10-25: 'whis vai ter 3x o bp expresso do jogador e e considerado q esta usando UI mas sem aumentar o bp'): no Instinto Perfeito, e o numero da luta e o triplo",
				  Math.Abs(Vezes() - 3) <= 0.03 && w.Forma.Atual == BillsEWhis.FormaDoWhis,
				  $"Whis {w.Ficha.expressedBP:N0} = {Vezes():0.000}x o aluno {pico:N0}; forma '{w.Forma.Atual}'");

		pl.Ficha.BP *= 7;                       // o jogador "se transforma": o expresso dele sobe sete vezes
		pl.Ficha.Statify();
		pl.Ficha.PowerLevel();
		BwPassar(0.3);
		double picoNovo = pl.Ficha.expressedBP;
		AfirmarBw("o jogador fica sete vezes mais forte no meio da luta: o Whis ACOMPANHA -- 3x o expresso novo",
				  Math.Abs(Vezes() - 3) <= 0.03, $"{Vezes():0.000}x o aluno {picoNovo:N0}");
		pl.Ficha.BP /= 7;
		pl.Ficha.Statify();
		pl.Ficha.PowerLevel();
		BwPassar(0.3);
		AfirmarBw("...e quando o jogador volta a ser fraco, o Whis DESCE junto: sempre 3x o expresso de AGORA (era o pico da aula ate 2026-10-25)",
				  Math.Abs(Vezes() - 3) <= 0.03, $"{Vezes():0.000}x o aluno {pl.Ficha.expressedBP:N0} (o pico era {picoNovo:N0})");

		foreach (BodyPart p in w.Combate.Corpo.Partes) if (p.Papel == Vitalidade.Membro) p.Vida = p.VidaMax * 0.6;
		w.Combate.SincronizarVida();
		w.Ficha.PowerLevel();
		BwPassar(0.3);
		AfirmarBw("FERIDO (60% de cada membro), o Whis continua 3x o expresso de quem treina",
				  Math.Abs(Vezes() - 3) <= 0.03, $"{Vezes():0.000}x com HP {w.Ficha.HP:0}");

		BillsEWhis.TreinoSemMultiploDeTeste = true;
		try
		{
			BwPassar(0.3);
			AfirmarBw("(defeito injetado: sem o multiplo) o Whis fica com o MESMO expresso de quem treina -- e a afirmacao do triplo reprova",
					  Math.Abs(Vezes() - 3) > 0.5, $"{Vezes():0.000}x");
		}
		finally { BillsEWhis.TreinoSemMultiploDeTeste = false; }
		BwPassar(0.3);

		// ---- o Instinto: ligado, a 100%, e SEM QUEDA ----
		AfirmarBw("o Ultra Instinto do Whis: aprendido, maestria 100, precisao 100, a passiva LIGADA -- e a esquiva no teto dela",
				  w.UltraInstinct is { Aprendida: true, Ligada: true, Real: 100, Atual: 100 }
				  && Math.Abs(w.Combate.ChanceEsquiva - Disciplinas.ChanceDeEsquiva(100, contraKi: false)) < 1e-9,
				  $"precisao {w.UltraInstinct.Atual:0.0}, esquiva {w.Combate.ChanceEsquiva:0.0}%");

		for (int i = 0; i < 30 * 120; i++) { w.Combate.EntrarEmCombate(); TickDasDisciplinas(w, Protocol.TickSeconds); TickDeBills(Protocol.TickSeconds); _whis.Sessao!.Acaba += 1; }
		AfirmarBw("dois minutos de luta com a passiva ligada: a precisao dele NAO CAIU (a de um jogador teria ido a 40)",
				  w.UltraInstinct.Atual == 100 && Math.Abs(w.Combate.ChanceEsquiva - 45) < 1e-9 && _whis.Sessao != null,
				  $"precisao {w.UltraInstinct.Atual:0.00}, esquiva {w.Combate.ChanceEsquiva:0.00}%");

		BillsEWhis.InstintoQueCansaDeTeste = true;
		try
		{
			for (int i = 0; i < 30 * 60; i++) { w.Combate.EntrarEmCombate(); TickDasDisciplinas(w, Protocol.TickSeconds); TickDeBills(Protocol.TickSeconds); _whis.Sessao!.Acaba += 1; }
			AfirmarBw("(defeito injetado: o Instinto dele cansa como o de um jogador) em um minuto a precisao cai -- e a afirmacao de cima reprova",
					  w.UltraInstinct.Atual < 80, $"precisao {w.UltraInstinct.Atual:0.0}");
		}
		finally { BillsEWhis.InstintoQueCansaDeTeste = false; }
		BwPassar(0.1);
		AfirmarBw("(sem o defeito) a precisao volta ao cheio no tique seguinte", w.UltraInstinct.Atual == 100);

		// ---- a esquiva ACONTECE, pelo resolvedor de producao -- e ele nao fica sem folego pra ela ----
		// (2026-10-24) A AMOSTRA E DOS GOLPES QUE CHEGAM, e nao dos que saem: no Ultra Instinto Perfeito (o "sempre" do dono) quase todo golpe
		// ja e desviado ANTES da esquiva do instinto, e em 12 mil saidos so 169 chegavam -- 53% por sorte. Agora ate 1500 chegarem.
		int esquivas = 0, acertos = 0, golpes = 0;
		var sorte = new Random(20261011);
		for (; golpes < 400_000 && esquivas + acertos < 1500; golpes++)
		{
			int i = golpes;
			GolpeResultado g = MeleeResolver.Resolver(pl.Combate, w.Combate, 0, sorte);
			if (g.EsquivaAtiva) esquivas++;
			else if (g.Desfecho != Desfecho.Esquivou) acertos++;
			if (w.Ficha.KO) w.Combate.Levantar();
			w.Combate.Curar();
			w.Combate.Bloqueando = false;
			pl.Combate.Stun = 0;
			pl.Combate.Recarga = 0;
			if (i % 4 == 0) { _whis.Sessao!.Acaba += 60; TickDeBills(Protocol.TickSeconds); }
		}
		TickDeBills(Protocol.TickSeconds);
		double taxa = esquivas / (double)Math.Max(esquivas + acertos, 1);
		AfirmarBw($"em {golpes} golpes de verdade, o Instinto desvia de ~45% dos que iam acertar (e nunca falta Ki pra desviar)",
				  esquivas + acertos >= 1500 && Math.Abs(taxa - 0.45) <= 0.04 && w.Ficha.Ki >= w.Ficha.MaxKi * 0.9,
				  $"{esquivas} esquivas do instinto em {esquivas + acertos} golpes que chegariam = {taxa:P1}; Ki {w.Ficha.Ki / Math.Max(w.Ficha.MaxKi, 1):P0}");

		// ---- (2026-10-24) o Ultra Instinto Perfeito: ele ESTA na forma, e nenhum efeito visual sai dela ----
		AfirmarBw("O WHIS ESTA NO ULTRA INSTINTO PERFEITO (no servidor, o dono: 'sempre') e NENHUM efeito visual: nao saiu anuncio de forma nem pacote de efeito dele, e a sincronia de quem chega nao conta forma nenhuma",
				  w.Forma.Atual == BillsEWhis.FormaDoWhis && w.FormaSemVisual && !EscutaDeAnuncios.Any(e => e.Quem == w.Id)
				  && !EscutaDeEfeitos.Any(e => e.Quem == w.Id) && PacotesDeEstado(w).Count == 0,
				  $"forma {w.Forma.Atual}, {EscutaDeAnuncios.Count(e => e.Quem == w.Id)} anuncio(s), {EscutaDeEfeitos.Count(e => e.Quem == w.Id)} efeito(s), {PacotesDeEstado(w).Count} pacote(s) de sincronia");

		// ---- cair no treino NAO e derrota ----
		double bpDaLuta = pl.Ficha.BP;
		pl.Ficha.BP = 1000;                     // abaixo do teto do Zenkai (um Saiyajin forte demais ja nao o recebe de ninguem)
		pl.Ficha.Statify();
		pl.Ficha.PowerLevel();
		BwPassar(0.3);
		pl.Ficha.zenkaiGuardado = 1000;   // (2026-10-26) um banco do Zenkai -- e cair no treino nao o solta
		double bpAntes = pl.Ficha.BP;
		AoPerderALuta(pl, w, morreu: false);
		AfirmarBw("cair no treino NAO e derrota: nenhum Zenkai (o adversario tem sempre o triplo -- seria uma fabrica)",
				  pl.Ficha.BP == bpAntes, $"{bpAntes:N0} -> {pl.Ficha.BP:N0}");
		BillsEWhis.TreinoEhDerrotaDeTeste = true;
		try
		{
			pl.Ficha.zenkaiGuardado = 1000;   // (2026-10-26) um banco do Zenkai -- e cair no treino nao o solta
			AoPerderALuta(pl, w, morreu: false);
			AfirmarBw($"(defeito injetado: o treino conta como derrota) o Saiyajin ganha Zenkai por apanhar do Whis ({pl.Race})",
					  pl.Ficha.BP > bpAntes || !pl.Ficha.HasZenkai(), $"{bpAntes:N0} -> {pl.Ficha.BP:N0}");
		}
		finally { BillsEWhis.TreinoEhDerrotaDeTeste = false; }
		pl.Ficha.BP = bpDaLuta;
		pl.Ficha.Statify();
		pl.Ficha.PowerLevel();
		BwPassar(0.3);

		// ---- ocupado: um de cada vez -- mas o Bills esta livre ----
		ServerPlayer outro = BwForjar("Segundo", "Human", zona, new Vec2(w.Pos.X + 20, w.Pos.Y + 40), 3e9, forjados);
		outro.Ficha.GravMastered = 500;
		outro.Ficha.godki = new GodKiState { awakened = true };   // (2026-10-25) o treino pede o ki divino desperto
		AplicarGravidade(outro);
		EscutaDeFalas.Clear();
		outro.Pos = new Vec2(w.Pos.X + 20, w.Pos.Y + 40);
		List<string> ocupado = Ouvir(() => ComandoDeInteracao(outro, BillsEWhis.VerboTreinarComWhis, ""));
		AfirmarBw("um SEGUNDO jogador pede o Whis no meio da aula: recusado ('um de cada vez'), e a aula continua",
				  ReferenceEquals(_whis.Sessao?.Parceiro, pl) && Disse(ocupado, "ocupado") && EscutaDeFalas.Any(e => e.Quem == w.Id && e.Texto == BillsEWhis.WhisOcupado),
				  Ultimos(ocupado));
		outro.Pos = new Vec2(b.Pos.X, b.Pos.Y + 40);
		ComandoDeInteracao(outro, BillsEWhis.VerboTreinarComBills, "");
		AfirmarBw("...mas o BILLS esta livre: o segundo treina com ele ao mesmo tempo (os dois mestres sao independentes)",
				  ReferenceEquals(_bills.Sessao?.Parceiro, outro) && ReferenceEquals(_whis.Sessao?.Parceiro, pl));
		EncerrarASessao(_bills, FimDaSessao.ParceiroParou);

		// ---- o menu de quem esta treinando e a SAIDA ----
		pl.Pos = new Vec2(w.Pos.X, w.Pos.Y + 40);
		_divinoApontado.Clear();
		EscutaDeBills!.Clear();
		BwPassar(0.3);
		AfirmarBw("pra quem esta treinando, o menu apontado e a SAIDA ('Parar o treino')",
				  BwUltimoApontado(pl.Id) is { } ap && ap.Corpo == w.Id && ap.Tipo == BillsEWhis.TipoEmTreino
				  && Interacoes.De(BillsEWhis.TipoEmTreino).Select(a => a.Verbo).SequenceEqual([BillsEWhis.VerboParar]), $"{BwUltimoApontado(pl.Id)}");

		// A SAIDA VALE A QUALQUER DISTANCIA (o mestre tambem luta de longe): o aluno a dez tiles dele, ao lado do Bills.
		pl.Pos = new Vec2(b.Pos.X, b.Pos.Y + 10 * ZoneCollision.TileSize);
		_divinoApontado.Clear();
		BwPassar(0.3);
		AfirmarBw("A SAIDA E APONTADA A QUALQUER DISTANCIA: a dez tiles do Whis (fora do alcance da tecla E), quem treina continua com o 'Parar o treino' na mao",
				  BwUltimoApontado(pl.Id) is { } longeDele && longeDele.Corpo == w.Id && longeDele.Tipo == BillsEWhis.TipoEmTreino, $"{BwUltimoApontado(pl.Id)}");
		pl.Pos = new Vec2(b.Pos.X, b.Pos.Y + 40);
		_divinoApontado.Clear();
		BwPassar(0.3);
		AfirmarBw("...e ela ganha do convite do OUTRO: encostado no Bills (parado), quem treina com o Whis ve a saida do treino, e nao o menu do Bills",
				  BwUltimoApontado(pl.Id) is { } aoLadoDoBills && aoLadoDoBills.Corpo == w.Id && aoLadoDoBills.Tipo == BillsEWhis.TipoEmTreino, $"{BwUltimoApontado(pl.Id)}");
		SaidaSoDePertoDeTeste = true;
		try
		{
			_divinoApontado.Clear();
			BwPassar(0.3);
			AfirmarBw("(defeito injetado: a saida so de perto) encostado no Bills, o apontado vira o menu do BILLS -- e quem quer parar a aula nao tem como (foi o que a `--diagbills` fotografou)",
					  BwUltimoApontado(pl.Id) is { } errado && errado.Corpo == b.Id && errado.Tipo == BillsEWhis.TipoBills, $"{BwUltimoApontado(pl.Id)}");
		}
		finally { SaidaSoDePertoDeTeste = false; }
		outro.Pos = new Vec2(w.Pos.X + 20, w.Pos.Y + 40);
		_divinoApontado.Clear();
		BwPassar(0.3);
		AfirmarBw("...e pro SEGUNDO jogador, encostado no Whis que da aula a outro, nao ha menu nenhum dele",
				  ((Func<bool>)(() =>
				  {
					  (int Corpo, string Tipo, string Nome) doSegundo = DivinoAoAlcance(outro);
					  return doSegundo.Corpo != w.Id;
				  }))());
		pl.Pos = new Vec2(w.Pos.X, w.Pos.Y + 40);

		// ---- o terceiro que se mete ----
		EscutaDeFalas.Clear();
		MarcarAgressao(w, outro);
		BwPassar(0.1);
		AfirmarBw("um TERCEIRO acerta o Whis: a aula ACABA sem resultado, e ele volta ao posto parado, inteiro e intocavel",
				  _whis.Sessao == null && _whis.Modo == ModoDivino.Parado && w.Cerebro == null && w.Combate.Intocavel
				  && (w.Pos - _whis.Posto).Length < 1 && w.Ficha.HP >= 99.9 && EscutaDeFalas.Any(e => e.Quem == w.Id && e.Texto == BillsEWhis.WhisIntrometido));
		AfirmarBw("...o golpe letal de quem treinava VOLTOU como estava, e a passiva do Whis desligou", pl.Combate.Letal && !w.UltraInstinct.Ligada);
		static bool NoRepousoDoWhis(ServerPlayer x) => Math.Abs(x.Ficha.BP - 100e12) < 1;
		AfirmarBw("23W5. ...e o poder do Whis voltou ao de REPOUSO dele -- os cem trilhoes (dono, 2026-10-23) --, e nao ficou com o triplo de ninguem",
				  NoRepousoDoWhis(w), $"{w.Ficha.BP:N0}");

		// ---- o Instinto do Whis que APARECE seria o efeito visual que um Anjo nao tem ----
		BillsEWhis.InstintoComFormaDeTeste = true;
		try
		{
			EscutaDeAnuncios.Clear();
			Reverter(w, "");
			VestirAFormaDoWhis(w);
			AfirmarBw($"(defeito injetado: o Instinto do Whis aparece) a volta dele a `{BillsEWhis.FormaDoWhis}` sai no anuncio de forma, e a sincronia de quem chega a conta -- a afirmacao do 'nenhum efeito visual' reprova",
					  EscutaDeAnuncios.Any(e => e.Quem == w.Id && e.Para == BillsEWhis.FormaDoWhis) && PacotesDeEstado(w).Count > 0,
					  $"forma '{w.Forma.Atual}', {EscutaDeAnuncios.Count} anuncio(s)");
		}
		finally
		{
			BillsEWhis.InstintoComFormaDeTeste = false;
			if (_whis.Sessao != null) EncerrarASessao(_whis, FimDaSessao.ParceiroParou);
		}
		AfirmarBw("(sem o defeito) fora da aula ele CONTINUA no Instinto Perfeito -- e calado",
				  w.Forma.Atual == BillsEWhis.FormaDoWhis && PacotesDeEstado(w).Count == 0, $"forma '{w.Forma.Atual}'");

		// (2026-10-23) O CONTRA-EXEMPLO DA REGUA 23W5: o Whis que volta ao trilhao do Bills (o jogo de antes), pela linha do fim de
		// toda luta da casa (`EncerrarASessao` -> `PoderDeRepouso`).
		BillsEWhis.WhisNoTrilhaoDeTeste = true;
		try
		{
			ComandoDeInteracao(pl, BillsEWhis.VerboTreinarComWhis, "");
			bool abriu = _whis.Sessao != null;
			BwPassar(0.3);
			if (_whis.Sessao != null) EncerrarASessao(_whis, FimDaSessao.ParceiroParou);
			AfirmarBw("(defeito injetado: o Whis volta a repousar no trilhao do Bills, como antes) acabada a aula ele fica com 1 trilhao -- a regua 23W5 REPROVA",
					  abriu && !NoRepousoDoWhis(w) && Math.Abs(w.Ficha.BP - 1e12) < 1, $"aula aberta {abriu}, BP {w.Ficha.BP:N0}");
		}
		finally
		{
			BillsEWhis.WhisNoTrilhaoDeTeste = false;
			if (_whis.Sessao != null) EncerrarASessao(_whis, FimDaSessao.ParceiroParou);
			CravarOPoder(w, BillsEWhis.PoderDoWhis);   // (o repouso de verdade, pro resto da bancada)
		}

		// ---- os outros fins: o aluno cai, o aluno para, o aluno foge, o tempo acaba ----
		pl.Combate.Letal = false;
		ComandoDeInteracao(pl, BillsEWhis.VerboTreinarComWhis, "");
		pl.Combate.Nocautear(60);
		EscutaDeFalas.Clear();
		BwPassar(0.1);
		AfirmarBw("o aluno CAI: a aula acaba, o Whis comenta, e o aluno e posto de pe (ninguem fica no chao sob esta gravidade)",
				  _whis.Sessao == null && !pl.Ficha.KO && EscutaDeFalas.Any(e => e.Quem == w.Id && e.Texto == BillsEWhis.WhisDerrubouOAluno));
		AfirmarBw("...e sai com FOLEGO: por uns segundos ninguem o atinge (a rajada que o mestre ja tinha lancado nao o derruba de novo, fora do treino)",
				  pl.Combate.Intocavel && pl.Combate.Carencia >= BillsEWhis.SegundosDeFolegoAoFim - 0.01, $"carencia {pl.Combate.Carencia:0.0} s");
		pl.Combate.Carencia = 0;
		BillsEWhis.FimSemFolegoDeTeste = true;
		try
		{
			ComandoDeInteracao(pl, BillsEWhis.VerboTreinarComWhis, "");
			pl.Combate.Nocautear(60);
			BwPassar(0.1);
			AfirmarBw("(defeito injetado: sem folego ao fim) o aluno e posto de pe SEM protecao nenhuma -- o golpe que vinha atras o pegaria",
					  _whis.Sessao == null && !pl.Ficha.KO && !pl.Combate.Intocavel);
		}
		finally { BillsEWhis.FimSemFolegoDeTeste = false; }

		ComandoDeInteracao(pl, BillsEWhis.VerboTreinarComWhis, "");
		ComandoDeInteracao(pl, BillsEWhis.VerboParar, "");
		AfirmarBw("o aluno PARA pelo menu: a aula acaba na hora", _whis.Sessao == null && _whis.Modo == ModoDivino.Parado);

		ComandoDeInteracao(pl, BillsEWhis.VerboTreinarComWhis, "");
		pl.Pos = new Vec2(_whis.Posto.X + 60 * ZoneCollision.TileSize, _whis.Posto.Y);
		BwPassar(0.1);
		AfirmarBw("O PLANETA INTEIRO E A AREA DA LUTA (o dono, 2026-10-24): o aluno a SESSENTA tiles do posto do Whis continua na aula -- os quarenta de antes a encerravam no primeiro arremesso longo",
				  _whis.Sessao != null);
		BillsEWhis.AulaComCercaDeTeste = true;
		try
		{
			BwPassar(0.1);
			AfirmarBw("(defeito injetado: a cerca dos quarenta tiles, o jogo de antes) a mesma aula ACABA ('ParceiroSaiu') -- a regua do planeta inteiro reprova",
					  _whis.Sessao == null);
		}
		finally
		{
			BillsEWhis.AulaComCercaDeTeste = false;
			if (_whis.Sessao != null) EncerrarASessao(_whis, FimDaSessao.ParceiroParou);
		}
		pl.Pos = new Vec2(w.Pos.X, w.Pos.Y + 40);

		ComandoDeInteracao(pl, BillsEWhis.VerboTreinarComWhis, "");
		BwPassar(1);
		bool aindaAntes = _whis.Sessao != null;
		_relogioDivino += BillsEWhis.SegundosDeTreino;
		BwPassar(0.1);
		AfirmarBw("o TEMPO acaba (cinco minutos): a aula termina sozinha, pra a vez passar", aindaAntes && _whis.Sessao == null);

		w.Combate.Curar();
		ComandoDeInteracao(pl, BillsEWhis.VerboTreinarComWhis, "");
		BwPassar(0.1);
		EscutaDeFalas.Clear();
		w.Combate.Nocautear(30);
		BwPassar(0.1);
		// (2026-10-31, o pedido 205) ERA "o WHIS cai (quase impossivel, mas a regra existe)": a regra mudou -- o dono, *"ele so serve de treino
		// e n da pra derrotar"*. O nocaute nao o derruba, e a aula continua; quem a encerra e o aluno.
		AfirmarBw("(o pedido 205) **O WHIS NAO CAI**: o nocaute nao o derruba, e a aula continua -- ele so serve de treino, nao se derrota",
				  _whis.Sessao != null && !w.Ficha.KO && !EscutaDeFalas.Any(e => e.Quem == w.Id && e.Texto == BillsEWhis.WhisFoiDerrubado),
				  $"aula de pe={_whis.Sessao != null}, KO={w.Ficha.KO}");
		ComandoDeInteracao(pl, BillsEWhis.VerboParar, "");   // quem encerra e o aluno
		BwPassar(0.1);
	}

	// =====================================================================
	// 8) A MAESTRIA -- treinar com o mestre certo acelera a disciplina certa
	// =====================================================================
	private void BwAMaestria(ServerPlayer pl, ZoneKey zona)
	{
		GD.Print("[bills] ---- 8) a maestria: o treino acelera a disciplina de quem ja a tem");
		if (_bills.Corpo is not { } b || _whis.Corpo is not { } w) { AfirmarBw("(montagem) os dois estao em casa", false); return; }

		// QUANTO A MAESTRIA REAL SOBE EM DEZ SEGUNDOS DE LUTA com a passiva ligada -- pelo tique de producao das disciplinas.
		double Ganho(TipoDeDisciplina tipo)
		{
			EstadoDeDisciplina est = EstadoDe(pl, tipo), outra = EstadoDe(pl, Disciplinas.Oposta(tipo));
			outra.Aprendida = outra.Ligada = false;
			est.Aprendida = est.Ligada = true;
			est.Real = est.Atual = 10;
			pl.Disciplina = tipo;
			for (int i = 0; i < 300; i++) { pl.Combate.EntrarEmCombate(); TickDasDisciplinas(pl, Protocol.TickSeconds); }
			return est.Real - 10;
		}

		double semTreino = Ganho(TipoDeDisciplina.UltraInstinct);
		AfirmarBw("FORA do treino, dez segundos de luta com o Instinto ligado rendem o de sempre (a taxa da escada -- 3 h pra dominar, 2026-10-25)",
				  Math.Abs(semTreino - Disciplinas.UltraInstinct.RealPorSegundo * 10) < 0.01, $"+{semTreino:0.000}");

		pl.Pos = new Vec2(w.Pos.X, w.Pos.Y + 40);
		ComandoDeInteracao(pl, BillsEWhis.VerboTreinarComWhis, "");
		double comWhis = Ganho(TipoDeDisciplina.UltraInstinct);
		AfirmarBw("TREINANDO COM O WHIS, o mesmo tempo rende o TRIPLO de maestria do Ultra Instinto",
				  _whis.Sessao != null && Math.Abs(comWhis / semTreino - BillsEWhis.AceleracaoDaMaestria) < 0.02, $"+{comWhis:0.000} = {comWhis / semTreino:0.00}x");
		double destruicaoComWhis = Ganho(TipoDeDisciplina.PoderDaDestruicao);
		AfirmarBw("...mas a do Poder da Destruicao NAO acelera com o Whis (cada mestre apura a disciplina dele)",
				  Math.Abs(destruicaoComWhis / semTreino - 1) < 0.02, $"{destruicaoComWhis / semTreino:0.00}x");

		BillsEWhis.TreinoNaoAceleraDeTeste = true;
		try
		{
			double semAceleracao = Ganho(TipoDeDisciplina.UltraInstinct);
			AfirmarBw("(defeito injetado: o treino nao acelera) com o Whis rende o MESMO que sozinho -- e a afirmacao do triplo reprova",
					  Math.Abs(semAceleracao / semTreino - 1) < 0.02, $"{semAceleracao / semTreino:0.00}x");
		}
		finally { BillsEWhis.TreinoNaoAceleraDeTeste = false; }

		AfirmarBw("a primeira fala do Whis pra quem JA TEM o Instinto e a que avisa que ele cresce mais depressa ali",
				  ((Func<bool>)(() =>
				  {
					  EncerrarASessao(_whis, FimDaSessao.ParceiroParou);
					  pl.UltraInstinct.Aprendida = true;
					  pl.PoderDaDestruicao.Aprendida = false;
					  EscutaDeFalas!.Clear();
					  ComandoDeInteracao(pl, BillsEWhis.VerboTreinarComWhis, "");
					  return EscutaDeFalas.Any(e => e.Quem == w.Id && e.Texto == BillsEWhis.WhisComecaComInstinto);
				  }))());
		EncerrarASessao(_whis, FimDaSessao.ParceiroParou);

		pl.Pos = new Vec2(b.Pos.X, b.Pos.Y + 40);
		ComandoDeInteracao(pl, BillsEWhis.VerboTreinarComBills, "");
		double comBills = Ganho(TipoDeDisciplina.PoderDaDestruicao);
		double instintoComBills = Ganho(TipoDeDisciplina.UltraInstinct);
		AfirmarBw("TREINANDO COM O BILLS, e a maestria do Poder da Destruicao (o Ultra Ego) que rende o triplo -- e a do Instinto, nao",
				  _bills.Sessao != null && Math.Abs(comBills / semTreino - BillsEWhis.AceleracaoDaMaestria) < 0.02 && Math.Abs(instintoComBills / semTreino - 1) < 0.02,
				  $"destruicao {comBills / semTreino:0.00}x, instinto {instintoComBills / semTreino:0.00}x");
		EncerrarASessao(_bills, FimDaSessao.ParceiroParou);

		pl.UltraInstinct.Aprendida = pl.UltraInstinct.Ligada = false;
		pl.PoderDaDestruicao.Aprendida = pl.PoderDaDestruicao.Ligada = false;
		pl.Disciplina = null;
		AplicarDisciplina(pl);
	}

	// =====================================================================
	// 9) O TREINO COM O BILLS -- "e a mesma coisa do whis", com a escola dele
	// =====================================================================
	private void BwOTreinoComOBills(ServerPlayer pl, ZoneKey zona)
	{
		GD.Print("[bills] ---- 9) o treino com o Bills");
		if (_bills.Corpo is not { } b) { AfirmarBw("(montagem) o Bills esta em casa", false); return; }

		pl.Pos = new Vec2(b.Pos.X, b.Pos.Y + 40);
		EscutaDeFalas!.Clear();
		EscutaDeAnuncios = [];
		ComandoDeInteracao(pl, BillsEWhis.VerboTreinarComBills, "");
		BwPassar(0.3);
		// (2026-10-25) o base igual ao do aluno e o teto no trilhao (2026-10-24) sairam: o poder dele e o dobro do EXPRESSO, ate os 100 tri --
		// as reguas estao logo abaixo, depois da Fury
		AfirmarBw("o pedido de perto ABRE o treino com o Bills (o aluno tem o ki divino desperto)", _bills.Sessao is { Desafio: false });
		AfirmarBw("...com o Poder da Destruicao dele ligado a 100%: a reducao de dano da aura esta no corpo",
				  b.PoderDaDestruicao is { Aprendida: true, Ligada: true, Real: 100, Atual: 100 }
				  && Math.Abs(b.Combate.ReducaoDeDano - Disciplinas.ReducaoDeDano(100)) < 1e-9, $"reducao {b.Combate.ReducaoDeDano:0.0}%");
		AfirmarBw("...NA FURY (o dono, 2026-10-25: 'o bills vai usar fury'), com o visual (a forma e o anuncio dela -- sem o kit do Deus), e ele fala ao comecar",
				  b.Forma.Atual == BillsEWhis.IdDaFury && !b.FormaSemVisual
				  && EscutaDeAnuncios.Any(e => e.Quem == b.Id && e.Para == BillsEWhis.IdDaFury)
				  && EscutaDeFalas.Any(e => e.Quem == b.Id && e.Texto == BillsEWhis.BillsComecaOTreino), $"forma '{b.Forma.Atual}'");
		AfirmarBw("**O BILLS DE TREINO TEM O DOBRO DO PODER EXPRESSO DE QUEM TREINA** (o dono, 2026-10-25): a Fury vale, e o numero da luta e o pedido",
				  Math.Abs(b.Ficha.expressedBP / Math.Max(pl.Ficha.expressedBP, 1) - 2) <= 0.03,
				  $"Bills {b.Ficha.expressedBP:N0}, aluno {pl.Ficha.expressedBP:N0} ({b.Ficha.expressedBP / Math.Max(pl.Ficha.expressedBP, 1):0.000}x)");
		double baseAntesDoTeto = pl.Ficha.BP;
		pl.Ficha.BP = 80e12;
		pl.Ficha.Statify();
		pl.Ficha.PowerLevel();
		BwPassar(0.3);
		AfirmarBw("...ATE OS 100 TRI DELE: com quem treina a ~80 tri de expresso, o Bills fica nos 100 tri (e nao nos 160)",
				  BwPerto(b.Ficha.expressedBP, BillsEWhis.TetoDoBillsNoTreino, 0.03) && pl.Ficha.expressedBP > 55e12,
				  $"Bills {b.Ficha.expressedBP:N0}, aluno {pl.Ficha.expressedBP:N0}");
		pl.Ficha.BP = baseAntesDoTeto;
		pl.Ficha.Statify();
		pl.Ficha.PowerLevel();
		BwPassar(0.3);

		for (int i = 0; i < 30 * 60; i++) { b.Combate.EntrarEmCombate(); TickDasDisciplinas(b, Protocol.TickSeconds); TickDeBills(Protocol.TickSeconds); _bills.Sessao!.Acaba += 1; }
		AfirmarBw("um minuto de luta: a energia da aura dele nao caiu", b.PoderDaDestruicao.Atual == 100 && _bills.Sessao != null);

		EncerrarASessao(_bills, FimDaSessao.ParceiroParou);
		AfirmarBw("no fim ele volta a ser objeto: parado, intocavel, com o poder de repouso, a aura desligada e fora do Ultra Ego",
				  _bills.Modo == ModoDivino.Parado && b.Combate.Intocavel && Math.Abs(b.Ficha.BP - BillsEWhis.PoderTotal) < 1 && !b.PoderDaDestruicao.Ligada
				  && b.Forma.Atual == Catalogo.IdDoPiso(Perfil(b)), $"forma '{b.Forma.Atual}'");
	}

	// =====================================================================
	// 9c) O TREINO DE 2026-10-24 -- a defensiva do Whis, o ganho, o Ki, o ensino e o planeta (o dono)
	// =====================================================================
	private void BwOTreinoDeHoje(ServerPlayer pl, ZoneKey zona)
	{
		GD.Print("[bills] ---- 9c) o treino de 2026-10-24: a defensiva do Whis, o ganho, o Ki dos dois, o ensino dos principios e o planeta");
		if (_bills.Corpo is not { } b || _whis.Corpo is not { } w) { AfirmarBw("(montagem) os dois estao em casa", false); return; }
		if (_whis.Sessao != null) EncerrarASessao(_whis, FimDaSessao.ParceiroParou);
		if (_bills.Sessao != null) EncerrarASessao(_bills, FimDaSessao.ParceiroParou);
		const double dt = 1.0 / 30;
		const float T = ZoneCollision.TileSize;
		void PertoDo(ServerPlayer mestre) => pl.Pos = new Vec2(mestre.Pos.X, mestre.Pos.Y + 40);

		// ---- A DEFENSIVA, no cerebro (percepcao sintetica): orbita, golpe raro, nenhum tiro ----
		var tiros = new Arsenal([Resolvido(KitDoDeusNaIa.Furia, pl.Ficha), Resolvido(KitDoDeusNaIa.Esfera, pl.Ficha)]);
		Cerebro Mente(bool defensivo) => new()
		{
			Inteligencia = 0.9, Defensivo = defensivo, SemTiro = defensivo, PausaDoDefensivo = BillsEWhis.SegundosEntreGolpesDoWhis,
			ChanceDePesado = BillsEWhis.ChanceDePesadoDoWhis,
			Poderes = new Capacidades { KitDoDeus = true, DeLonge = tiros, TemComQueAparar = true },
		};
		// O ALVO A QUATRO TILES, dentro da janela do Fury: e la que o cerebro comum ATIRA (medido no console com o mesmo Core: 50 tiros
		// por minuto, e menos de 5% do tempo orbitando), e o defensivo orbita (82%) sem tiro nenhum. A dois tiles o comum ficava no plano
		// de atirar sem tiro que coubesse -- e a primeira montagem desta regua (a pressao) nao o separava do defensivo.
		(double Pressionando, double Circulando, int Tiros) UmMinuto(Cerebro c)
		{
			var rng = new Random(24);
			var p = new Percepcao
			{
				DoAlvo = new Vec2(4 * T, 0), TemAlvo = true, IdDoAlvo = 77, VidaFrac = 1, KiFrac = 1, Ki = 1e9, FolegoFrac = 1,
				MeuPoder = 100, PoderDoAlvo = 50, VidaDoAlvo = 1, LinhaLivre = true,
			};
			double pressionando = 0, circulando = 0;
			int nTiros = 0;
			for (double t = 0; t < 60; t += dt)
			{
				Comando cm = c.Pensar(p, dt, rng);
				if (c.Atual == Plano.Pressionar) pressionando += dt;
				if (c.Atual == Plano.Circular) circulando += dt;
				if (cm.Habilidade is { Length: > 0 }) nTiros++;
			}
			return (pressionando / 60, circulando / 60, nTiros);
		}
		static bool Defensiva((double Pressionando, double Circulando, int Tiros) m) =>
			m.Circulando >= 0.6 && m.Pressionando > 0 && m.Pressionando <= 0.30 && m.Tiros == 0;
		var defensiva = UmMinuto(Mente(true));
		AfirmarBw("**A DEFENSIVA DO WHIS** (o dono: 'ataca raramente e nao usa ataques de ki'): um minuto com o alvo a quatro tiles -- ele orbita a maior parte do tempo, pressiona so nas janelas raras do golpe, e nao atira nada",
				  Defensiva(defensiva),
				  $"circulando {defensiva.Circulando:P0}, pressionando {defensiva.Pressionando:P0} do tempo, {defensiva.Tiros} tiro(s)");
		var comum = UmMinuto(Mente(false));
		AfirmarBw("(o contraste) o MESMO cerebro sem a defensiva atira e quase nao orbita -- a regua da defensiva reprovaria",
				  !Defensiva(comum) && comum.Tiros > 0 && comum.Circulando < 0.3,
				  $"circulando {comum.Circulando:P0}, pressionando {comum.Pressionando:P0}, {comum.Tiros} tiro(s)");

		// ---- ...e o servidor liga ESSA mente no Whis de verdade ----
		PertoDo(w);
		ComandoDeInteracao(pl, BillsEWhis.VerboTreinarComWhis, "");
		BwPassar(0.2);
		AfirmarBw("a mente do Whis no treino e a DEFENSIVA, sem tiro, com o golpe pesado (a chance do dono) e a pausa do golpe raro",
				  _whis.Sessao != null && w.Cerebro is { Defensivo: true, SemTiro: true } cw
				  && Math.Abs(cw.ChanceDePesado - BillsEWhis.ChanceDePesadoDoWhis) < 1e-9 && Math.Abs(cw.PausaDoDefensivo - BillsEWhis.SegundosEntreGolpesDoWhis) < 1e-9);

		// ---- O GANHO DO TREINO: cinco vezes, nos dois lados do golpe ----
		AfirmarBw("**O TREINO RENDE MUITO** (o dono: 'igual no anime'): o fator da luta entre o Whis e quem treina e cinco, nos dois lados do golpe -- e contra o Bills parado, que nao da aula nenhuma, e um",
				  FatorDaLuta(pl, w) == BillsEWhis.GanhoDoTreino && FatorDaLuta(w, pl) == BillsEWhis.GanhoDoTreino && FatorDaLuta(pl, b) == 1,
				  $"{FatorDaLuta(pl, w)} / {FatorDaLuta(w, pl)} / {FatorDaLuta(pl, b)}");
		BillsEWhis.TreinoRendeOComumDeTeste = true;
		try { AfirmarBw("(defeito injetado: o treino rende o comum) o fator volta a um -- a regua do ganho reprova", FatorDaLuta(pl, w) == 1); }
		finally { BillsEWhis.TreinoRendeOComumDeTeste = false; }

		// ---- O KI DOS DOIS NAO ACABA ----
		AfirmarBw("**O KI DO WHIS E DO BILLS NAO ACABA** (o dono): os dois corpos tem o cadeado de chefe, e o tanque deles e sempre cheio",
				  w.Ficha.KiDeChefe && b.Ficha.KiDeChefe && Jandirus.Core.Stats.Nutricao.KiSempreCheio(w.Ficha) && Jandirus.Core.Stats.Nutricao.KiSempreCheio(b.Ficha));
		BillsEWhis.KiDivinoFinitoDeTeste = true;
		try
		{
			BwPassar(0.1);
			AfirmarBw("(defeito injetado: o Ki dos dois acaba, o jogo de antes) o Whis da aula fica sem o cadeado -- a regua do Ki reprova",
					  !w.Ficha.KiDeChefe && !Jandirus.Core.Stats.Nutricao.KiSempreCheio(w.Ficha));
		}
		finally { BillsEWhis.KiDivinoFinitoDeTeste = false; BwPassar(0.1); }
		EncerrarASessao(_whis, FimDaSessao.ParceiroParou);

		BillsEWhis.WhisAgressivoDeTeste = true;
		try
		{
			// (de perto de novo: o fim da aula devolve o Whis ao posto)
			PertoDo(w);
			ComandoDeInteracao(pl, BillsEWhis.VerboTreinarComWhis, "");
			BwPassar(0.2);
			AfirmarBw("(defeito injetado: o Whis com a mente de qualquer chefe) ele acorda sem a defensiva -- a regua da mente reprova",
					  _whis.Sessao != null && w.Cerebro is { Defensivo: false },
					  $"aula {(_whis.Sessao != null ? "comecou" : "NAO comecou")}; cerebro {(w.Cerebro == null ? "nenhum" : $"defensivo {w.Cerebro.Defensivo}")}");
		}
		finally
		{
			BillsEWhis.WhisAgressivoDeTeste = false;
			if (_whis.Sessao != null) EncerrarASessao(_whis, FimDaSessao.ParceiroParou);
		}

		// ---- O ENSINO DOS PRINCIPIOS ----
		bool uiAntes = pl.UltraInstinct.Aprendida, ueAntes = pl.PoderDaDestruicao.Aprendida;
		TipoDeDisciplina? discAntes = pl.Disciplina;
		GodKiState? godAntes = pl.Ficha.godki;
		try
		{
			pl.UltraInstinct.Aprendida = pl.UltraInstinct.Ligada = false;
			pl.PoderDaDestruicao.Aprendida = pl.PoderDaDestruicao.Ligada = false;
			pl.Disciplina = null;
			AplicarDisciplina(pl);
			pl.Ficha.godki = new GodKiState { awakened = true, mastery = 100 };   // o `PodeAprender` pede o ki divino desperto
			pl.Ficha.aulaComWhis = pl.Ficha.aulaComBills = 0;

			// uma aula de `segundos` de luta com o mestre, terminada por `fim`; devolve o que o aluno ouviu
			List<string> Aula(CorpoDivino c, double segundos, FimDaSessao fim = FimDaSessao.Tempo)
			{
				PertoDo(c.Corpo!);
				ComandoDeInteracao(pl, c == _whis ? BillsEWhis.VerboTreinarComWhis : BillsEWhis.VerboTreinarComBills, "");
				if (c.Sessao is not { } s) return ["(a aula nem abriu)"];
				s.AulaComecouEm = _relogioDivino - segundos;
				return Ouvir(() => EncerrarASessao(c, fim));
			}

			EscutaDeFalas!.Clear();
			double quaseMeiaHora = BillsEWhis.SegundosPraComecarAEnsinar - BillsEWhis.SegundosDeTreino / 2;
			List<string> duasEMeia = Aula(_whis, quaseMeiaHora);
			AfirmarBw("vinte e sete minutos e meio de luta com o Whis: o tempo vai pra ficha do aluno, e ele ainda nao ensina",
					  Math.Abs(pl.Ficha.aulaComWhis - quaseMeiaHora) < 1 && !Disse(duasEMeia, "começou a te ensinar")
					  && !EscutaDeFalas.Any(e => e.Texto == BillsEWhis.WhisComecaAEnsinar), $"{pl.Ficha.aulaComWhis:0} s");
			List<string> terceira = Aula(_whis, BillsEWhis.SegundosDeTreino);
			AfirmarBw("**PASSADA MEIA HORA DE TREINO O WHIS COMECA A ENSINAR** os principios do Ultra Instinto (o dono): a fala dele e o aviso ao aluno -- e a tecnica ainda nao e dele",
					  Disse(terceira, "começou a te ensinar") && EscutaDeFalas.Any(e => e.Quem == w.Id && e.Texto == BillsEWhis.WhisComecaAEnsinar)
					  && !pl.UltraInstinct.Aprendida, Ultimos(terceira));
			Aula(_whis, BillsEWhis.SegundosPraLiberar - pl.Ficha.aulaComWhis - 60);
			AfirmarBw("...e UM MINUTO ANTES DA HORA a tecnica ainda nao e dele (o dono, 2026-10-25: 'pelomenos 1h de treino com whis pra aprender UI')",
					  !pl.UltraInstinct.Aprendida, $"{pl.Ficha.aulaComWhis:0} s");
			List<string> sexta = Aula(_whis, 60);
			AfirmarBw("**COM UMA HORA DE TREINO A TECNICA E DELE**: o Ultra Instinto aprendido (pela porta do `PodeAprender`), com a fala do Whis e o aviso",
					  pl.UltraInstinct.Aprendida && pl.Disciplina == TipoDeDisciplina.UltraInstinct && Disse(sexta, "aprendeu o Ultra Instinto")
					  && EscutaDeFalas.Any(e => e.Quem == w.Id && e.Texto == BillsEWhis.WhisLiberou), Ultimos(sexta));

			pl.Ficha.aulaComBills = BillsEWhis.SegundosPraLiberar - 10;
			List<string> doBills = Aula(_bills, BillsEWhis.SegundosDeTreino);
			AfirmarBw("OS CAMINHOS SE EXCLUEM: quem ja trilha o Instinto chega ao tempo do Bills e o Ultra Ego NAO vem -- e ouve por que",
					  !pl.PoderDaDestruicao.Aprendida && Disse(doBills, "os dois caminhos se excluem"), Ultimos(doBills));

			double antesDoNocaute = pl.Ficha.aulaComBills;
			Aula(_bills, 0, FimDaSessao.MestreCaiu);
			AfirmarBw("**DERRUBAR O MESTRE NAO ENSINA** (o dono, 2026-10-25: o ensino e o tempo total de treino, e nao aprender vencendo): a aula de zero segundo terminada com o Bills no chao nao soma nada",
					  Math.Abs(pl.Ficha.aulaComBills - antesDoNocaute) < 1, $"+{pl.Ficha.aulaComBills - antesDoNocaute:0} s");

			pl.UltraInstinct.Aprendida = pl.UltraInstinct.Ligada = false;
			pl.Disciplina = null;
			AplicarDisciplina(pl);
			pl.Ficha.aulaComWhis = 0;
			BillsEWhis.TreinoNaoEnsinaDeTeste = true;
			try
			{
				Aula(_whis, BillsEWhis.SegundosPraLiberar + BillsEWhis.SegundosDeTreino);
				AfirmarBw("(defeito injetado: o tempo de aula nao ensina) uma hora e cinco minutos e nada: nem o tempo na ficha, nem a tecnica -- a regua da hora reprova",
						  !pl.UltraInstinct.Aprendida && pl.Ficha.aulaComWhis == 0);
			}
			finally { BillsEWhis.TreinoNaoEnsinaDeTeste = false; }
		}
		finally
		{
			if (_whis.Sessao != null) EncerrarASessao(_whis, FimDaSessao.ParceiroParou);
			if (_bills.Sessao != null) EncerrarASessao(_bills, FimDaSessao.ParceiroParou);
			pl.UltraInstinct.Aprendida = uiAntes;
			pl.PoderDaDestruicao.Aprendida = ueAntes;
			pl.UltraInstinct.Ligada = pl.PoderDaDestruicao.Ligada = false;
			pl.Disciplina = discAntes;
			AplicarDisciplina(pl);
			pl.Ficha.godki = godAntes;
			pl.Ficha.aulaComWhis = pl.Ficha.aulaComBills = 0;
		}

		// ---- a volta do Whis ao Instinto, depois de um nocaute que o tirou da forma, tambem sai calada ----
		EscutaDeAnuncios = [];
		Reverter(w, "");
		VestirAFormaDoWhis(w);
		AfirmarBw("A VOLTA DO WHIS AO INSTINTO (depois de um nocaute que o tirou da forma) tambem sai calada: nenhum anuncio de forma dele -- e ele esta de novo na forma",
				  !EscutaDeAnuncios.Any(e => e.Quem == w.Id) && w.Forma.Atual == BillsEWhis.FormaDoWhis,
				  $"{EscutaDeAnuncios.Count(e => e.Quem == w.Id)} anuncio(s), forma '{w.Forma.Atual}'");

		// ---- O PLANETA: ninguem os leva pra fora ----
		ZoneKey casa = w.Zone;
		Vec2 posto = w.Pos;
		MoveToZone(w.Id, TerraDaVisita, PontoDeNascimento(TerraDaVisita));
		AfirmarBw("**O WHIS NAO SAI DO PLANETA** (o dono): a viagem que alguem pedisse por ele e recusada na porta (`MoveToZone`)",
				  w.Zone.Equals(casa) && _players.ContainsKey(w.Id), $"zona {w.Zone.Name}");
		AfirmarBw("...e as portas que levam alguem junto ja sabem: o Whis e o Bills 'nao saem deste planeta'",
				  PorQueNaoSaiDaqui(w).Length > 0 && PorQueNaoSaiDaqui(b).Length > 0, $"'{PorQueNaoSaiDaqui(w)}' / '{PorQueNaoSaiDaqui(b)}'");
		BillsEWhis.DivinoSaiDoPlanetaDeTeste = true;
		try
		{
			MoveToZone(w.Id, TerraDaVisita, PontoDeNascimento(TerraDaVisita));
			AfirmarBw("(defeito injetado: eles saem do planeta, o jogo de antes) a mesma viagem o LEVA -- a regua do planeta reprova",
					  !w.Zone.Equals(casa), $"zona {w.Zone.Name}");
		}
		finally
		{
			BillsEWhis.DivinoSaiDoPlanetaDeTeste = false;
			if (!w.Zone.Equals(casa)) MoveToZone(w.Id, casa, posto);
			w.Pos = posto;
			VoltarAoPosto(_whis);
		}
		AfirmarBw("(e a volta) o Whis esta de novo em casa, no posto", w.Zone.Equals(casa) && (w.Pos - _whis.Posto).Length < 1);
	}

	// =====================================================================
	// 9b) EM CASA -- o treino sem kit, o desafio com o kit inteiro e a Fury, e o Whis assistindo as lutas do Bills
	// =====================================================================
	private void BwOKitEmCasa(ServerPlayer pl, ZoneKey zona, List<ServerPlayer> forjados)
	{
		GD.Print("[bills] ---- 9b) em casa: o treino continua sem kit, o desafio e com o kit INTEIRO e a Fury, e o Whis assiste as lutas do Bills");
		if (_bills.Corpo is not { } b || _whis.Corpo is not { } w) { AfirmarBw("(montagem) os dois estao em casa", false); return; }
		const float T = ZoneCollision.TileSize;
		var cena = new List<ServerPlayer>();
		List<string> avisos = [];
		List<string>? avisosDeAntes = EscutaDeAvisos;
		float Tiles(Vec2 x, Vec2 y) => (x - y).Length / T;
		ServerPlayer Desafiante(string nome)
		{
			ServerPlayer c = BwForjar(nome, "Human", zona, new Vec2(b.Pos.X, b.Pos.Y + 40), 5e15, forjados);
			c.Ficha.GravMastered = 500;
			c.Ficha.godki = new GodKiState { awakened = true, mastery = 100 };
			cena.Add(c);
			return c;
		}
		void Enfraquecer(ServerPlayer c)
		{
			c.Ficha.BP = 5e9;
			c.Ficha.Statify();
			c.Ficha.PowerLevel();
		}
		void DePe(ServerPlayer c) { if (c.Ficha.HP < 70 && !c.Ficha.KO && !c.Ficha.dead) c.Combate.Curar(); }

		try
		{
			EscutaDeAvisos = avisos;
			// (a secao de cima acabou uma aula do Bills neste mesmo instante: o Whis ainda esta voltando do mirante)
			for (int i = 0; i < 30 * 16 && (_whisAssiste || w.Moving || (w.Pos - _whis.Posto).Length >= 1); i++) TickDeBills(Protocol.TickSeconds);
			AfirmarBw("(montagem) parados em casa: os dois nos postos, sem luta, e o Whis nao esta assistindo nada",
					  _bills.Modo == ModoDivino.Parado && _whis.Modo == ModoDivino.Parado && (b.Pos - _bills.Posto).Length < 1 && (w.Pos - _whis.Posto).Length < 1 && !_whisAssiste);

			// ---------------------------------------------------------------- 1) o treino com o Bills: nada mudou
			pl.Pos = new Vec2(b.Pos.X, b.Pos.Y + 40);
			EscutaDeFalas!.Clear();
			ComandoDeInteracao(pl, BillsEWhis.VerboTreinarComBills, "");
			BwPassar(0.3);
			AfirmarBw("O TREINO COM O BILLS: sem kit (o corpo nao e o Deus, o cerebro nao sabe de kit, o arsenal so tem o que ele sabe de livro) -- e NA FURY pela forma, sem o verbo dela (2026-10-25)",
					  _bills.Sessao is { Desafio: false } && !EhDeusDaDestruicao(b) && !LerCapacidades(b).KitDoDeus && !BwArsenal(b).Contains(KitDoDeus.VerbFuria)
					  && !BwArsenal(b).Contains(KitDoDeus.VerbEsfera) && b.Forma.Atual == BillsEWhis.IdDaFury, BwArsenal(b));

			bool tocavel = false;
			for (int i = 0; i < 30 * 10; i++) { TickDeBills(Protocol.TickSeconds); tocavel |= !w.Combate.Intocavel; }
			AfirmarBw("O WHIS ASSISTE AO TREINO DO BILLS DE LONGE: fora do posto, a pelo menos seis tiles do Bills e de quem treina, intocavel o tempo todo -- e ja comentou comida",
					  _whisAssiste && _whis.Modo == ModoDivino.Parado && !tocavel && Tiles(w.Pos, b.Pos) >= BillsEWhis.TilesPertoDemais && Tiles(w.Pos, pl.Pos) >= BillsEWhis.TilesPertoDemais
					  && EscutaDeFalas.Any(e => e.Quem == w.Id && BillsEWhis.PalpitesDeComida.Contains(e.Texto)),
					  $"a {Tiles(w.Pos, b.Pos):0.0} tiles do Bills, {Tiles(w.Pos, _whis.Posto):0.0} do posto");

			TorsoEm(pl, 0.10);
			pl.Combate.Nocautear(30);
			BwPassar(0.1);
			AfirmarBw("...e NINGUEM MORRE NO TREINO: quem cai com o torso em 10% (o ponto do Hakai) so perde a aula -- vivo, de pe, inteiro e sem marca nenhuma",
					  _bills.Sessao == null && !pl.Ficha.dead && !pl.Ficha.KO && pl.Ficha.HP >= 99 && !pl.Ficha.hakai_mark, $"HP {pl.Ficha.HP:0.0}");
			bool voltou = false;
			for (int i = 0; i < 30 * 14 && !voltou; i++) { TickDeBills(Protocol.TickSeconds); voltou = !w.Moving && (w.Pos - _whis.Posto).Length < 1; }
			AfirmarBw("...acabada a aula o Whis VOLTA pro lado do Bills: no posto dele, sem assistir a mais nada",
					  voltou && !_whisAssiste && _whis.Modo == ModoDivino.Parado && w.Combate.Intocavel, $"a {(w.Pos - _whis.Posto).Length:0.0} px do posto");

			BillsEWhis.KitNoTreinoDeTeste = true;
			try
			{
				ComandoDeInteracao(pl, BillsEWhis.VerboTreinarComBills, "");
				BwPassar(0.1);
				AfirmarBw("(defeito injetado: o treino tambem arma o kit) o corpo dele passa a responder como o Deus no meio de uma aula -- a afirmacao do \"treino nao mudou\" reprova",
						  _bills.Sessao != null && EhDeusDaDestruicao(b));
				EncerrarASessao(_bills, FimDaSessao.ParceiroParou);
			}
			finally { BillsEWhis.KitNoTreinoDeTeste = false; }
			AfirmarBw("(sem o defeito, e com a aula encerrada) ele nao carrega kit nenhum", !EhDeusDaDestruicao(b) && _bills.Modo == ModoDivino.Parado);
			for (int i = 0; i < 30 * 14 && (w.Moving || (w.Pos - _whis.Posto).Length >= 1); i++) TickDeBills(Protocol.TickSeconds);

			// ---------------------------------------------------------------- 2) quando e o Whis quem da aula, o Bills fica como esta
			pl.Pos = new Vec2(w.Pos.X, w.Pos.Y + 40);
			EscutaDeFalas.Clear();
			ComandoDeInteracao(pl, BillsEWhis.VerboTreinarComWhis, "");
			BwPassar(8);
			AfirmarBw("QUANDO E O WHIS QUEM DA AULA, o Bills fica como esta: no posto, objeto intocavel -- nao assiste, nao anda e ninguem comenta comida",
					  _whis.Sessao != null && !_whisAssiste && _bills.Modo == ModoDivino.Parado && (b.Pos - _bills.Posto).Length < 1 && b.Combate.Intocavel && b.Cerebro == null
					  && !EscutaDeFalas.Any(e => BillsEWhis.PalpitesDeComida.Contains(e.Texto)));
			EncerrarASessao(_whis, FimDaSessao.ParceiroParou);
			BwPassar(0.2);

			// ---------------------------------------------------------------- 3) o desafio: o kit inteiro, com a Fury
			ServerPlayer d1 = Desafiante("Desafiante");
			List<string> pedido = Ouvir(() => ComandoDeInteracao(d1, BillsEWhis.VerboDesafiar, ""));
			EscutaDeAvisos = avisos;
			AfirmarBw("(montagem) um desafiante de bancada, com o ki divino desperto, abriu o desafio pelo titulo",
					  _bills.Sessao is { Desafio: true } aberta && ReferenceEquals(aberta.Parceiro, d1), Ultimos(pedido));
			if (_bills.Sessao == null) return;
			BwLutar(Duelo.Contagem / 1000.0 + 0.5, () => _bills.Sessao is { Lutando: true });
			BwLutar(1.3, () => { b.Ficha.Ki = 0; DePe(d1); return false; });
			string arsenal = BwArsenal(b);
			// (2026-10-25) a Fury saiu da largada: e a VIRADA do duelo (ver "ELE COMECA SEM A FURY" e "A VIRADA DO DESAFIO", mais adiante)
			AfirmarBw("NO DESAFIO ELE CARREGA O KIT INTEIRO, SEM A FURY NA LARGADA: o corpo e o Deus, a forma e a de sempre (a Fury e a virada), o cerebro sabe do kit, os dois tiros estao no arsenal e o Hakai deste duelo esta ligado",
					  _bills.Sessao is { Lutando: true } && EhDeusDaDestruicao(b) && b.Forma.Atual != BillsEWhis.IdDaFury && b.Cerebro is { Poderes.KitDoDeus: true }
					  && !SemHakai(b) && arsenal.Contains(KitDoDeus.VerbFuria) && arsenal.Contains(KitDoDeus.VerbEsfera), $"forma '{b.Forma.Atual}', arsenal [{arsenal}]");
			AfirmarBw("...e o Whis ASSISTE AO DESAFIO: fora do posto e intocavel", _whisAssiste && w.Combate.Intocavel && (w.Pos - _whis.Posto).Length > T);

			ServerPlayer mirim = BwForjar("AtiradorMirim", "Human", zona, b.Pos + new Vec2(3 * T, 0), 1e9, forjados);
			cena.Add(mirim);
			var bola = new ReceitaDeProjetil { Tipo = TipoDeProjetil.Blast, BaseDano = 0.05, Velocidade = 1, AlcanceTiles = 60, Deflectivel = false };
			Projetil vindo = Disparar(mirim, bola, rumoDado: new Vec2(-1, 0), deOnde: b.Pos + new Vec2(2.5f * T, 0));
			BwLutar(1, () => { b.Ficha.Ki = 0; DePe(d1); return !vindo.Vivo; });
			AfirmarBw("...e ele o USA, pelo cerebro: um ataque de ki fraco vindo pra cima dele no meio do duelo e ANULADO (a Energy Nullification), sem ninguem ter apertado nada por ele",
					  vindo is { Vivo: false, Fim: FimDeProjetil.Apagou } && Disse(avisos, "DEIXAM DE EXISTIR") && _bills.Sessao is { Lutando: true },
					  $"fim {vindo.Fim} | {Ultimos(avisos.Where(t => t.Contains("EXISTIR")).ToList())}");

			// ---------------------------------------------------------------- 4) o desafio pode matar: o Hakai
			Enfraquecer(d1);
			d1.Pos = b.Pos + new Vec2(T, 0);
			TorsoEm(d1, 0.10);
			d1.Combate.Nocautear(30);
			EscutaDeFalas.Clear();
			EscutaDasSagas!.Clear();
			bool esperou = false;
			BwLutar(BillsEWhis.SegundosPraExecutar + 3, () => { b.Ficha.Ki = 0; esperou |= _bills.Sessao is { ExecutaAte: > 0 }; return _bills.Sessao == null; });
			AfirmarBw("NO DESAFIO, QUEM CAI NO PONTO DO HAKAI E APAGADO: o juiz espera, o cerebro do Bills pede o HAKAI, o desafiante MORRE com a marca -- e o duelo acaba pela morte, com a fala dele e o titulo defendido",
					  esperou && _bills.Sessao == null && d1.Ficha.dead && d1.Ficha.hakai_mark && Disse(avisos, "HAKAI!")
					  && EscutaDeFalas.Any(e => e.Quem == b.Id && e.Texto == BillsEWhis.BillsApagouODesafiante) && EscutaDasSagas.Any(t => t.Contains("defendeu")),
					  $"esperou={esperou}, morto={d1.Ficha.dead}, marca={d1.Ficha.hakai_mark} | {string.Join(" | ", EscutaDeFalas.Where(e => e.Quem == b.Id).Select(e => e.Texto))}");
			AfirmarBw("...o trono continua vago, e o Bills volta a ser objeto: sem Fury, sem kit, no posto",
					  TronoVago(BillsEWhis.CargoDoBills) && _bills.Modo == ModoDivino.Parado && !EhDeusDaDestruicao(b) && b.Forma.Atual != BillsEWhis.IdDaFury && (b.Pos - _bills.Posto).Length < 1);

			BillsEWhis.HakaiDesligadoDeTeste = true;
			try
			{
				ServerPlayer d2 = Desafiante("Desafiante2");
				ComandoDeInteracao(d2, BillsEWhis.VerboDesafiar, "");
				BwLutar(Duelo.Contagem / 1000.0 + 0.5, () => _bills.Sessao is { Lutando: true });
				bool semHakai = SemHakai(b);
				string semEsfera = BwArsenal(b);
				Enfraquecer(d2);
				TorsoEm(d2, 0.10);
				d2.Combate.Nocautear(30);
				EscutaDeFalas.Clear();
				BwLutar(0.3, () => _bills.Sessao == null);
				AfirmarBw("(a chave `HakaiNoDesafio` virada) a MESMA queda sem o Hakai: o duelo acaba no nocaute, do jeito de sempre -- o desafiante perde, e sai VIVO e inteiro; a esfera nem estava no arsenal",
						  semHakai && !semEsfera.Contains(KitDoDeus.VerbEsfera) && semEsfera.Contains(KitDoDeus.VerbFuria) && _bills.Sessao == null
						  && !d2.Ficha.dead && !d2.Ficha.KO && d2.Ficha.HP >= 99 && !d2.Ficha.hakai_mark
						  && EscutaDeFalas.Any(e => e.Quem == b.Id && e.Texto == BillsEWhis.BillsVenceuODesafio),
						  $"morto={d2.Ficha.dead}, HP {d2.Ficha.HP:0.0}, arsenal [{semEsfera}]");
			}
			finally { BillsEWhis.HakaiDesligadoDeTeste = false; }
		}
		finally
		{
			BillsEWhis.HakaiDesligadoDeTeste = BillsEWhis.KitNoTreinoDeTeste = false;
			EscutaDeAvisos = avisosDeAntes;
			if (_bills.Sessao != null) EncerrarASessao(_bills, FimDaSessao.MestreSumiu);
			if (_whis.Sessao != null) EncerrarASessao(_whis, FimDaSessao.MestreSumiu);
			foreach (ServerPlayer c in cena) { _desafiosPerdidos.Remove(c.Assinatura); BwRecolher(c); forjados.Remove(c); }
			BwLimparOsTiros(zona);

			// OS DOIS NOS POSTOS, pro resto da bancada (o Whis volta andando; se empacou, a caminhada dele mesma o poe la).
			for (int i = 0; i < 30 * 16 && _whis.Corpo is { } de && (de.Moving || (de.Pos - _whis.Posto).Length >= 1); i++) TickDeBills(Protocol.TickSeconds);
			pl.Combate.Curar();
			pl.Combate.SincronizarVida();
		}
	}

	// =====================================================================
	// 10) O DESAFIO -- 100%, a Fury, o titulo, o Bills some, o traje
	// =====================================================================
	private void BwODesafio(ServerPlayer pl, ZoneKey zona, List<ServerPlayer> forjados)
	{
		GD.Print("[bills] ---- 10) o desafio pelo titulo");
		if (_bills.Corpo is not { } b || _whis.Corpo is not { } w) { AfirmarBw("(montagem) os dois estao em casa", false); return; }

		// (a folha do traje mora na pasta de armaduras: desde 2026-10-12 o id dela na mochila e o de armadura)
		string traje = new RoupaGuardada(BillsEWhis.Traje, null, Armadura: true).Id;
		AfirmarBw("o TRAJE existe como item de mochila (a folha esta no catalogo, fora da grade de roupas da criacao)",
				  CatalogoDeItens.Get(traje) != null && _visual != null && _visual.Armaduras.Contains(_visual.Peca(BillsEWhis.Traje) ?? "")
				  && !_visual.Roupas.Contains(_visual.Peca(BillsEWhis.Traje) ?? ""), $"{_visual?.Peca(BillsEWhis.Traje)}");

		pl.Mochila.Tirar(traje, pl.Mochila.Quantos(traje));
		pl.Ficha.TrajeDoDeusRecebido = false;
		pl.Pos = new Vec2(b.Pos.X, b.Pos.Y + 40);
		List<string> Pedir() => Ouvir(() => ComandoDeInteracao(pl, BillsEWhis.VerboDesafiar, ""));

		// ---- quem pode desafiar ----
		pl.Ficha.godki = null;
		EscutaDeFalas!.Clear();
		List<string> semKi = Pedir();
		AfirmarBw("SEM ki divino desperto o desafio e recusado (a mesma porta do duelo entre jogadores) -- e o Bills responde",
				  _bills.Sessao == null && Disse(semKi, "ki divino") && EscutaDeFalas.Any(e => e.Quem == b.Id && e.Texto == BillsEWhis.BillsSemKiDivino), Ultimos(semKi));
		pl.Ficha.godki = new GodKiState { awakened = true, mastery = 100 };

		// ---- A FURY: e do agente `godkit`; sem ela no catalogo o desafio nao abre (e nao vira um Bills sem forma) ----
		bool temFury = Catalogo.Def(BillsEWhis.IdDaFury) != null;
		AfirmarBw($"a forma Fury (`{BillsEWhis.IdDaFury}`) esta no catalogo de formas -- ela e do agente `godkit`; sem ela o desafio pelo titulo NAO ABRE",
				  temFury, "esperando o `godkit` publicar a forma");
		if (!temFury)
		{
			List<string> fechado = Pedir();
			AfirmarBw("...e sem a Fury o pedido e RECUSADO com a frase (ninguem ganha o titulo de um Bills sem forma)",
					  _bills.Sessao == null && Disse(fechado, "Fury"), Ultimos(fechado));
			return;
		}

		// ---- o duelo comeca: os dois inteiros, a contagem, o mundo avisado ----
		pl.Ficha.BP = 5e9;
		pl.Ficha.Statify();
		pl.Ficha.PowerLevel();

		AfirmarBw("(montagem) o desafio desfeito sem vencedor deixa o Bills parado, sem titulo de ninguem e sem espera pra quem pediu",
				  _bills.Sessao == null && _bills.Modo == ModoDivino.Parado && TronoVago(BillsEWhis.CargoDoBills) && !EhDeusDaDestruicao(b));
		pl.Combate.Corpo.Partes[0].Vida *= 0.5;
		pl.Combate.SincronizarVida();
		EscutaDasSagas!.Clear();
		EscutaDeFalas.Clear();
		EscutaDeAnuncios = [];
		List<string> aceito = Pedir();
		AfirmarBw("com ki divino, de pe e ao lado dele, o desafio ABRE -- e o mundo inteiro e avisado do duelo",
				  _bills.Sessao is { Desafio: true, Lutando: false } && EscutaDasSagas.Any(t => t.Contains("DUELO PELO TÍTULO") && t.Contains(pl.Name)), Ultimos(aceito));
		if (_bills.Sessao == null) return;

		AfirmarBw("os dois entram INTEIROS (a regra do duelo), e na contagem ninguem bate em ninguem: o Bills intocavel e sem mente",
				  pl.Ficha.HP >= 99.9 && b.Combate.Intocavel && b.Cerebro == null);
		double mult = MultiplicadorDaForma(b);
		// (2026-10-25) O DUELO COMECA SEM A FURY -- ela e a VIRADA (o dono: *"o bills quando estiver perdendo o desafio pra virar god ele deve
		// recuperar toda a vida e vigor ... e virar a forma fury"*): ele entra com o kit e o trilhao, e a Fury vem quando ele estiver perdendo.
		AfirmarBw("**ELE COMECA SEM A FURY** (2026-10-25: a Fury e a virada do duelo): a forma de repouso, o TRILHAO inteiro (100%) e nenhum anuncio de forma dele",
				  b.Forma.Atual == Catalogo.IdDoPiso(Perfil(b)) && Math.Abs(b.Ficha.BP - BillsEWhis.PoderTotal) < 1 && mult < 2
				  && !EscutaDeAnuncios!.Any(e => e.Quem == b.Id),
				  $"forma '{b.Forma.Atual}', base {b.Ficha.BP:N0}, {mult:0.##}x");
		AfirmarBw("ele entrou pela PORTA DO KIT: no desafio o corpo dele responde como o Deus da Destruicao -- e o TRONO continua vago (a consagracao nao escreve nele)",
				  EhDeusDaDestruicao(b) && TronoVago(BillsEWhis.CargoDoBills));

		BwPassar(Duelo.Contagem / 1000.0 + 0.2);
		AfirmarBw("depois dos cinco segundos: ele ganha mente, a presa e quem desafiou, e deixa de ser intocavel",
				  _bills.Sessao is { Lutando: true } && b.Cerebro != null && PresaDoNpc(b)?.Id == pl.Id && !b.Combate.Intocavel);
		AfirmarBw("...e os dois falaram antes da luta (as tres linhas do desafio)",
				  BillsEWhis.FalasDoDesafio.All(x => EscutaDeFalas.Any(e => e.Texto == x.Texto)));
		BwPassar(2);
		AfirmarBw("o poder dele NAO segue o do desafiante (isso e do treino): continua o trilhao",
				  Math.Abs(b.Ficha.BP - BillsEWhis.PoderNoDesafio(mult)) < 1, $"{b.Ficha.BP:N0}");

		// ---- (2026-10-25) A VIRADA: perdendo, ele se levanta inteiro e entra na Fury -- uma vez por duelo ----
		void Ferir(double fracao)
		{
			foreach (BodyPart parte in b.Combate.Corpo.Partes) parte.Vida = parte.VidaMax * fracao;
			b.Combate.SincronizarVida();
			b.Ficha.PowerLevel();
		}
		BillsEWhis.DesafioSemViradaDeTeste = true;
		try
		{
			Ferir(0.22);
			BwPassar(0.1);
			AfirmarBw("(defeito injetado: o Bills perdendo o desafio so perde, o jogo de antes) a vida dele abaixo de 30% e ele NAO se levanta nem entra na Fury -- a regua da virada REPROVA",
					  b.Ficha.HP < BillsEWhis.VidaDaVirada && b.Forma.Atual != BillsEWhis.IdDaFury, $"vida {b.Ficha.HP:0}, forma '{b.Forma.Atual}'");
		}
		finally { BillsEWhis.DesafioSemViradaDeTeste = false; }
		EscutaDasSagas!.Clear();
		EscutaDeFalas.Clear();
		EscutaDeAnuncios!.Clear();
		BwPassar(0.1);
		AfirmarBw("**A VIRADA DO DESAFIO** (o dono: 'o bills quando estiver perdendo o desafio pra virar god ele deve recuperar toda a vida e vigor ... e virar a forma fury'): com a vida abaixo de 30% ele se LEVANTA INTEIRO -- vida e vigor cheios -- e entra na FURY, com o anuncio de forma e o aviso pro mundo",
				  _bills.Sessao is { Desafio: true, Virou: true } && b.Ficha.HP >= 99 && b.Ficha.stamina >= b.Ficha.maxstamina - 1e-6
				  && b.Forma.Atual == BillsEWhis.IdDaFury && EscutaDeAnuncios.Any(e => e.Quem == b.Id && e.Para == BillsEWhis.IdDaFury)
				  && EscutaDasSagas.Any(t => t.Contains("FÚRIA") && t.Contains(pl.Name)),
				  $"vida {b.Ficha.HP:0}, vigor {b.Ficha.stamina:0}/{b.Ficha.maxstamina:0}, forma '{b.Forma.Atual}', avisos [{string.Join(" | ", EscutaDasSagas)}]");
		mult = MultiplicadorDaForma(b);
		// (2026-10-23) A FURY DELE E 77x -- *"bills teria 1 tri mas ao ativar o fury multiplica por 77x"*. Pelo funil do multiplicador de
		// forma (o MESMO que escreve o `ssjBuff` de todo corpo) e pela ficha; o base continua o trilhao, e o expresso e 1 tri x 77.
		bool NaFuryDele(ServerPlayer x) => Math.Abs(MultiplicadorDaForma(x) - 77) < 1e-9 && Math.Abs(x.Ficha.ssjBuff - 77) < 1e-9;
		static bool SetentaESeteTri(ServerPlayer x) => Math.Abs(x.Ficha.BP - 1e12) < 1 && BwPerto(x.Ficha.expressedBP, 77e12, 0.01);
		AfirmarBw("23F2. A FURY DELE MULTIPLICA POR 77x (dono, 2026-10-23), e nao pelos 72x do catalogo: o funil do multiplicador de forma e o `ssjBuff` da ficha dizem 77",
				  NaFuryDele(b), $"funil {mult:0.##}x, ssjBuff {b.Ficha.ssjBuff:0.##}");
		AfirmarBw("23F3. o poder BASE dele e o TRILHAO inteiro (100%), e com a Fury dele por cima o EXPRESSO e 77 TRILHOES (1 tri x 77)",
				  SetentaESeteTri(b), $"base {b.Ficha.BP:N0}, expresso {b.Ficha.expressedBP:N0}");
		BillsEWhis.FuryDoCatalogoDeTeste = true;
		try
		{
			AplicarForma(b);
			AfirmarBw("(defeito injetado: a Fury do Bills volta a dar o numero do catalogo, 72x -- o jogo de antes de 2026-10-23) o funil da 72 e o expresso cai pra 72 trilhoes: as reguas 23F2 e 23F3 REPROVAM",
					  !NaFuryDele(b) && !SetentaESeteTri(b) && BwPerto(b.Ficha.expressedBP, 72e12, 0.01),
					  $"funil {MultiplicadorDaForma(b):0.##}x, ssjBuff {b.Ficha.ssjBuff:0.##}, expresso {b.Ficha.expressedBP:N0}");
		}
		finally { BillsEWhis.FuryDoCatalogoDeTeste = false; AplicarForma(b); }
		// ...e o que o jogador le dele no desafio: o scouter, nada (ki divino); o Sense de quem tem ki divino, a razao dos 77 trilhoes.
		var lidosNoDesafio = BwOQueSeLeDeles(b, null, forjados);
		AfirmarBw("23F4. no DESAFIO o Sense de quem tem ki divino sente o Bills a 77 TRILHOES (a razao do expresso), e o scouter continua sem le-lo",
				  lidosNoDesafio.BillsNoSense is { } sd && BwPerto(sd.PoderRelativo, 77e12 / lidosNoDesafio.PoderDeQuemSente * 100, 0.02)
				  && lidosNoDesafio.BillsNoScan == null,
				  $"{lidosNoDesafio.BillsNoSense?.PoderRelativo}% de quem sente ({lidosNoDesafio.PoderDeQuemSente:N0}); no scan: {lidosNoDesafio.BillsNoScan is not null}");
		for (int i = 0; i < 3; i++) ReconciliarDadiva(b);
		AfirmarBw("...e a reconciliacao do cargo (que derruba a Fury de quem nao tem o titulo) nao tira a dele",
				  b.Forma.Atual == BillsEWhis.IdDaFury);
		BwPassar(0.9);
		AfirmarBw("...e os dois falam na virada", BillsEWhis.FalasDaVirada.All(x => EscutaDeFalas.Any(e => e.Texto == x.Texto)));
		Ferir(0.22);
		BwPassar(0.1);
		AfirmarBw("...e a virada e UMA por duelo: ferido de novo abaixo de 30%, ele continua ferido -- e na Fury",
				  b.Ficha.HP < BillsEWhis.VidaDaVirada && b.Forma.Atual == BillsEWhis.IdDaFury && _bills.Sessao is { Virou: true }, $"vida {b.Ficha.HP:0}");

		// ---- o desafiante cai: o titulo fica, e ele espera um dia ----
		EscutaDasSagas.Clear();
		pl.Combate.Nocautear(60);
		BwPassar(0.1);
		AfirmarBw("o desafiante CAI: o Bills defende o titulo (anunciado), sai da Fury e volta a ser objeto; o trono continua vago",
				  _bills.Sessao == null && TronoVago(BillsEWhis.CargoDoBills) && b.Forma.Atual != BillsEWhis.IdDaFury && _bills.Modo == ModoDivino.Parado
				  && EscutaDasSagas.Any(t => t.Contains("defendeu") && t.Contains(pl.Name)), string.Join(" | ", EscutaDasSagas));
		AfirmarBw("...e fora do desafio ele NAO carrega o kit (a consagracao durou o duelo): parado em casa ele e objeto, e no treino o poder e o cravado, sem o surto do God's Temper",
				  !EhDeusDaDestruicao(b));
		List<string> cedo = Pedir();
		AfirmarBw("...e quem perdeu so desafia de novo depois de um dia in-game", _bills.Sessao == null && Disse(cedo, "dia"), Ultimos(cedo));
		_adiantoDoCeu += Ceu.SegundosPorDia * BillsEWhis.DiasEntreDesafiosDoMesmo;

		// ---- um terceiro se mete: o duelo e anulado, sem titulo e sem espera ----
		Pedir();
		BwPassar(Duelo.Contagem / 1000.0 + 0.2);
		ServerPlayer comparsa = BwForjar("Comparsa", "Human", zona, new Vec2(b.Pos.X - 40, b.Pos.Y), 9e12, forjados);
		EscutaDasSagas.Clear();
		MarcarAgressao(b, comparsa);
		b.Combate.Nocautear(30);
		BwPassar(0.1);
		AfirmarBw("um TERCEIRO derruba o Bills no meio do duelo: ANULADO -- ninguem e coroado com a ajuda de um amigo",
				  _bills.Sessao == null && TronoVago(BillsEWhis.CargoDoBills) && !b.Ficha.KO && EscutaDasSagas.Any(t => t.Contains("ANULADO")), string.Join(" | ", EscutaDasSagas));
		List<string> deNovo = Pedir();
		AfirmarBw("...e o anulado NAO custa a espera de um dia a quem desafiou", _bills.Sessao != null, Ultimos(deNovo));

		// ---- o Bills cai: o titulo ----
		BwPassar(Duelo.Contagem / 1000.0 + 0.2);
		EscutaDasSagas.Clear();
		EscutaDeFalas.Clear();
		MarcarAgressao(b, pl);
		b.Combate.Nocautear(30);
		BwPassar(0.1);
		// (2026-10-25) A PRIMEIRA QUEDA E A VIRADA: ele se levanta inteiro e na Fury, e o titulo e de quem o derruba DE NOVO
		AfirmarBw("(a virada) derrubado a primeira vez neste duelo, ele se LEVANTA INTEIRO e na Fury -- o titulo ainda e dele",
				  _bills.Sessao is { Virou: true } && !b.Ficha.KO && b.Forma.Atual == BillsEWhis.IdDaFury && TronoVago(BillsEWhis.CargoDoBills),
				  $"ko {b.Ficha.KO}, forma '{b.Forma.Atual}'");
		if (_bills.Sessao != null)
		{
			EscutaDasSagas.Clear();
			EscutaDeFalas.Clear();
			MarcarAgressao(b, pl);
			b.Combate.Nocautear(30);
			BwPassar(0.1);
		}
		AfirmarBw("O BILLS CAI: quem desafiou E O NOVO DEUS DA DESTRUICAO -- o trono tem a conta dele, na memoria e no disco",
				  string.Equals(CargoDe(pl.Conta), BillsEWhis.CargoDoBills, StringComparison.OrdinalIgnoreCase)
				  && System.IO.File.ReadAllText(ArquivoDeCargos).Contains($"{BillsEWhis.CargoDoBills}\t{pl.Conta}", StringComparison.OrdinalIgnoreCase),
				  $"cargo de {pl.Conta}: '{CargoDe(pl.Conta)}'");
		AfirmarBw("O TRAJE ESTA NA MOCHILA (a mesma peca que o Bills veste), e a ficha marca que ele ja o recebeu",
				  pl.Mochila.Quantos(traje) == 1 && pl.Ficha.TrajeDoDeusRecebido, $"{pl.Mochila.Quantos(traje)} na mochila");
		AfirmarBw("...e da pra VESTI-LO pelo caminho de todo item de roupa",
				  ((Func<bool>)(() =>
				  {
					  pl.Visual.Roupa.Clear();
					  ComandoDeItem(pl, "item_" + RoupaGuardada.AcaoVestir, traje);
					  bool vestiu = pl.Visual.Roupa.Any(r => r.Caminho == _visual?.Peca(BillsEWhis.Traje));
					  if (vestiu) ComandoDeItem(pl, "item_" + RoupaGuardada.AcaoTirar, traje);
					  return vestiu && pl.Mochila.Quantos(traje) == 1;
				  }))());
		// (quem recebeu o traje ANTES do prefixo de armadura o tem com o id de roupa comum)
		string trajeAntigo = new RoupaGuardada(BillsEWhis.Traje, null).Id;
		AfirmarBw("o traje ANTIGO (o id de roupa comum, de antes de 2026-10-12) continua vestivel -- e ao sair do corpo volta com o id de hoje, o MESMO do que se entrega agora",
				  ((Func<bool>)(() =>
				  {
					  pl.Visual.Roupa.Clear();
					  pl.Mochila.Guardar(trajeAntigo);
					  ComandoDeItem(pl, "item_" + RoupaGuardada.AcaoVestir, trajeAntigo);
					  bool vestiu = pl.Visual.Roupa.Any(r => r.Caminho == _visual?.Peca(BillsEWhis.Traje)) && pl.Mochila.Quantos(trajeAntigo) == 0;
					  ComandoDeItem(pl, "item_" + RoupaGuardada.AcaoTirar, traje);
					  bool voltou = pl.Visual.Roupa.Count == 0 && pl.Mochila.Quantos(traje) == 2;
					  pl.Mochila.Tirar(traje, 1);
					  return vestiu && voltou && pl.Mochila.Quantos(traje) == 1;
				  }))());

		// ---- (2026-10-23) A FURY DE QUEM GANHOU O TITULO CONTINUA 72x: o 77x e do Bills (o dono falou dele; regra literal) ----
		// O novo Deus veste a MESMA forma pela MESMA porta (`EntrarNaFury`, a do verb do kit), e o MESMO funil lhe da o numero do catalogo.
		bool vestiuAFury = EntrarNaFury(pl, semCena: true);
		bool NoNumeroDoCatalogo(ServerPlayer x) => Math.Abs(MultiplicadorDaForma(x) - 72) < 1e-9 && Math.Abs(x.Ficha.ssjBuff - 72) < 1e-9;
		AfirmarBw("23J1. o NOVO Deus da Destruicao (quem tomou o titulo do Bills) na Fury DELE: 72x, os do catalogo -- o 77x e so do Bills (decisao do orquestrador, 2026-10-23: o dono falou do Bills)",
				  vestiuAFury && pl.Forma.Atual == BillsEWhis.IdDaFury && NoNumeroDoCatalogo(pl),
				  $"forma '{pl.Forma.Atual}', funil {MultiplicadorDaForma(pl):0.##}x, ssjBuff {pl.Ficha.ssjBuff:0.##}");
		BillsEWhis.FuryDoBillsPraTodosDeTeste = true;
		try
		{
			AplicarForma(pl);
			AfirmarBw("23J1x. (defeito injetado: os 77x valem pra Fury de QUALQUER corpo) o jogador com o titulo vai a 77x -- a regua 23J1 REPROVA",
					  !NoNumeroDoCatalogo(pl) && Math.Abs(pl.Ficha.ssjBuff - 77) < 1e-9, $"ssjBuff {pl.Ficha.ssjBuff:0.##}");
		}
		finally { BillsEWhis.FuryDoBillsPraTodosDeTeste = false; AplicarForma(pl); }
		SairDaFury(pl);

		AfirmarBw("o Bills ainda esta la, se despedindo (o trono ja tem dono, mas ninguem some no meio da frase)",
				  _cenaDivina && _bills.Corpo == b && _players.ContainsKey(b.Id) && b.Combate.Intocavel);
		BwPassar(1.5 + BillsEWhis.FalasDaCoroacao.Length * BillsEWhis.SegundosEntreFalas + 2);
		AfirmarBw("as quatro linhas da despedida sairam (o Whis fala do traje)",
				  BillsEWhis.FalasDaCoroacao.All(x => EscutaDeFalas.Any(e => e.Texto == x.Texto)), $"{EscutaDeFalas.Count} fala(s)");
		AfirmarBw("...e O BILLS DEIXOU DE EXISTIR: o corpo saiu do mundo -- e o Whis, cujo cargo continua vago, ficou",
				  _bills.Corpo == null && !_players.ContainsKey(b.Id) && _whis.Corpo == w && _players.ContainsKey(w.Id) && !BillsExiste);

		// ---- o traje e UMA vez; e so pra quem tem o titulo ----
		for (int i = 0; i < 3; i++) ReconciliarDadiva(pl);
		AfirmarBw("reconciliar o cargo de novo NAO da outro traje (uma vez por personagem)", pl.Mochila.Quantos(traje) == 1);
		TrajeTodaVezDeTeste = true;
		try
		{
			ReconciliarDadiva(pl);
			AfirmarBw("(defeito injetado: o traje e entregue toda vez) a mochila ganha o segundo -- e a afirmacao de cima reprova",
					  pl.Mochila.Quantos(traje) == 2, $"{pl.Mochila.Quantos(traje)}");
		}
		finally { TrajeTodaVezDeTeste = false; pl.Mochila.Tirar(traje, 1); }

		ServerPlayer plebeu = BwForjar("Plebeu", "Human", zona, new Vec2(w.Pos.X - 80, w.Pos.Y), 1e6, forjados);
		ReconciliarDadiva(plebeu);
		AfirmarBw("quem NAO tem o titulo nao recebe traje nenhum", plebeu.Mochila.Quantos(traje) == 0 && !plebeu.Ficha.TrajeDoDeusRecebido);

		// ---- o titulo por OUTRA porta (o admin): o traje chega pelo mesmo caminho ----
		if (Cargos.Get(BillsEWhis.CargoDoBills) is { } cargo)
		{
			Outorgar(cargo, plebeu);
			AfirmarBw("o titulo por OUTORGA DE ADMIN entrega o traje do mesmo jeito (o lugar unico e a reconciliacao do cargo)",
					  plebeu.Mochila.Quantos(traje) == 1 && plebeu.Ficha.TrajeDoDeusRecebido);
			AfirmarBw("...e quem PERDEU o titulo fica com a peca (e roupa, nao poder)",
					  pl.Mochila.Quantos(traje) == 1 && !string.Equals(CargoDe(pl.Conta), BillsEWhis.CargoDoBills, StringComparison.OrdinalIgnoreCase));

			// ---- o titulo vaga: o Bills volta pra casa, e o desafio reabre ----
			Destronar(BillsEWhis.CargoDoBills, "bancada");
			BwPassar(1);
			AfirmarBw("o titulo VAGA (o Deus foi destituido): o Bills VOLTA a existir, em casa, ao lado do Whis",
					  _bills.Corpo is { } voltou && voltou.Zone.Equals(zona) && _bills.Modo == ModoDivino.Parado && BillsExiste);
		}
	}

	// =====================================================================
	// 11) NENHUM PODER NO FIO -- o canario
	// =====================================================================
	private void BwNenhumPoderNoFio(ServerPlayer pl, ZoneKey zona)
	{
		GD.Print("[bills] ---- 11) a regra principal do BP: nenhum numero de poder nos pacotes novos");
		if (_bills.Corpo is not { } b || _whis.Corpo is not { } w) { AfirmarBw("(montagem) os dois estao em casa", false); return; }

		// TODO PODER QUE ESTE SISTEMA CONHECE, nas codificacoes em que um pacote o levaria.
		var poderes = new List<(string Nome, double Valor)>
		{
			("o trilhao do Bills", BillsEWhis.PoderTotal), ("os 30% dele (a Terra)", BillsEWhis.PoderNaTerra),
			("os cem trilhoes do Whis", BillsEWhis.PoderDoWhis), ("o expresso do desafio (1 tri x 77)", BillsEWhis.PoderTotal * BillsEWhis.MultDaFuryDoBills),
			("o base do Bills", b.Ficha.BP), ("o expresso do Bills", b.Ficha.expressedBP),
			("o base do Whis", w.Ficha.BP), ("o expresso do Whis", w.Ficha.expressedBP),
			("o base do host", pl.Ficha.BP), ("o expresso do host", pl.Ficha.expressedBP),
			("o triplo do host", BillsEWhis.PoderDoTreino(pl.Ficha.expressedBP)),
		};
		IEnumerable<(string Nome, byte[] Bytes)> Canarios()
		{
			foreach ((string nome, double v) in poderes)
			{
				if (v <= 0) continue;
				yield return ($"{nome} (double)", BitConverter.GetBytes(v));
				yield return ($"{nome} (float)", BitConverter.GetBytes((float)v));
				yield return ($"{nome} (long)", BitConverter.GetBytes((long)v));
				yield return ($"{nome} (escrito)", System.Text.Encoding.UTF8.GetBytes(((long)v).ToString()));
			}
		}
		string Vazou() => string.Join(", ", EscutaDeBills!.SelectMany(p => Canarios().Where(k => BwContem(p.Fio, k.Bytes)).Select(k => k.Nome)).Distinct());

		// UMA VOLTA COMPLETA DOS DOIS PACOTES: a casa (revelada) e o apontado (convite, saida, nenhum).
		EscutaDeBills!.Clear();
		_casaVistaPor.Clear();
		_divinoApontado.Clear();
		pl.Pos = new Vec2(b.Pos.X, b.Pos.Y + 40);
		BwPassar(1);
		ComandoDeInteracao(pl, BillsEWhis.VerboTreinarComBills, "");
		BwPassar(1);
		if (_bills.Sessao != null) EncerrarASessao(_bills, FimDaSessao.ParceiroParou);
		pl.Pos = new Vec2(b.Pos.X, b.Pos.Y + 12 * ZoneCollision.TileSize);
		BwPassar(1);

		int casas = EscutaDeBills.Count(p => p.Fio[0] == (byte)Protocol.S2C.CasaDeBills);
		int apontados = EscutaDeBills.Count(p => p.Fio[0] == (byte)Protocol.S2C.DivinoPerto);
		AfirmarBw($"os dois pacotes novos sairam nesta volta ({casas} da casa, {apontados} do menu apontado)", casas >= 1 && apontados >= 3);
		AfirmarBw("(controle do canario) a busca ACHA o que esta no pacote: o nome 'Bills' viaja no apontado",
				  EscutaDeBills.Any(p => BwContem(p.Fio, System.Text.Encoding.UTF8.GetBytes("Bills"))));
		AfirmarBw("NENHUM numero de poder em pacote nenhum (o trilhao, os 30% da Terra, os cem trilhoes do Whis, os 77 trilhoes do desafio, o triplo, o do host: em double, float, inteiro e por escrito)",
				  Vazou().Length == 0, Vazou());
		AfirmarBw("...e o pacote da casa tem EXATAMENTE os campos do endereco (1 + 1 + 4 + 4 + 1 + 8 bytes)",
				  EscutaDeBills.Where(p => p.Fio[0] == (byte)Protocol.S2C.CasaDeBills).All(p => p.Fio.Length == 19),
				  string.Join(",", EscutaDeBills.Where(p => p.Fio[0] == (byte)Protocol.S2C.CasaDeBills).Select(p => p.Fio.Length)));

		PoderNoFioDeBillsDeTeste = true;
		try
		{
			EscutaDeBills.Clear();
			_divinoApontado.Clear();
			pl.Pos = new Vec2(b.Pos.X, b.Pos.Y + 40);
			BwPassar(0.3);
			AfirmarBw("(defeito injetado: o poder do corpo vai no pacote do menu) o canario PEGA", Vazou().Length > 0, Vazou());
		}
		finally { PoderNoFioDeBillsDeTeste = false; }
	}

	// =====================================================================
	// 12) A LIMPEZA TOTAL E A MAO DO ADMIN
	// =====================================================================
	private void BwALimpezaEAMaoDoAdmin(ServerPlayer pl)
	{
		GD.Print("[bills] ---- 12) a limpeza total e os comandos de admin");
		SistemaDoMundo? inscrito = _sistemasDoMundo.Find(s => s.Meu(NomeDoArquivoDaVisita));
		AfirmarBw("(montagem) a visita esta inscrita na limpeza total", inscrito != null);
		if (inscrito == null) return;

		int idDoBills = _bills.Corpo?.Id ?? 0, idDoWhis = _whis.Corpo?.Id ?? 0;
		AfirmarBw("com a historia em andamento a limpeza conta UM", inscrito.Contar() == 1);

		string pasta = System.IO.Path.GetDirectoryName(CaminhoDaVisita) ?? ".";
		long bytesAntes = System.IO.File.Exists(CaminhoDaVisita) ? new System.IO.FileInfo(CaminhoDaVisita).Length : -1;
		DateTime carimbo = System.IO.File.Exists(CaminhoDaVisita) ? System.IO.File.GetLastWriteTimeUtc(CaminhoDaVisita) : default;
		inscrito.Zerar();
		AfirmarBw("o ZERADOR da limpeza devolve o primeiro boot: a historia dorme, os dois saem do mundo e a contagem e zero",
				  _visita.Fase == FaseDaVisita.Dormindo && inscrito.Contar() == 0 && _bills.Corpo == null && _whis.Corpo == null
				  && !_players.ContainsKey(idDoBills) && !_players.ContainsKey(idDoWhis));
		AfirmarBw("...SO NA MEMORIA: ele nao toca no arquivo (quem apaga a pasta e a limpeza)",
				  (System.IO.File.Exists(CaminhoDaVisita) ? new System.IO.FileInfo(CaminhoDaVisita).Length : -1) == bytesAntes
				  && (!System.IO.File.Exists(CaminhoDaVisita) || System.IO.File.GetLastWriteTimeUtc(CaminhoDaVisita) == carimbo), pasta);

		bool portao = _limpezaEmCurso;
		_limpezaEmCurso = true;
		try
		{
			_visita.Fase = FaseDaVisita.NaTerra;
			SalvarBills();
			AfirmarBw("no MEIO da limpeza nada grava (o portao): o arquivo nao recebe a fase nova", BwFaseNoDisco() != FaseDaVisita.NaTerra);
		}
		finally { _limpezaEmCurso = portao; _visita.Fase = FaseDaVisita.Dormindo; }

		// ---- a mao do admin: a historia inteira sem esperar um mes ----
		if (_sagas.Do(BillsEWhis.SagaQueOAcorda) is { } boo) boo.Fase = FaseDaSaga.EmCurso;
		List<string> estado = Ouvir(() => AdminBills(pl, "estado"));
		AfirmarBw("`admin_bills estado` diz em que pe a historia esta", Disse(estado, "dormindo"), Ultimos(estado));
		AdminBills(pl, "avancar");
		AfirmarBw("`admin_bills avancar` (1a vez): Boo 'cai' -- a historia fica a caminho", _visita.Fase == FaseDaVisita.ACaminho);
		AdminBills(pl, "avancar");
		BwPassar(1);
		AfirmarBw("`admin_bills avancar` (2a vez): o mes 'passa' -- no segundo seguinte ele esta na Terra",
				  _visita.Fase == FaseDaVisita.NaTerra && _bills.Corpo != null);
		AdminBills(pl, "avancar");
		BwPassar(0.1);
		AfirmarBw("`admin_bills avancar` (3a vez): ele 'e derrubado' -- a fase vira 'em casa' e a despedida comeca",
				  _visita.Fase == FaseDaVisita.EmCasa && _cenaDivina);
		List<string> doChao = Ouvir(() => AdminBills(pl, "casa"));
		AfirmarBw("`admin_bills casa` do CHAO e recusado (um salto que troca de zona sozinho largaria no vacuo quem o dispara do chao)",
				  Disse(doChao, "decole") && !Espaco.EhEspaco(pl.Zone), Ultimos(doChao));
		AdminBills(pl, "reiniciar");
		AfirmarBw("`admin_bills reiniciar`: a historia volta a dormir e os dois saem do mundo",
				  _visita.Fase == FaseDaVisita.Dormindo && _bills.Corpo == null && _whis.Corpo == null && !_cenaDivina && _roteiroDivino.Count == 0);
		// ---- (2026-11-27, o pedido 260) derrubado PELO COMANDO, o Bills nao e creditado ao personagem do admin ----
		// O dono, perguntado se os atos de admin creditados ao personagem do admin passam a sair sem o nome ("`/bills avancar`: anuncia
		// 'BILLS FOI DERRUBADO por Fulano'"): *"Sim, sem o nome"*. A historia de novo, do sono a queda, e desta vez ATE O FIM DA DESPEDIDA
		// (a passada de cima para na cena, que e o que o `reiniciar` tem de saber desfazer). Antes do comando um desafiante bate no Bills
		// e fica guardado como o ultimo agressor: o comando tem de ZERAR esse campo, e nao so deixar de escrever o admin nele.
		// O JOGO DE ANTES, medido aqui em 2026-11-27 (a rodada `nc2`: estas reguas sobre o jogo intocado, duas vezes): a visita guardou
		// "derrubado por Fulano" (o host, que usa o comando), e o mundo inteiro leu "BILLS FOI DERRUBADO NA TERRA por Fulano!".
		var doPedido260 = new List<ServerPlayer>();
		try
		{
			AdminBills(pl, "avancar");
			AdminBills(pl, "avancar");
			BwPassar(1);
			ServerPlayer? oBills = _bills.Corpo;
			bool naTerra = _visita.Fase == FaseDaVisita.NaTerra && oBills != null;
			ServerPlayer velho = BwForjar("Velho Desafiante", "Human", TerraDaVisita, (oBills?.Pos ?? pl.Pos) + new Vec2(64, 0), 1000, doPedido260);
			if (oBills != null) MarcarAgressao(oBills, velho);
			bool guardado = oBills != null && oBills.UltimoAgressor == velho.Id;
			EscutaDasSagas!.Clear();
			AdminBills(pl, "avancar");
			BwPassar(0.1);
			bool caiu = naTerra && guardado && _visita.Fase == FaseDaVisita.EmCasa;
			AfirmarBw("(o pedido 260) **O BILLS DERRUBADO PELO COMANDO DE ADMIN NAO E CREDITADO A NINGUEM**: a visita vira 'em casa' com o \"derrubado por\" vazio",
					  caiu && _visita.DerrubadoPor == "",
					  $"na Terra: {naTerra}; agressor guardado: {guardado}; fase {_visita.Fase}; derrubado por '{_visita.DerrubadoPor}'");
			AfirmarBw("(o pedido 260) ...NEM AO PERSONAGEM DO ADMIN que usou o comando",
					  caiu && _visita.DerrubadoPor != pl.Name, $"caiu pelo comando: {caiu}; derrubado por '{_visita.DerrubadoPor}'");
			AfirmarBw("(o pedido 260) ...NEM A QUEM TINHA BATIDO NELE ANTES: o comando zera o agressor guardado",
					  caiu && _visita.DerrubadoPor != velho.Name, $"caiu pelo comando: {caiu}; derrubado por '{_visita.DerrubadoPor}'");
			BwPassar(BillsEWhis.SegundosNoChao + 1 + BillsEWhis.FalasDaDerrota.Length * BillsEWhis.SegundosEntreFalas + 3);
			string anuncio = EscutaDasSagas.FirstOrDefault(t => t.StartsWith("BILLS FOI DERRUBADO NA TERRA", StringComparison.Ordinal))
							 ?? "(o mundo nao ouviu o anuncio da derrota)";
			AfirmarBw("(o pedido 260) **...E O MUNDO INTEIRO LE \"BILLS FOI DERRUBADO NA TERRA por alguém!\"**, a forma sem nome que o jogo ja tinha",
					  anuncio.StartsWith("BILLS FOI DERRUBADO NA TERRA por alguém!", StringComparison.Ordinal), anuncio.Length > 70 ? anuncio[..70] : anuncio);
			AfirmarBw("(o pedido 260) ...sem o nome do admin em anuncio nenhum da despedida",
					  !anuncio.StartsWith('(') && !EscutaDasSagas.Exists(t => t.Contains(pl.Name, StringComparison.Ordinal)),
					  string.Join(" | ", EscutaDasSagas.Select(t => t.Length > 70 ? t[..70] : t)));
		}
		finally
		{
			foreach (ServerPlayer corpo in doPedido260) BwRecolher(corpo);
			AdminBills(pl, "reiniciar");   // a historia volta a dormir, como a passada de cima a deixou
		}
	}
}
