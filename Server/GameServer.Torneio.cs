using System.Text.Json;
using Godot;
using Jandirus.Core.Ai;
using Jandirus.Core.Combat;
using Jandirus.Core.Npc;
using Jandirus.Core.Stats;
using Jandirus.Core.Torneio;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;

namespace Jandirus.Server;

/// <summary>
/// OS TORNEIOS -- o de Artes Marciais (Terra, vivos) e o do Outro Mundo (Afterlife, mortos). O porte
/// do `Tournament.dm` (`datum/tournament` e `datum/tournament/heaven`), com o que o dono pediu por
/// cima: 32 vagas, convite na tela com prazo, disputa do 3o lugar, W.O. por desconexao com prazo,
/// chave que sobrevive a reconexao e agenda em tempo real persistida.
///
/// ============================ O QUE E DO DM, LINHA A LINHA ============================
///   * inscricao aberta por `TRN_SIGNUP_TICKS`, convite so pra quem e elegivel (`eligible`: vivo na
///     Terra / morto no Alem), quem sumiu ate o fim das inscricoes e cortado (`still_eligible`);
///   * ninguem inscrito = cancelado; as vagas restantes viram NPC com BP na MEDIA dos jogadores
///     inscritos x rand(60..140)%, piso 500 (`trn_spawn_fighter`);
///   * todo mundo espera TRAVADO fora da arena (`apply_hold`: nao anda, nao bate, nao apanha);
///   * cada luta: cura total (`trn_heal`), os dois frente a frente (`fighter_spot`), contagem,
///     NPC engajado no oponente designado (`tourney_engage`), monitor: sumiu = W.O., nocaute =
///     derrota (duplo decide por vida), RING-OUT = pisar fora sem voar, tempo esgotado = vida;
///   * NPC de torneio VOA com `TRN_AI_FLY_CHANCE` so quando algum jogador inscrito voa (`anyfly`);
///   * premios 1.000.000 / 500.000 / 250.000 so pra quem tem cliente (`award`).
///
/// ============================ O QUE E DO PORT ============================
///   * A CHAVE E DO SERVIDOR e conhece as pessoas pela ASSINATURA (conta/slot): o id do corpo muda
///     a cada login, a assinatura nao. Quem desconecta no meio da luta tem `woSegundos` pra voltar
///     -- o corpo novo e reconhecido e posto de volta no lugar do lutador (`AoEntrarNoTorneio`).
///   * O W.O. so vence o relogio: o DM decidia no tique seguinte a desconexao.
///   * A 3a colocacao e DISPUTADA (o DM premiava os dois semifinalistas).
///   * Os golpes sao NAO-LETAIS pros dois enquanto a luta dura (o `murderToggle = 0` do
///     TourneyFighter, estendido ao jogador): torneio e esporte, ninguem morre nele.
///   * Sem camera de espectador (`Assistir Torneio`): quem quer ver vai ate a beirada da arena.
///   * Um reinicio do servidor no meio do torneio o cancela; a agenda ja foi gravada no comeco,
///     entao ele nao recomeca sozinho no boot.
///   * A LIMPEZA TOTAL do servidor (`GameServer.Limpeza.cs`) devolve este sistema ao primeiro boot:
///     o torneio em disputa cai e a agenda volta a ter so o primeiro da Terra. Ver `ZerarTorneio`.
/// =========================================================================================
/// </summary>
public sealed partial class GameServer
{
	private TorneioConfig _torneioCfg = new();
	private AgendaDeTorneios _agenda = new();
	private TorneioVivo? _torneio;
	private bool _torneioDeTeste;

	/// <summary>Faixa de lugares propria pros NPCs do torneio (longe dos habitantes, das sagas e das bancadas).</summary>
	private const ulong PrimeiroLugarDoTorneio = 7_000_000;
	private ulong _lugarDoTorneio = PrimeiroLugarDoTorneio;

	/// <summary>Gancho de bancada: os anuncios do torneio, na ordem. Nulo fora de teste.</summary>
	internal static List<string>? EscutaDoTorneio;

	/// <summary>A carencia que faz o corpo INTOCAVEL na area de espera (o `attackable = 0`).</summary>
	private const double CarenciaDeEspera = 1e6;

	/// <summary>
	/// O DIA DA AGENDA E O DIA DO JOGO (2026-10-17): o dia do ceu, 24 min de relogio (`Espaco.SegundosPorDiaInGame`). O dono:
	/// *"o tempo de torneio n ta em dias do jogo ta em dias da vida real, a gente estranhou jogar por horas e o dia n mudar
	/// nada, ele mudou de 28.5d pra 28.4"*. E tambem o mais perto do DM, que abria os dois torneios na virada de MES do
	/// relogio do jogo (`Tourney_Month_Check`, `Tournament.dm:751-758`). Antes era o dia de parede, e 30 dias eram um mes de
	/// calendario. A agenda gravada no formato antigo e convertida no boot: <see cref="MigrarAgendaPraDiasDoJogo"/>.
	/// </summary>
	private static double MsPorDia => AgendaEmDiasReaisDeTeste ? 86_400_000 : Espaco.SegundosPorDiaInGame * 1000;

	/// <summary>DEFEITO INJETADO (bancada `--torneioteste`, secao 5): a agenda volta a contar dias de PAREDE.</summary>
	internal static bool AgendaEmDiasReaisDeTeste;

	private string CaminhoDaAgenda => System.IO.Path.Combine(_store?.Pasta ?? ".", "torneio.json");

	/// <summary>A agenda persistida (`torneio.json` da pasta de saves): quando e o proximo de cada um.</summary>
	public sealed class AgendaDeTorneios
	{
		public long ProximoDaTerraMs;
		public long ProximoDoAlemMs;
		public long UltimoDaTerraMs;

		/// <summary>
		/// As datas acima foram marcadas em DIAS DO JOGO (2026-10-17). Falso = arquivo de antes, marcado em dias de parede: o boot
		/// o converte uma vez (<see cref="MigrarAgendaPraDiasDoJogo"/>) e grava com a marca.
		/// </summary>
		public bool DiasDoJogo;
	}

	private enum FaseDoTorneio : byte { Inscricao, Preparando, Contagem, Luta, Intervalo }

	/// <summary>O torneio em andamento. Um so por vez: a Terra e o Alem nunca coincidem na agenda.</summary>
	private sealed class TorneioVivo
	{
		public TipoDeTorneio Tipo;
		public PalcoDeTorneio Palco = new();
		public ZoneKey Zona;
		public Arena Arena;
		public FaseDoTorneio Fase;
		public long ComecouMs, PrazoMs;
		public string Rotulo = "";
		public Random Sorteio = new();

		public readonly Dictionary<string, string> Inscritos = new();   // assinatura -> nome
		public readonly Dictionary<string, long> Convites = new();      // assinatura -> prazo do convite (ms)
		public readonly HashSet<string> Recusaram = new();
		public Chave Chave = new();
		public readonly Dictionary<string, int> CorpoDoNpc = new();      // chave npc:N -> id do corpo
		public readonly List<int> Npcs = new();
		public readonly HashSet<int> Presos = new();
		public readonly Dictionary<int, Vec2> LugarDeEspera = new();
		public readonly Dictionary<int, bool> LetalAntes = new();

		public string ChaveA = "", ChaveB = "";
		public long AusenteDesdeA, AusenteDesdeB;
		public double LutaSegundos, ReengajarEm;
		public int Contagem;
		public bool AlguemVoa;
		public int LutasDisputadas;

		// (2026-10-27, o pedido 124e) QUEM SAIU DO TORNEIO com a chave montada -- pelo "Sair do torneio" ou por sair do jogo e nao voltar no
		// prazo do W.O. A vez dele e W.O. na hora (`ProximaLuta`), e ninguem o poe de volta na espera (`TerminarLuta`, `AoEntrarNoTorneio`).
		public readonly HashSet<string> Sairam = new();
		public readonly Dictionary<string, long> ForaDoJogoDesde = new();   // assinatura -> ms em que o corpo sumiu do mundo
	}

	// =====================================================================
	// BOOT E AGENDA
	// =====================================================================

	private void CarregarTorneio()
	{
		const string caminho = "res://Assets/Data/torneio.json";
		if (Godot.FileAccess.FileExists(caminho))
		{
			try { _torneioCfg = TorneioConfig.Ler(Godot.FileAccess.GetFileAsString(caminho)); }
			catch (Exception e) { GD.PushError($"[server] torneio.json ilegivel ({e.Message}) -- padroes do codigo"); _torneioCfg = new TorneioConfig(); }
		}
		else GD.PushWarning("[server] sem torneio.json -- os torneios usam os padroes do codigo");
		foreach (string p in _torneioCfg.Problemas()) GD.PushError($"[server] torneio.json: {p}");

		CarregarAgenda();
		GD.Print($"[server] torneios: Terra em {QuandoEm(_agenda.ProximoDaTerraMs)}, Outro Mundo "
			   + (_agenda.ProximoDoAlemMs > 0 ? $"em {QuandoEm(_agenda.ProximoDoAlemMs)}" : "depois do proximo da Terra")
			   + $" | {_torneioCfg.Vagas} vagas, inscricao {_torneioCfg.InscricaoSegundos:0} s, luta ate {_torneioCfg.LutaSegundosMax:0} s, "
			   + $"arenas {_torneioCfg.Terra.Arena} ({_torneioCfg.Terra.Zona}) e {_torneioCfg.Alem.Arena} ({_torneioCfg.Alem.Zona})");
	}

	/// <summary>
	/// A AGENDA DESTE MUNDO, do `torneio.json` da pasta de saves. Separada das manivelas de cima porque
	/// aquelas sao CONTEUDO (`res://Assets/Data/torneio.json`) e esta e MUNDO: a bancada da limpeza
	/// recarrega o mundo do disco (`RecarregarMundoDoDisco`) e nao tem por que reler o conteudo junto.
	///
	/// SEM ARQUIVO A MEMORIA FICA COMO ESTA. No boot ela esta zerada, e o primeiro torneio e marcado e
	/// gravado aqui; depois de um <see cref="ZerarTorneio"/> ela ja tem o primeiro marcado, e esta
	/// leitura nao grava por cima de nada.
	/// </summary>
	private void CarregarAgenda()
	{
		try
		{
			if (System.IO.File.Exists(CaminhoDaAgenda))
				_agenda = JsonSerializer.Deserialize<AgendaDeTorneios>(System.IO.File.ReadAllText(CaminhoDaAgenda),
					new JsonSerializerOptions { IncludeFields = true }) ?? new AgendaDeTorneios();
		}
		catch (Exception e) { GD.PushWarning($"[server] torneio.json (agenda) ilegivel: {e.Message}"); }

		bool mudou = false;
		if (!_agenda.DiasDoJogo)
		{
			MigrarAgendaPraDiasDoJogo();
			mudou = true;
		}
		if (_agenda.ProximoDaTerraMs == 0)
		{
			MarcarOPrimeiroDaTerra();
			mudou = true;
		}
		if (mudou) SalvarAgenda();
	}

	/// <summary>
	/// A AGENDA GRAVADA EM DIAS DE PAREDE PASSA PRA DIAS DO JOGO, uma vez, no boot (2026-10-17). A data nova e a da regra do
	/// <see cref="Reagendar"/>, ancorada no ultimo torneio da Terra que COMECOU -- o mundo do dono, com o proximo a 28,4 dias
	/// de parede, passa a te-lo 30 dias do jogo depois do ultimo. Sem torneio nenhum ainda (so o primeiro marcado), a ancora
	/// e agora com o `primeiroEmDias`. So ADIANTA: uma data marcada na mao (`trn_agenda`, em minutos) que ja fica antes do
	/// teto continua onde esta. Data que ja passou e "atrasado": comeca no proximo tique, como qualquer atraso.
	/// </summary>
	private void MigrarAgendaPraDiasDoJogo()
	{
		long agora = NowMs();
		long ancora = _agenda.UltimoDaTerraMs > 0 ? _agenda.UltimoDaTerraMs : agora;
		long tetoDaTerra = ancora + (long)((_agenda.UltimoDaTerraMs > 0 ? _torneioCfg.IntervaloDaTerraDias : _torneioCfg.PrimeiroDaTerraDias) * MsPorDia);
		long tetoDoAlem = ancora + (long)(_torneioCfg.AlemDepoisDaTerraDias * MsPorDia);
		long terraAntes = _agenda.ProximoDaTerraMs, alemAntes = _agenda.ProximoDoAlemMs;
		if (_agenda.ProximoDaTerraMs > 0) _agenda.ProximoDaTerraMs = Math.Min(_agenda.ProximoDaTerraMs, tetoDaTerra);
		if (_agenda.ProximoDoAlemMs > 0) _agenda.ProximoDoAlemMs = Math.Min(_agenda.ProximoDoAlemMs, tetoDoAlem);
		_agenda.DiasDoJogo = true;
		if (terraAntes > 0 || alemAntes > 0)
			GD.Print($"[server] torneios: a agenda gravada em dias de PAREDE passou pra dias do JOGO -- Terra a "
				   + $"{(terraAntes - agora) / 86_400_000.0:0.0} dia(s) de parede -> {QuandoEm(_agenda.ProximoDaTerraMs)}"
				   + (alemAntes > 0 ? $"; Outro Mundo a {(alemAntes - agora) / 86_400_000.0:0.0} dia(s) de parede -> {QuandoEm(_agenda.ProximoDoAlemMs)}" : ""));
	}

	/// <summary>
	/// O PRIMEIRO TORNEIO DA TERRA de um mundo: `primeiroEmDias` a contar de agora. Dali em diante cada
	/// torneio marca o seguinte ao COMECAR (assim um reinicio no meio nao o repete). Um mundo nasce de
	/// dois jeitos e os dois passam por aqui: o primeiro boot (<see cref="CarregarAgenda"/>) e a limpeza
	/// total (<see cref="ZerarTorneio"/>).
	/// </summary>
	private void MarcarOPrimeiroDaTerra() =>
		_agenda.ProximoDaTerraMs = NowMs() + (long)(_torneioCfg.PrimeiroDaTerraDias * MsPorDia);

	/// <summary>Quanto falta em DIAS DO JOGO (a unidade da agenda) e, entre parenteses, no relogio de parede -- a espera de verdade.</summary>
	private string QuandoEm(long ms)
	{
		long falta = ms - NowMs();
		if (falta < 0) return "atrasado (comeca no proximo tique)";
		double dias = falta / MsPorDia;
		string noJogo = dias >= 1 ? $"{dias:0.0} dia(s) do jogo" : $"{dias * 24:0.0} h do jogo";
		double horas = falta / 3_600_000.0;
		return noJogo + (horas >= 1 ? $" (~{horas:0.#} h reais)" : $" (~{falta / 60_000.0:0} min reais)");
	}

	private void SalvarAgenda()
	{
		if (_store == null) return;
		try
		{
			string tmp = CaminhoDaAgenda + ".tmp";
			System.IO.File.WriteAllText(tmp, JsonSerializer.Serialize(_agenda,
				new JsonSerializerOptions { IncludeFields = true, WriteIndented = true }));
			System.IO.File.Move(tmp, CaminhoDaAgenda, overwrite: true);
		}
		catch (Exception e) { GD.PushWarning($"[server] nao deu pra salvar torneio.json: {e.Message}"); }
	}

	/// <summary>
	/// ESTE MUNDO JA TEM DE TORNEIO ALGUMA COISA QUE UM PRIMEIRO BOOT NAO TERIA? E o contador do inscrito
	/// na limpeza total (`GameServer.Limpeza.cs`).
	///
	/// O primeiro boot so marca o primeiro Torneio da Terra. O resto -- o ultimo ja aberto, o do Outro
	/// Mundo a caminho, uma chave de pe -- so aparece quando um torneio COMECA (<see cref="Reagendar"/>).
	/// Uma data remarcada na mao (`trn_agenda terra N`) numa agenda virgem nao conta: continua sendo um
	/// mundo que nunca teve torneio, so com o primeiro noutro dia.
	/// </summary>
	private bool CalendarioDeTorneiosAndou =>
		_torneio != null || _agenda.UltimoDaTerraMs != 0 || _agenda.ProximoDoAlemMs != 0;

	/// <summary>
	/// O `Zerar` do inscrito na limpeza total: **o sistema volta ao primeiro boot** -- nenhum torneio em
	/// disputa, a agenda so com o PRIMEIRO Torneio da Terra marcado, e a faixa de lugares dos convidados
	/// no comeco.
	///
	/// ============================ O QUE SOBREVIVIA SEM ISTO ============================
	/// A vassoura apaga o `torneio.json`, e a memoria nao. O mundo "novo" seguia o calendario do antigo:
	/// o Torneio do Outro Mundo abria na data marcada por um torneio que aquele mundo nunca teve, e o
	/// primeiro <see cref="Reagendar"/> (ou `trn_agenda`) regravava o arquivo com o `UltimoDaTerraMs` do
	/// mundo apagado. E um torneio EM DISPUTA no instante da limpeza seguia de pe sem ninguem: quem
	/// entrasse no mundo novo durante as inscricoes era convidado pra ele, e uma chave ja montada era
	/// decidida luta a luta por dupla ausencia, anunciando os nomes de personagens que ja nao existem.
	/// ===================================================================================
	///
	/// O torneio vivo cai pelo <see cref="EncerrarTorneio"/> de producao, e nao por `_torneio = null`.
	/// Na limpeza de verdade os corpos ja sairam (`DerrubarTodoMundoParaALimpeza` esvazia `_players`) e
	/// ele nao acha ninguem pra soltar; mas a bancada chama este `Zerar` sozinho, com o mundo de pe, e
	/// ai sao os convidados e os presos da area de espera que nao podem ficar pra tras.
	///
	/// GRAVAR NAO E AQUI, pelo motivo do `ZerarSemente`: este e o passo 3 da limpeza e o disco so e
	/// varrido no passo 4. Quem grava a agenda do mundo novo e o `AdminLimparServidor`, depois da vassoura.
	/// </summary>
	private void ZerarTorneio()
	{
		if (_torneio != null) EncerrarTorneio(_torneio);
		_agenda = new AgendaDeTorneios { DiasDoJogo = true };
		MarcarOPrimeiroDaTerra();
		_lugarDoTorneio = PrimeiroLugarDoTorneio;
	}

	// --- ganchos de bancada ---------------------------------------------------
	internal TorneioConfig TorneioDeTeste { get => _torneioCfg; set => _torneioCfg = value; }
	internal AgendaDeTorneios AgendaDeTeste => _agenda;
	internal bool TorneioAtivo => _torneio != null || LigaEmCampo412;
	internal string FaseDoTorneioDeTeste => _torneio?.Fase.ToString() ?? "nenhum";
	/// <summary>A bancada ouve os retratos da chave mandados (pra quem, o que). Nula em producao.</summary>
	internal static List<(int Quem, ChaveNaTela Chave)>? EscutaDeChaves;
	internal string TipoDoTorneioDeTeste => _torneio?.Tipo.ToString() ?? "nenhum";
	internal Chave? ChaveDeTeste => _torneio?.Chave;
	internal int InscritosDeTeste => _torneio?.Inscritos.Count ?? 0;
	internal (int A, int B) LutadoresDeTeste => _torneio == null ? (0, 0) : (CorpoDaChave(_torneio.ChaveA)?.Id ?? 0, CorpoDaChave(_torneio.ChaveB)?.Id ?? 0);
	internal IReadOnlyCollection<int> PresosDeTeste => _torneio?.Presos ?? (IReadOnlyCollection<int>)Array.Empty<int>();
	internal IReadOnlyList<int> NpcsDoTorneioDeTeste => _torneio?.Npcs ?? (IReadOnlyList<int>)Array.Empty<int>();
	internal void RecarregarAgendaDeTeste()
	{
		_agenda = new AgendaDeTorneios();
		if (System.IO.File.Exists(CaminhoDaAgenda))
			_agenda = JsonSerializer.Deserialize<AgendaDeTorneios>(System.IO.File.ReadAllText(CaminhoDaAgenda),
				new JsonSerializerOptions { IncludeFields = true }) ?? new AgendaDeTorneios();
	}

	// =====================================================================
	// O TIQUE
	// =====================================================================

	private void TickDoTorneio(double dt)
	{
		// (2026-10-19) O TORNEIO DO CELL, o outro torneio da arena da Terra -- ver `GameServer.TorneioDoCell.cs`.
		TickDoTorneioDoCell(dt);
		JulgarLiga412();   // (2026-12-16, o pedido 412) Cruzar a linha vale mesmo entre dois pulsos de mundo.
		// (2026-10-27, os pedidos 128 e 129) os dois da vez e a trava da contagem -- antes do `return` de baixo: o torneio que acaba solta quem
		// estava travado
		AtualizarOsDaVez();
		if (_torneio == null)
		{
			long agora = NowMs();
			if (_agenda.ProximoDaTerraMs > 0 && agora >= _agenda.ProximoDaTerraMs) ComecarTorneio(TipoDeTorneio.Terra, "a agenda");
			else if (_agenda.ProximoDoAlemMs > 0 && agora >= _agenda.ProximoDoAlemMs) ComecarTorneio(TipoDeTorneio.Alem, "a agenda");
			return;
		}
		TorneioVivo t = _torneio;
		if (t.Fase != FaseDoTorneio.Inscricao) SegurarPresos(t);
		if (t.Fase != FaseDoTorneio.Inscricao) ConferirQuemSaiuDoJogo(t);   // (2026-10-27, o pedido 124e)
		if (t.Fase is FaseDoTorneio.Contagem or FaseDoTorneio.Luta) FecharAArena(t);   // (2026-10-27, o pedido 129)
		switch (t.Fase)
		{
			case FaseDoTorneio.Inscricao:
				if (NowMs() >= t.PrazoMs) FecharInscricoes(t);
				break;
			case FaseDoTorneio.Preparando:
			case FaseDoTorneio.Intervalo:
				if (NowMs() >= t.PrazoMs) ProximaLuta(t);
				break;
			case FaseDoTorneio.Contagem:
				if (ConferirAusencias(t)) break;
				if (NowMs() >= t.PrazoMs)
				{
					t.Contagem--;
					if (t.Contagem > 0) { DizerAosPresentes(t, $"{t.Contagem}..."); t.PrazoMs = NowMs() + 1000; }
					else ComecarALuta(t);
				}
				break;
			case FaseDoTorneio.Luta:
				t.LutaSegundos += dt;
				Juiz(t, dt);
				break;
		}
	}

	// =====================================================================
	// COMECO E INSCRICOES
	// =====================================================================

	private void ComecarTorneio(TipoDeTorneio tipo, string porQuem)
	{
		if (_torneio != null) return;
		// (2026-10-19) A ARENA DA TERRA E DO CELL enquanto o torneio dele dura: o de artes marciais espera (a agenda tenta de novo a cada
		// tique, e abre quando ela vagar). Ver `GameServer.TorneioDoCell.cs`.
		if (LigaEmCampo412) return;
		if (tipo == TipoDeTorneio.Terra && ArenaComOCell) return;
		PalcoDeTorneio palco = _torneioCfg.Palco(tipo);
		var zona = ZoneKey.Premade(palco.Zona);
		if (MapaDaZonaOuCatalogo(zona) == null)
		{
			GD.PushError($"[server] torneio: a zona '{palco.Zona}' nao tem mapa -- cancelado");
			Reagendar(tipo, NowMs());
			return;
		}
		long agora = NowMs();
		var t = new TorneioVivo
		{
			Tipo = tipo, Palco = palco, Zona = zona, Arena = palco.Arena,
			Fase = FaseDoTorneio.Inscricao, ComecouMs = agora,
			PrazoMs = agora + (long)(_torneioCfg.InscricaoSegundos * 1000),
			Rotulo = tipo == TipoDeTorneio.Alem ? "TORNEIO DO OUTRO MUNDO" : "TORNEIO",
			Sorteio = new Random(unchecked((int)(agora ^ (agora >> 32)))),
		};
		_torneio = t;

		// A AGENDA E MARCADA NO COMECO (ver o cabecalho): um reinicio no meio nao repete o torneio.
		Reagendar(tipo, agora);

		AnunciarTorneio(t, tipo == TipoDeTorneio.Alem
			? $"O Torneio de Artes Marciais DO OUTRO MUNDO abriu as inscricoes! Almas do alem: respondam ao convite. (fecha em {_torneioCfg.InscricaoSegundos / 60:0.#} min)"
			: $"O Torneio de Artes Marciais comecou as inscricoes! Jogadores na Terra: respondam ao convite. (fecha em {_torneioCfg.InscricaoSegundos / 60:0.#} min)");
		GD.Print($"[server] torneio: {t.Rotulo} aberto por {porQuem}");
		foreach (ServerPlayer p in Jogadores.ToList())
			if (Elegivel(p, tipo)) Convidar(t, p);
	}

	/// <summary>Marca o proximo da agenda a partir do comeco deste (e grava).</summary>
	private void Reagendar(TipoDeTorneio tipo, long comecouMs)
	{
		if (tipo == TipoDeTorneio.Terra)
		{
			_agenda.UltimoDaTerraMs = comecouMs;
			_agenda.ProximoDaTerraMs = comecouMs + (long)(_torneioCfg.IntervaloDaTerraDias * MsPorDia);
			_agenda.ProximoDoAlemMs = comecouMs + (long)(_torneioCfg.AlemDepoisDaTerraDias * MsPorDia);
		}
		else _agenda.ProximoDoAlemMs = 0;   // o proximo do Alem e o proximo da Terra quem marca
		SalvarAgenda();
	}

	/// <summary>`eligible`: Terra = vivo e na Terra; Alem = morto e no Outro Mundo (qualquer zona do alem), e solto do Inferno (<see cref="PresoPelaPena"/>).</summary>
	private bool Elegivel(ServerPlayer p, TipoDeTorneio tipo) =>
		EhJogador(p) && (tipo == TipoDeTorneio.Alem
			? p.Ficha.dead && Alem.EhOAlem(p.Zone) && !PresoPelaPena(p)
			: !p.Ficha.dead && string.Equals(p.Zone.Name, _torneioCfg.Terra.Zona, StringComparison.OrdinalIgnoreCase));

	/// <summary>`still_eligible` / `player_ok`: na Terra continua vivo; no Alem continua morto (reviveu = fora) e solto do Inferno.</summary>
	private bool AindaElegivel(ServerPlayer p, TipoDeTorneio tipo) =>
		tipo == TipoDeTorneio.Alem ? p.Ficha.dead && !PresoPelaPena(p) : !p.Ficha.dead;

	/// <summary>DEFEITO INJETADO (bancada `--torneioteste`, secao 4b): a pena no Inferno volta a nao barrar o torneio do Outro Mundo -- o jogo de antes de 2026-10-19. Falso em jogo.</summary>
	internal static bool PenaNaoBarraOTorneioDeTeste;

	/// <summary>
	/// (2026-10-19) QUEM CUMPRE PENA NO INFERNO NAO VAI AO TORNEIO -- o dono, perguntado: *"Nao pode"*. O Inferno conta como alem
	/// (`Alem.EhOAlem`), e o convite ia pro condenado: no fechamento o torneio o levava pra cadeira e a corrente da pena
	/// (`CumprirPenaNoInferno`, o `afterlife_alignment_check` do DM no laco de fichas, 5 vezes por segundo) o devolvia ao portao
	/// do Inferno, calada -- e de novo na hora da luta, que ele perdia por W.O. sem nunca ter pisado na arena. O DM tem o mesmo
	/// encontro: o `eligible` do ceu e so `M.dead` (`Tournament.dm:656`) e a corrente e `SkyNPCs.dm:235-236`.
	/// </summary>
	private bool PresoPelaPena(ServerPlayer p) =>
		!PenaNaoBarraOTorneioDeTeste && p.Ficha.hell_lockout_until != 0 && NowMs() < p.Ficha.hell_lockout_until;

	/// <summary>Os minutos de pena que faltam, arredondados pra cima de 1 -- a conta da frase do `OInfernoNaoDeixaSair`.</summary>
	private long MinutosDePena(ServerPlayer p) => Math.Max(1, (p.Ficha.hell_lockout_until - NowMs()) / 60_000);

	private void Convidar(TorneioVivo t, ServerPlayer p)
	{
		string chave = p.Assinatura;
		if (chave.Length == 0 || t.Convites.ContainsKey(chave) || t.Inscritos.ContainsKey(chave)) return;
		long prazo = Math.Min(t.PrazoMs, NowMs() + (long)(_torneioCfg.ConviteSegundos * 1000));
		t.Convites[chave] = prazo;
		int segundos = (int)Math.Max(1, (prazo - NowMs()) / 1000);
		MandarAvisoDoTorneio(p, 1, t.Tipo, segundos, t.Tipo == TipoDeTorneio.Alem
			? "O TORNEIO DO OUTRO MUNDO vai comecar! So os mortos podem lutar."
			: "O TORNEIO DE ARTES MARCIAIS vai comecar! Lutas 1v1 ate a final.");
		Avisar(p, $"{t.Rotulo}: convite recebido -- premios {_torneioCfg.Premio1:N0} / {_torneioCfg.Premio2:N0} / {_torneioCfg.Premio3:N0} zeni. "
				+ "Responda no painel (Participar / Recusar) ou pelos verbos da aba Other.");
	}

	private void MandarAvisoDoTorneio(ServerPlayer p, byte aviso, TipoDeTorneio tipo, int segundos, string titulo)
	{
		var w = Protocol.Begin(Protocol.S2C.Torneio);
		w.Put(aviso);
		w.Put((byte)tipo);
		w.Put(segundos);
		w.Put(titulo);
		p.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>Os verbos: `trn_participar`, `trn_recusar`, `trn_status`; e os de admin `trn_iniciar terra|alem`, `trn_cancelar`.</summary>
	private bool ComandoDeTorneio(ServerPlayer pl, string cmd, string arg)
	{
		switch (cmd)
		{
			case "trn_participar": Inscrever(pl); return true;
			case "trn_recusar": Recusar(pl); return true;
			case "trn_sair": SairDoTorneio(pl); return true;   // (2026-10-27, o pedido 124e)
			case "trn_status": Avisar(pl, SituacaoDoTorneio()); return true;
			case "trn_iniciar":
				if (!EhAdmin(pl)) { Avisar(pl, "isso e coisa de administrador."); return true; }
				if (_torneio != null) { Avisar(pl, $"ja ha um torneio em andamento ({_torneio.Rotulo}, {_torneio.Fase})."); return true; }
				ComecarTorneio(string.Equals(arg, "alem", StringComparison.OrdinalIgnoreCase) ? TipoDeTorneio.Alem : TipoDeTorneio.Terra, $"o admin {pl.Name}");
				Avisar(pl, "torneio iniciado na marra.");
				return true;
			case "trn_cancelar":
				if (!EhAdmin(pl)) { Avisar(pl, "isso e coisa de administrador."); return true; }
				if (_torneio == null) { Avisar(pl, "nao ha torneio rolando."); return true; }
				AnunciarTorneio(_torneio, _torneio.Tipo == TipoDeTorneio.Alem ? "O torneio foi CANCELADO pelo proprio Enma!" : "O torneio foi CANCELADO pela organizacao!");
				EncerrarTorneio(_torneio);
				return true;

			// OS TRES DE TESTAR EM JOGO (dono, 2026-09-07: "verbs pra adm que permita eu forcar torneios
			// etc pra eu poder testar ingame"): pular a espera da fase, marcar a agenda pra daqui a
			// pouco, e inscrever alguem sem o clique dele. Todos passam pelos MESMOS caminhos que o
			// relogio e o jogador usam -- nao ha um "modo teste" do torneio.
			case "trn_avancar":
				if (!EhAdmin(pl)) { Avisar(pl, "isso e coisa de administrador."); return true; }
				if (_torneio is not { } vivo) { Avisar(pl, "nao ha torneio rolando."); return true; }
				AvancarTorneio(vivo, pl);
				return true;
			case "trn_agenda":
				if (!EhAdmin(pl)) { Avisar(pl, "isso e coisa de administrador."); return true; }
				AgendarTorneio(pl, arg);
				return true;
			case "trn_chave":
				if (_torneio is { } comChave && comChave.Fase != FaseDoTorneio.Inscricao) MandarChave(comChave, pl, 1);
				else Avisar(pl, "nao ha chave montada agora.");
				return true;
			case "trn_inscrever":
				if (!EhAdmin(pl)) { Avisar(pl, "isso e coisa de administrador."); return true; }
				if (PorNome(arg) is not { } outro) { Avisar(pl, "marque alguem antes (ou de o nome dele)."); return true; }
				Inscrever(outro);
				if (outro != pl) Avisar(pl, $"{outro.Name}: inscricao pedida em nome dele (a resposta foi pra ele).");
				return true;
			default: return false;
		}
	}

	/// <summary>
	/// PULAR A ESPERA DA FASE ATUAL (admin, `trn_avancar`) -- pra testar em jogo sem esperar os 150 s
	/// de inscricao, os 5 da contagem, os 10 do intervalo ou os 240 de uma luta. Cada fase pula pelo
	/// MESMO caminho que o relogio usaria: o prazo vai pro passado e o `TickDoTorneio` faz o resto.
	/// A luta e a excecao -- ela nao tem prazo, tem juiz --, entao acaba como acabaria com o tempo
	/// esgotado: por pontos, vence quem tem mais vida.
	/// </summary>
	private void AvancarTorneio(TorneioVivo t, ServerPlayer adm)
	{
		switch (t.Fase)
		{
			case FaseDoTorneio.Inscricao:
				AnunciarTorneio(t, "As inscricoes foram ENCERRADAS pela organizacao!");
				FecharInscricoes(t);
				break;
			case FaseDoTorneio.Preparando:
			case FaseDoTorneio.Intervalo:
				t.PrazoMs = NowMs();
				break;
			case FaseDoTorneio.Contagem:
				t.Contagem = 1;
				t.PrazoMs = NowMs();
				break;
			case FaseDoTorneio.Luta:
				ServerPlayer? a = CorpoDaChave(t.ChaveA), b = CorpoDaChave(t.ChaveB);
				double vidaA = a?.Ficha.HP ?? 0, vidaB = b?.Ficha.HP ?? 0;
				DizerAosPresentes(t, "A organizacao ENCERRA a luta! Os juizes decidem por pontos...");
				// (2026-11-26, o pedido 258) O RESULTADO VAI PRO SERVIDOR INTEIRO (`AnunciarTorneio`): era "encerrada pelo admin". Fica a
				// "organizacao" da linha de cima -- o jogador nao le que um admin agiu.
				TerminarLuta(t, vidaA >= vidaB ? t.ChaveA : t.ChaveB, "encerrada pela organizacao: decide a vida");
				break;
		}
		Avisar(adm, $"torneio adiantado: {t.Rotulo}, fase {t.Fase}.");
	}

	/// <summary>
	/// A AGENDA NA MARRA (admin, `trn_agenda`): sem argumento mostra; `terra N` ou `alem N` marcam o
	/// proximo pra daqui a N minutos -- e o CAMINHO AUTOMATICO quem abre (o `TickDoTorneio`), com o
	/// convite e tudo, que e o que se quer testar em jogo. Gravado no `torneio.json` como qualquer
	/// agenda: sobrevive ao reinicio.
	/// </summary>
	private void AgendarTorneio(ServerPlayer adm, string arg)
	{
		string[] partes = arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		if (partes.Length >= 2 && double.TryParse(partes[1], System.Globalization.NumberStyles.Float,
			System.Globalization.CultureInfo.InvariantCulture, out double minutos) && minutos >= 0)
		{
			bool alem = string.Equals(partes[0], "alem", StringComparison.OrdinalIgnoreCase);
			long quando = NowMs() + (long)(minutos * 60_000);
			if (alem) _agenda.ProximoDoAlemMs = quando; else _agenda.ProximoDaTerraMs = quando;
			SalvarAgenda();
			Avisar(adm, $"agenda: {(alem ? "Outro Mundo" : "Terra")} marcado pra daqui a {minutos:0.#} min.");
		}
		Avisar(adm, $"agenda: Terra {Daqui(_agenda.ProximoDaTerraMs)}; Outro Mundo {Daqui(_agenda.ProximoDoAlemMs)}"
				 + (_torneio != null ? $"; agora: {_torneio.Rotulo} em {_torneio.Fase}." : "; nenhum torneio rolando."));
	}

	private string Daqui(long ms)
	{
		if (ms <= 0) return "sem data";
		double s = (ms - NowMs()) / 1000.0;
		if (s <= 0) return "agora";
		// (2026-12-06, o pedido 303) "seg" e "horas", e nao "s" e "h": o "em 45 s" nao tinha palavra de 3 letras pro tradutor achar o molde
		// (`Tradutor.PesoMinimo`), e a agenda saia em portugues pra quem joga em ingles
		if (s < 120) return $"em {s:0} seg";
		if (s < 7200) return $"em {s / 60:0} min";
		if (s < 172_800) return $"em {s / 3600:0.#} horas";
		return $"em {s / 86_400:0.#} dias";
	}

	private void Inscrever(ServerPlayer pl)
	{
		if (_torneio is not { } t || t.Fase != FaseDoTorneio.Inscricao)
		{
			Avisar(pl, _torneio == null ? "nao ha torneio com inscricoes abertas." : "as inscricoes do torneio ja fecharam.");
			return;
		}
		string chave = pl.Assinatura;
		if (chave.Length == 0 || !EhJogador(pl)) return;
		if (t.Inscritos.ContainsKey(chave)) { Avisar(pl, "voce ja esta inscrito."); return; }
		if (!Elegivel(pl, t.Tipo))
		{
			Avisar(pl, t.Tipo != TipoDeTorneio.Alem ? "so quem esta vivo e na Terra pode se inscrever."
				: PresoPelaPena(pl) ? $"as correntes do Inferno nao te soltam pro torneio: a sua pena ainda tem {MinutosDePena(pl)} minuto(s)."
				: "so os mortos do Outro Mundo podem se inscrever.");
			return;
		}
		if (t.Inscritos.Count >= _torneioCfg.Vagas) { Avisar(pl, $"as {_torneioCfg.Vagas} vagas do torneio ja foram preenchidas!"); return; }
		t.Inscritos[chave] = pl.NomeVisto;
		t.Convites.Remove(chave);
		MandarAvisoDoTorneio(pl, 2, t.Tipo, 0, "");
		Avisar(pl, "Inscricao confirmada! Voce sera levado a arena quando o torneio comecar.");
		AnunciarTorneio(t, $"{pl.NomeVisto} se inscreveu! ({t.Inscritos.Count}/{_torneioCfg.Vagas})");
	}

	/// <summary>
	/// RECUSAR O CONVITE, OU DESISTIR DA INSCRICAO -- e so enquanto as inscricoes estao ABERTAS, como o
	/// <see cref="Inscrever"/>: no DM a resposta ao convite que chega depois ouve *"As inscricoes do torneio ja
	/// fecharam."* (`Tournament.dm:378-380`), e la nem existe desistir depois de inscrito. Sem a fase, um
	/// inscrito mandava `trn_recusar` com a chave montada: o mundo ouvia "desistiu da inscricao" e ele lia "voce
	/// fica de fora", continuando na chave, travado na area de espera.
	/// </summary>
	private void Recusar(ServerPlayer pl)
	{
		if (_torneio is not { } t || (t.Fase != FaseDoTorneio.Inscricao && !RecusaEmQualquerFaseDeTeste))
		{
			Avisar(pl, _torneio == null ? "nao ha torneio com inscricoes abertas." : "as inscricoes do torneio ja fecharam.");
			return;
		}
		string chave = pl.Assinatura;
		if (t.Inscritos.Remove(chave, out string? inscrito)) AnunciarTorneio(t, $"{inscrito} desistiu da inscricao. ({t.Inscritos.Count}/{_torneioCfg.Vagas})");
		t.Convites.Remove(chave);
		t.Recusaram.Add(chave);
		MandarAvisoDoTorneio(pl, 2, t.Tipo, 0, "");
		Avisar(pl, "voce fica de fora do torneio desta vez.");
	}

	/// <summary>
	/// (2026-10-27, o pedido 124e) O "SAIR DO TORNEIO" (`trn_sair`, menu P > Other). O documento de um jogador: *"Please let me leave
	/// tournaments please I tried leaving the game and everything and those bastards kept me hostage for 30 minutes"* -- e a escolha do
	/// dono, "Botao + sair do jogo". Nas inscricoes e a recusa de sempre; com a chave montada, quem esta nela sai LIVRE da espera, e a vez
	/// dele (a luta de agora, ou a que viria) e W.O. O eliminado, que esperava preso o fim do torneio, tambem sai por aqui.
	/// </summary>
	private void SairDoTorneio(ServerPlayer pl)
	{
		if (_torneio is not { } t) { Avisar(pl, "nao ha torneio rolando."); return; }
		if (t.Fase == FaseDoTorneio.Inscricao) { Recusar(pl); return; }
		string chave = pl.Assinatura;
		if (chave.Length == 0 || t.Chave.Quem(chave) == null) { Avisar(pl, "voce nao esta neste torneio."); return; }
		if (t.Sairam.Contains(chave)) { Avisar(pl, "voce ja saiu deste torneio."); return; }
		bool naDisputa = !t.Chave.Eliminado(chave);
		TirarDoTorneio(t, chave, naDisputa ? $"{t.Chave.NomeDe(chave)} saiu do torneio: a vez dele e W.O." : null);
		Soltar(t, pl);
		Avisar(pl, naDisputa ? "voce saiu do torneio: esta livre, e a sua vez conta como W.O." : "voce saiu do torneio: esta livre.");
	}

	/// <summary>
	/// (2026-10-27, o pedido 124e) TIRA ALGUEM DO TORNEIO com a chave montada: a luta de agora, se for dele, acaba em W.O. pro outro; a vez
	/// que ainda viria vira W.O. na hora (`ProximaLuta`); e o corpo, se esta no mundo, sai livre da espera. `anuncio` nulo = sem anuncio
	/// (o eliminado que vai embora nao mexe na chave de ninguem).
	/// </summary>
	private void TirarDoTorneio(TorneioVivo t, string chave, string? anuncio)
	{
		if (!t.Sairam.Add(chave)) return;
		t.ForaDoJogoDesde.Remove(chave);
		if (anuncio != null) AnunciarTorneio(t, anuncio);
		if (t.Fase is FaseDoTorneio.Contagem or FaseDoTorneio.Luta && (chave == t.ChaveA || chave == t.ChaveB))
			TerminarLuta(t, chave == t.ChaveA ? t.ChaveB : t.ChaveA, "W.O.");
		if (CorpoDaChave(chave) is { } corpo) Soltar(t, corpo);
	}

	/// <summary>
	/// (2026-10-27, o pedido 124e) QUEM SAI DO JOGO E NAO VOLTA NO PRAZO DO W.O. ESTA FORA DO TORNEIO DE VEZ. Antes o corpo que voltava,
	/// mesmo meia hora depois, era posto de novo na espera (`AoEntrarNoTorneio`). Quem volta dentro do prazo segue como antes; e os dois da
	/// luta de agora ficam com o W.O. dela (`ConferirAusencias`) -- depois dela, se ainda nao voltaram, caem aqui.
	/// </summary>
	private void ConferirQuemSaiuDoJogo(TorneioVivo t)
	{
		long agora = NowMs();
		long limite = (long)(_torneioCfg.WoSegundos * 1000);
		bool emLuta = t.Fase is FaseDoTorneio.Contagem or FaseDoTorneio.Luta;
		foreach (Competidor c in t.Chave.Competidores)
		{
			if (c.Npc || t.Sairam.Contains(c.Chave)) continue;
			if (emLuta && (c.Chave == t.ChaveA || c.Chave == t.ChaveB)) continue;
			if (CorpoDaChave(c.Chave) != null) { t.ForaDoJogoDesde.Remove(c.Chave); continue; }
			if (!t.ForaDoJogoDesde.TryGetValue(c.Chave, out long desde)) { t.ForaDoJogoDesde[c.Chave] = agora; continue; }
			if (agora - desde >= limite)
				TirarDoTorneio(t, c.Chave, t.Chave.Eliminado(c.Chave) ? null
					: $"{c.Nome} saiu do jogo e nao voltou a tempo: esta fora do torneio (a vez dele e W.O.).");
		}
	}

	/// <summary>
	/// (2026-10-27, o pedido 124e) A VIDA COM QUE DOIS NPCs ENTRAM NUMA LUTA DO TORNEIO: um quarto. O documento de um jogador: *"add a check
	/// for if the fight is between two npc characters and set their health to like 1/4th"* -- a chave de 32 andava meia hora com quem
	/// espera preso. A luta com alguem de fora dos NPCs (o `Competidor.Npc` da chave) segue com a vida cheia.
	/// </summary>
	private const double VidaDaLutaEntreNpcs = 0.25;

	private void PorAVidaEm(ServerPlayer c, double fracao)
	{
		foreach (BodyPart membro in c.Combate.Corpo.Partes)
			if (!membro.Decepado) membro.Vida = membro.VidaMax * fracao;
		c.Combate.SincronizarVida();
		MandarFicha(c);
	}

	private string SituacaoDoTorneio()
	{
		if (_torneio is not { } t)
		{
			return $"nenhum torneio agora. Terra em {QuandoEm(_agenda.ProximoDaTerraMs)}"
				 + (_agenda.ProximoDoAlemMs > 0 ? $"; Outro Mundo em {QuandoEm(_agenda.ProximoDoAlemMs)}." : ".");
		}
		return t.Fase switch
		{
			FaseDoTorneio.Inscricao => $"{t.Rotulo}: inscricoes abertas ({t.Inscritos.Count}/{_torneioCfg.Vagas}), fecham em {(t.PrazoMs - NowMs()) / 1000} s.",
			FaseDoTorneio.Luta => $"{t.Rotulo}: {t.Chave.RodadaDeAgora?.Nome} -- {t.Chave.NomeDe(t.ChaveA)} x {t.Chave.NomeDe(t.ChaveB)} ({t.LutaSegundos:0} s). Chave: {t.Chave.Resumo()}",
			_ => $"{t.Rotulo}: {t.Fase}. Chave: {t.Chave.Resumo()}",
		};
	}

	/// <summary>
	/// FECHA AS INSCRICOES: corta quem sumiu, preenche com NPC, sorteia a chave e leva todo mundo
	/// pra area de espera, travado. O `trn_run` do DM, passos 1 a 3.
	/// </summary>
	private void FecharInscricoes(TorneioVivo t)
	{
		var validos = new List<ServerPlayer>();
		foreach ((string chave, _) in t.Inscritos.ToList())
		{
			ServerPlayer? p = CorpoDaAssinatura(chave);
			if (p == null || !AindaElegivel(p, t.Tipo))
			{
				t.Inscritos.Remove(chave);
				// QUEM FOI JULGADO PRO INFERNO DEPOIS DE SE INSCREVER sai da chave sabendo por que (os outros cortes sao o morto que
				// reviveu e o que saiu do jogo, e esses ja sabem).
				if (p != null && PresoPelaPena(p)) Avisar(p, $"{t.Rotulo}: a sua pena no Inferno te tirou da chave -- as correntes nao soltam ninguem pro torneio.");
				continue;
			}
			validos.Add(p);
		}
		foreach (ServerPlayer p in Jogadores.ToList())
			if (t.Convites.ContainsKey(p.Assinatura)) MandarAvisoDoTorneio(p, 2, t.Tipo, 0, "");
		t.Convites.Clear();

		if (validos.Count == 0)
		{
			AnunciarTorneio(t, "Nenhum lutador se inscreveu... o torneio deste mes foi CANCELADO.");
			EncerrarTorneio(t);
			return;
		}

		// A MEDIA DE BP DOS INSCRITOS (expressedBP, como o DM) manda no poder dos NPCs.
		double media = Math.Max(validos.Average(p => Finito(p.Ficha.expressedBP)), _torneioCfg.NpcBpPiso);
		t.AlguemVoa = validos.Any(PodeVoar);

		// (2026-12-24, o pedido 484) QUEM SE INSCREVEU E VAI DE CARONA numa fusao sai do bolso pra cadeira, e ela se desfaz ("um dos dois foi levado").
		// Desfeita ANTES da chave, cada um entra com o nome do corpo com que luta: os dois entravam com o da fusao, "Gogeta VS Gogeta".
		foreach (ServerPlayer p in validos)
			if (p.NomeDaCarona.Length > 0 && FusaoDe(p.Id) is { } f) Separar(f, "um dos dois foi levado");
		var competidores = new List<Competidor>();
		foreach (ServerPlayer p in validos) competidores.Add(new Competidor { Chave = p.Assinatura, Nome = p.NomeVisto, Npc = false });
		while (competidores.Count < _torneioCfg.Vagas)
		{
			ServerPlayer? npc = NascerLutador(t, media);
			if (npc == null) break;
			string chave = $"npc:{npc.Id}";
			t.CorpoDoNpc[chave] = npc.Id;
			t.Npcs.Add(npc.Id);
			competidores.Add(new Competidor { Chave = chave, Nome = npc.Name, Npc = true });
		}
		t.Chave = Chave.Montar(competidores, t.Sorteio);

		AnunciarTorneio(t, $"As inscricoes fecharam! {validos.Count} jogador(es) e {t.Npcs.Count} convidado(s) disputam o titulo!");
		Rodada? primeira = t.Chave.RodadaDeAgora;
		if (primeira != null)
			DizerAosPresentes(t, $"Chaveamento ({primeira.Nome}): " + string.Join(", ", t.Chave.Competidores.Select(c => c.Nome)));

		foreach (Competidor c in t.Chave.Competidores)
			if (CorpoDaChave(c.Chave) is { } corpo) Segurar(t, corpo);

		t.Fase = FaseDoTorneio.Preparando;
		t.PrazoMs = NowMs() + (long)(Math.Max(1, _torneioCfg.IntervaloSegundos) * 1000);
		MandarChaveATodos(t);   // "ao comecar um torneio o jogo deveria colocar na minha tela o chaveamento"
	}

	// =====================================================================
	// O CHAVEAMENTO NA TELA (`S2C.Chave`) -- dono, 2026-09-07
	// =====================================================================
	/// <summary>
	/// O RETRATO DA CHAVE PRA UMA PESSOA. Indices no lugar de assinaturas (ver `ChaveNaTela`); a
	/// "minha chave" e a posicao da assinatura dela na lista; quem luta agora vai por id de CORPO,
	/// que e o que a camera do espectador consegue achar no cliente.
	/// </summary>
	private ChaveNaTela MontarChaveNaTela(TorneioVivo t, ServerPlayer p, byte aviso)
	{
		Chave k = t.Chave;
		var indice = new Dictionary<string, short>(StringComparer.Ordinal);
		var c = new ChaveNaTela
		{
			Aviso = aviso, Tipo = (byte)t.Tipo, Fase = (byte)t.Fase,
			RodadaAtual = (byte)Math.Min(k.RodadaAtual, 255), Centro = t.Arena.Centro,
		};
		for (int i = 0; i < k.Competidores.Count && i < 255; i++)
		{
			indice[k.Competidores[i].Chave] = (short)i;
			c.Competidores.Add((k.Competidores[i].Nome, k.Competidores[i].Npc));
		}
		short Idx(string chave) => chave.Length > 0 && indice.TryGetValue(chave, out short i) ? i : (short)-1;
		foreach (Rodada r in k.Rodadas)
			c.Rodadas.Add((r.Nome, r.Lutas.Select(l => (Idx(l.A), Idx(l.B), Idx(l.Vencedor))).ToList()));
		c.MinhaChave = Idx(p.Assinatura);
		c.CorpoA = CorpoDaChave(t.ChaveA)?.Id ?? 0;
		c.CorpoB = CorpoDaChave(t.ChaveB)?.Id ?? 0;
		return c;
	}

	private void MandarChave(TorneioVivo t, ServerPlayer p, byte aviso)
	{
		ChaveNaTela c = MontarChaveNaTela(t, p, aviso);
		EscutaDeChaves?.Add((p.Id, c));
		var w = Protocol.Begin(Protocol.S2C.Chave);
		c.Escrever(w);
		p.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>
	/// PRA TODO MUNDO QUE TEM O QUE VER: quem esta na zona do torneio (participante ou plateia -- e o
	/// canto "Assistir torneio" que nasce disto) e todo participante onde quer que esteja.
	/// </summary>
	private void MandarChaveATodos(TorneioVivo t, byte aviso = 1)
	{
		foreach (ServerPlayer p in Jogadores.ToList())
			if (p.Zone.Hash == t.Zona.Hash || t.Chave.Quem(p.Assinatura) != null) MandarChave(t, p, aviso);
	}

	/// <summary>
	/// O NPC LUTADOR (`trn_spawn_fighter`): nasce pelo funil do molde, ganha o BP da media x sorteio,
	/// o perfil de voo (so se algum inscrito voa) e, no Outro Mundo, nasce MORTO de pe com aureola.
	/// </summary>
	private ServerPlayer? NascerLutador(TorneioVivo t, double mediaDeBp)
	{
		Vec2 onde = PontoDaRoda(t);   // o `spawn_filler` nasce no `rest_turf`; quem o senta e o `Segurar`
		ServerPlayer? npc = NascerNpc(_torneioCfg.MoldeDoNpc, t.Zona, onde, ++_lugarDoTorneio);
		if (npc == null) return null;

		double pct = t.Sorteio.Next(_torneioCfg.NpcBpMinPct, _torneioCfg.NpcBpMaxPct + 1) / 100.0;
		npc.Ficha.BP = Math.Max(Math.Round(mediaDeBp * pct), _torneioCfg.NpcBpPiso);
		npc.Ficha.Statify();
		npc.Ficha.PowerLevel();
		npc.Ficha.Ki = npc.Ficha.MaxKi;
		npc.Ficha.stamina = npc.Ficha.maxstamina;
		npc.Ficha.HP = 100;
		npc.SigAtributos = "";

		bool voa = t.AlguemVoa && t.Sorteio.NextDouble() < _rotina.ChanceDeVoarNoTorneio;
		if (voa)
		{
			npc.Livro.Dar(SkillDoKi);
			npc.Niveis.Por(SkillDoKi, MaestriaQueDestravaVoo);
		}
		npc.Perfil = new PerfilDeCombate(Voa: voa, UsaKi: true);
		npc.Arena = t.Arena;

		if (t.Tipo == TipoDeTorneio.Alem)
		{
			// NASCE MORTO, de pe e com aureola: e o que todo participante do torneio celeste e.
			npc.Ficha.dead = true;
			npc.MorteJaViajou = true;
			npc.RelogioDaMorte = long.MaxValue;
		}
		GD.Print($"[server] torneio: lutador '{npc.Name}' ({npc.Race}) BP {npc.Ficha.BP:N0} ({pct * 100:0}% da media {mediaDeBp:N0}), perfil {npc.Perfil}");
		return npc;
	}

	// =====================================================================
	// A AREA DE ESPERA (`apply_hold` / `release_hold` / `rest_turf`)
	// =====================================================================

	/// <summary>DEFEITO INJETADO (bancada `--torneioteste`, Outro Mundo): a espera ignora as cadeiras -- a roda sorteada de antes de 2026-10-17. Falso em jogo.</summary>
	internal static bool EsperaSemCadeiraDeTeste;

	/// <summary>
	/// `rest_place`: onde quem nao luta espera. No palco com CADEIRAS (o do ceu, `seats`) senta na PRIMEIRA livre da lista, na
	/// ordem do DM; sem cadeira livre -- ou no palco sem elas, o da Terra -- vai pra roda (<see cref="PontoDaRoda"/>).
	///
	/// LIVRE E A CADEIRA QUE NENHUM CORPO DO TORNEIO RECEBEU. O DM olhava quem estava EM CIMA dela na hora (`for(var/mob/O in T)`)
	/// e sentava de novo a cada volta de luta; aqui cada corpo guarda o lugar dele o torneio inteiro (`LugarDeEspera`), entao o
	/// lutador volta pra MESMA cadeira, e uma alma que passe por cima nao a toma. Quem saiu do jogo a devolve: o jogador que reloga
	/// volta noutro corpo, e o lugar do corpo velho ficaria preso.
	/// </summary>
	private Vec2 PontoDeEspera(TorneioVivo t)
	{
		ZoneCollision? mapa = MapaDaZonaOuCatalogo(t.Zona);
		if (!EsperaSemCadeiraDeTeste)
			foreach (Cadeira c in t.Palco.Cadeiras)
			{
				if (mapa != null && !mapa.ServeDeChao(c.X, c.Y)) continue;
				bool tomada = false;
				foreach ((int id, Vec2 lugar) in t.LugarDeEspera)
					if (_players.ContainsKey(id) && CelulaDe(lugar) == (c.X, c.Y)) { tomada = true; break; }
				if (!tomada) return c.Lugar;
			}
		return PontoDaRoda(t);
	}

	private static (int X, int Y) CelulaDe(Vec2 p) =>
		((int)MathF.Floor(p.X / ZoneCollision.TileSize), (int)MathF.Floor(p.Y / ZoneCollision.TileSize));

	/// <summary>`rest_turf`: uma celula livre na BEIRADA (2 a 5 celulas fora do retangulo), 40 tentativas. E onde o NPC nasce, e onde espera quem nao tem cadeira.</summary>
	private Vec2 PontoDaRoda(TorneioVivo t)
	{
		ZoneCollision? mapa = MapaDaZonaOuCatalogo(t.Zona);
		Arena a = t.Arena;
		for (int tentativa = 0; tentativa < 40; tentativa++)
		{
			int cx, cy;
			switch (t.Sorteio.Next(4))
			{
				case 0: cx = t.Sorteio.Next(a.X1, a.X2 + 1); cy = a.Y1 - t.Sorteio.Next(2, 6); break;   // norte (y menor)
				case 1: cx = t.Sorteio.Next(a.X1, a.X2 + 1); cy = a.Y2 + t.Sorteio.Next(2, 6); break;   // sul
				case 2: cx = a.X2 + t.Sorteio.Next(2, 6); cy = t.Sorteio.Next(a.Y1, a.Y2 + 1); break;   // leste
				default: cx = a.X1 - t.Sorteio.Next(2, 6); cy = t.Sorteio.Next(a.Y1, a.Y2 + 1); break;  // oeste
			}
			if (mapa == null || mapa.ServeDeChao(cx, cy)) return new Vec2(cx + 0.5f, cy + 0.5f) * ZoneCollision.TileSize;
		}
		Vec2 acima = new((a.X1 + a.X2 + 1) * ZoneCollision.TileSize / 2f, (a.Y1 - 3) * ZoneCollision.TileSize + ZoneCollision.TileSize / 2f);
		return mapa?.PontoLivrePerto(acima) ?? acima;
	}

	/// <summary>`fighter_spot`: frente a frente na linha do centro, de 3 a 10 celulas do meio, sempre DENTRO.</summary>
	private Vec2 PontoDoLutador(TorneioVivo t, int lado)
	{
		ZoneCollision? mapa = MapaDaZonaOuCatalogo(t.Zona);
		Arena a = t.Arena;
		int acx = (a.X1 + a.X2) / 2, acy = (a.Y1 + a.Y2) / 2;
		for (int off = 3; off <= 10; off++)
		{
			int tx = lado == 1 ? acx - off : acx + off;
			if (tx < a.X1 + 1 || tx > a.X2 - 1) break;
			if (mapa == null || !mapa.BlockedCell(tx, acy)) return new Vec2(tx + 0.5f, acy + 0.5f) * ZoneCollision.TileSize;
		}
		return new Vec2(acx + 0.5f, acy + 0.5f) * ZoneCollision.TileSize;
	}

	private void Segurar(TorneioVivo t, ServerPlayer corpo)
	{
		if (!t.LugarDeEspera.TryGetValue(corpo.Id, out Vec2 lugar))
		{
			lugar = PontoDeEspera(t);
			t.LugarDeEspera[corpo.Id] = lugar;
		}
		bool novo = t.Presos.Add(corpo.Id);
		Transportar(corpo, t.Zona, lugar);
		// SENTADO, OLHANDO PRO PALCO (o `M.dir = S[3]` do `rest_place`): toda volta pra cadeira vira o corpo pra arena -- o do jogador
		// tambem, pelo olhar cravado (`S2C.Olhar`); parado, ele vira pra onde quiser depois.
		(int cx, int cy) = CelulaDe(lugar);
		if (t.Palco.CadeiraEm(cx, cy) is { } cadeira) CravarOlhar(corpo, cadeira.OlharPara(t.Arena));
		corpo.Combate.Carencia = CarenciaDeEspera;
		// NO CHAO E QUIETO (o `move = 0` do `apply_hold`, `Tournament.dm:331`): quem espera nao sobe --
		// um `QuerSubir` velho, de um cerebro que parou de pensar, era o `TickDoVoo` subindo sozinho
		// ate o teto -- e quem chegou voando desce e pousa.
		corpo.QuerSubir = false;
		corpo.QuerDescer = corpo.Altitude > 0f;
		corpo.Moving = false;
		if (EhJogador(corpo))
		{
			// A TRAVA DE INPUT VAI PRO CLIENTE como efeito (`LocalPlayer.PorQueNaoAnda` a le): sem isto o
			// cliente previa o passo, o servidor recusava, e o dono via o boneco "teleportando de volta".
			// Sempre, e nao so no `novo`: quem reloga chega com o cliente limpo.
			MandarEfeito(corpo, "torneio_espera", -1);
			if (novo) Avisar(corpo, "voce esta na AREA DE ESPERA do torneio: imovel e intocavel ate a sua vez. Use Assistir torneio (canto inferior esquerdo) -- e, pra ir embora, Sair do torneio (menu P > Other).");
		}
	}

	private void Soltar(TorneioVivo t, ServerPlayer corpo)
	{
		if (!t.Presos.Remove(corpo.Id)) return;
		if (corpo.Combate.Carencia >= CarenciaDeEspera) corpo.Combate.Carencia = 0;
		corpo.QuerDescer = false;
		if (EhJogador(corpo)) MandarEfeito(corpo, "torneio_espera", 0);
	}

	/// <summary>
	/// A RE-TRAVA de cada tique (o `hold_watch`): o jogador travado e ancorado no lugar de espera
	/// (o cliente que anda recebe correcao) e continua intocavel; o NPC travado nem e ticado.
	/// </summary>
	private void SegurarPresos(TorneioVivo t)
	{
		foreach (int id in t.Presos.ToList())
		{
			if (!_players.TryGetValue(id, out ServerPlayer? c)) { t.Presos.Remove(id); continue; }
			if (c.Combate.Carencia < CarenciaDeEspera) c.Combate.Carencia = CarenciaDeEspera;
			if (c.Altitude > 0f) { c.QuerSubir = false; c.QuerDescer = true; }   // quem espera fica no chao
			if (!EhJogador(c)) continue;
			if (t.LugarDeEspera.TryGetValue(id, out Vec2 lugar) && c.Zone.Hash == t.Zona.Hash) Ancorar(c, lugar);
		}
	}

	private void Transportar(ServerPlayer c, ZoneKey zona, Vec2 pos)
	{
		ParadoPraViagem(c);
		if (c.Zone.Hash != zona.Hash) { MoveToZone(c.Id, zona, pos); return; }

		// NINGUEM LEVA UM RAIO NA MAO PRO OUTRO LADO DA ARENA (2026-10-07). O `MoveToZone` ali em cima ja solta
		// a disputa e o raio (e explica por que); o transporte dentro da MESMA zona nao soltava. Um lutador
		// chamado pra area de espera ainda alimentando um feixe -- o que acabou de vencer por nocaute, o que
		// estava numa disputa quando o tempo da luta estourou -- ia embora e a cauda ia junto (ela e a mao do
		// dono), com a cabeca ficando onde estava: um feixe atravessando a arena, e uma disputa correndo com
		// um dos dois em outro lugar.
		SoltarDoEmbateDeKi(c.Id);
		SoltarDoRaio(c.Id);

		if (!EhJogador(c)) c.Pos = pos;
		else if (TransporteComJanelaCurtaDeTeste) CravarPosicao(c, pos);
		else CravarPosicao(c, pos, JanelaDoTransporteMs);
		c.Moving = false;
	}

	/// <summary>DEFEITO INJETADO (bancada `--torneioteste`, secao 4): o transporte volta a deixar no corpo o embalo da luta.</summary>
	internal static bool TransporteLevaOEmbaloDeTeste;

	/// <summary>DEFEITO INJETADO (bancada `--torneioteste`, secao 4c): o transporte volta a abrir so o meio segundo de correcao esperada de todo salto -- o jogo de antes de 2026-10-19. Falso em jogo.</summary>
	internal static bool TransporteComJanelaCurtaDeTeste;

	/// <summary>
	/// (2026-10-19) POR QUANTO TEMPO OS PACOTES VELHOS DE QUEM O TORNEIO MUDOU DE LUGAR NAO OPINAM: a contagem inteira e mais um
	/// segundo. O dono: *"alguns jogadores relataram spawnar na hora de lutar na arena, fora da arena"* -- *"perto da arena mas fora
	/// da area dela, perdendo automaticamente ao iniciar a luta"*.
	///
	/// O `CravarPosicao` padrao abre meio segundo, o tamanho de um salto por gesto proprio. Ate a correcao chegar, o cliente segue
	/// mandando a posicao da CADEIRA, 30 vezes por segundo, e cada pacote que chega depois do meio segundo e julgado como PASSO: o
	/// corpo e arrastado de volta pra cadeira no passo de caminhada (`MoveRules.ValidateStep`, o "pedido longe e arrastado"). Com o
	/// cliente atrasado mais de meio segundo (ping alto, um engasgo), a contagem leva o lutador de volta pro lado de fora -- e no palco
	/// do ceu as cadeiras ficam a 2 celulas da linha e os pontos de luta a 4-5 dela: o juiz o acha fora no primeiro tique do "COMECEM!"
	/// e e RING-OUT. Na Terra o ponto fica a mais de 24 celulas da linha, e o mesmo arrasto pediria quase 4 s de atraso.
	///
	/// Dentro da janela o pedido LONGE do corpo e pacote velho e nao move nada; o passo perto continua valendo (quem quiser andar na
	/// contagem anda, como no DM, que solta os dois antes dela -- `Tournament.dm:495-496`).
	/// </summary>
	private long JanelaDoTransporteMs => (long)(Math.Max(0, _torneioCfg.ContagemSegundos) * 1000) + 1000;

	/// <summary>
	/// (2026-10-17) QUEM E POSTO NA ESPERA (OU NA ARENA) CHEGA PARADO E SOLTO. O censo da `--torneioteste` achou o que a foto do
	/// dono mostrava -- gente da roda DENTRO da arena, e gente longe dela: o golpe que decidiu a luta ainda carregava o perdedor (o
	/// arremesso anda 2 tiles por tique ate o prazo, `TickDoEmpurrao`), e o transporte so trocava a posicao. O corpo saia voando do
	/// lugar de espera -- de volta pra arena, se o golpe empurrava pro meio. Saem junto as outras tres coisas que escrevem a
	/// posicao de um corpo: o agarrao (quem segura carrega quem e segurado), o feixe que o arrastava e o Zanzo Clash (que
	/// reposiciona os dois a cada cruzamento). Vale pras duas pontas do transporte: a mesma zona e a troca de zona.
	/// </summary>
	private void ParadoPraViagem(ServerPlayer c)
	{
		if (TransporteLevaOEmbaloDeTeste) return;
		c.TiquesDeVoo = 0;
		c.VooNoTique = 0;
		c.ForcaDoVoo = 0;
		c.ArremessadoNoAr = false;
		c.ArrastoRestante = 0;
		if (_projeteis.TryGetValue(c.Zone.Hash, out List<Projetil>? tiros))
			foreach (Projetil p in tiros)
				if (p.Arrastando == c.Id) p.Arrastando = 0;
		if (c.AgarradoPorId != 0 && CorpoNaMinhaZona(c, c.AgarradoPorId) is { } quemSegura) Soltar(quemSegura, MotivoDaSoltura.Tecla);
		if (c.AgarrandoId != 0) Soltar(c, MotivoDaSoltura.Tecla);
		SoltarDoEmbate(c.Id);
		// E O TIRO DA LUTA QUE ACABOU SAI JUNTO -- a limpeza da troca de zona (`LimparProjeteisDeUmDono`). O feixe do fim da luta
		// seguia voando pela arena, e cortado por um corpo (o "FEIXE CORTADO" do log) a parte de la virava um tiro NOVO do dono ja
		// preso, no meio da contagem da luta seguinte -- um tiro de fora da vez, contado pelo censo da `--torneioteste`.
		LimparProjeteisDeUmDono(c.Id, c.Zone.Hash);
	}

	internal bool PresoNoTorneio(int id) => _torneio?.Presos.Contains(id) == true;

	/// <summary>DEFEITO INJETADO (bancada `--torneioteste`, secao 4): o lutador da vez volta a agir na contagem -- so o preso fica parado.</summary>
	internal static bool ContagemSoltaDeTeste;

	/// <summary>DEFEITO INJETADO (bancada `--torneioteste`, secao 4): o povo volta a passear pelo palco no meio do torneio.</summary>
	internal static bool PovoNoPalcoDeTeste;

	// (2026-12-18, o pedido 441) A borda ja faz parte do piso. As cadeiras da primeira fileira ficam fora dele.
	// Preservar a folga do publico na Terra. A margem nao participa do julgamento.
	private static Arena PisoDoPalco(TorneioVivo t)
	{
		Arena a = t.Arena;
		return t.Tipo == TipoDeTorneio.Alem ? a : new Arena(a.X1 - 1, a.Y1 - 1, a.X2 + 1, a.Y2 + 1);
	}

	/// <summary>
	/// (2026-10-17) COM TORNEIO NO AR, O PALCO E SO DOS DOIS DA VEZ -- o passeio de um habitante da zona dele, corrigido. As almas
	/// do Outro Mundo (o povoamento de 2026-10-16) andavam pela arena celeste no meio das lutas; no DM o alem nao tinha povo, e o
	/// caso nao existia. Dentro do piso do palco (a arena e a borda, <see cref="PisoDoPalco"/>), o rumo e o do lado mais perto (ele
	/// sai); fora dele, o passo que entraria fica parado -- a rotina ve o corpo barrado e escolhe outro rumo. Quem e do torneio nao
	/// passa por aqui (o lutador tem a propria trava).
	/// </summary>
	private Ordem ForaDoPalcoDoTorneio(ServerPlayer npc, Ordem o)
	{
		if (PovoNoPalcoDeTeste || _torneio is not { } t || npc.Zone.Hash != t.Zona.Hash || t.Npcs.Contains(npc.Id)) return o;
		Arena a = PisoDoPalco(t);
		const int T = ZoneCollision.TileSize;
		int cx = (int)MathF.Floor(npc.Pos.X / T), cy = (int)MathF.Floor((npc.Pos.Y + MoveRules.FeetOffsetY) / T);
		if (a.Contem(cx, cy))
		{
			// O LADO MAIS PERTO: a borda de menor distancia, e o rumo reto pra ela.
			(int folga, Vec2 rumo)[] lados = [(cx - a.X1, new Vec2(-1, 0)), (a.X2 - cx, new Vec2(1, 0)), (cy - a.Y1, new Vec2(0, -1)), (a.Y2 - cy, new Vec2(0, 1))];
			Vec2 saida = lados.MinBy(l => l.folga).rumo;
			return o with { Rumo = saida, Olhar = saida };
		}
		return a.ContemEm(npc.Pos + o.Rumo * (T * 0.5f)) ? o with { Rumo = Vec2.Zero } : o;
	}

	/// <summary>
	/// (2026-10-17) ESTE CORPO E DO TORNEIO E NAO TEM COM QUEM LUTAR AGORA: preso na espera, ou um NPC dos dois da vez antes do
	/// "COMECEM!" (o oponente so e dado no `Engajar`). E o `tourney_lock` do DM: o lutador de torneio so encara o oponente designado
	/// (`foundTarget`, `NPCAI.dm:120`) e, sem ele, fica parado no lugar (`lostTarget`, `:144-152`) -- e o reflexo do feixe mora DENTRO
	/// do `npc_combat_action`, que comeca com `if(!target) return` (`:369-378`). O dono viu as duas metades: a roda de espera
	/// gritando "Onda de Ki!!" e, na foto da bancada, o lutador da vez atirando na contagem e saindo da arena antes de a luta comecar.
	/// Quem pergunta: o reflexo (`TickDoContraFeixe`) e o ramo do habitante (`TicarUmCorpo`).
	/// </summary>
	internal bool ForaDaVezNoTorneio(ServerPlayer npc) =>
		(_torneio is { } t && (t.Presos.Contains(npc.Id)
			|| (!ContagemSoltaDeTeste && t.Npcs.Contains(npc.Id) && npc.Papel is { PresaDoRoteiro: 0 })))
		|| CellForaDaVez(npc);   // (2026-10-19) e o Cell do torneio dele, entre as lutas -- ver `GameServer.TorneioDoCell.cs`

	// =====================================================================
	// (2026-10-27) OS PEDIDOS 128 E 129 -- a contagem trava o jogador da vez, e a arena e so dos dois
	// =====================================================================

	/// <summary>
	/// OS DOIS DA VEZ, da contagem ao fim da luta (0 = ninguem): os corpos de `ChaveA` e `ChaveB`, achados uma vez por tique (o
	/// `CorpoDaChave` varre o mundo) e em toda troca de fase. Quem le: a trava da contagem, a arena fechada e o gancho de quem bate.
	/// </summary>
	private int _lutadorDaVezA, _lutadorDaVezB;

	/// <summary>
	/// (2026-10-27, o pedido 128) OS JOGADORES TRAVADOS PELA CONTAGEM agora -- o espelho do efeito `torneio_contagem` que cada um recebeu
	/// (<see cref="AtualizarOsDaVez"/> manda e tira).
	/// </summary>
	private readonly HashSet<int> _travadosNaContagem = [];

	/// <summary>
	/// (2026-10-27, o pedido 128) ESTE JOGADOR ESTA NA CONTAGEM DA LUTA DELE? O dono: *"faça com q player tb n consiga se mover nem nada quando
	/// tiver na contagem do torneio no inicio da luta"*. O NPC da vez ja ficava parado ate o "COMECEM!" (<see cref="ForaDaVezNoTorneio"/>); o
	/// jogador andava, batia e atirava -- o DM solta os dois ANTES da contagem (`Tournament.dm:495-496`). Agora o jogador da vez fica como quem
	/// espera a vez: o passo e recusado no funil de vetor (`PodeMexerOCorpo`), os comandos de corpo morrem no despacho (soco, guarda, carga,
	/// tecnica, transformacao, Zanzoken, atividade -- `ComandoDeCorpo`), nem sobe nem desce (`AplicarInput`), e o cliente, avisado pelo efeito
	/// `torneio_contagem`, nem tenta (`LocalPlayer.PorQueNaoAnda`). Os verbos passam: a chave, o "Sair do torneio".
	/// </summary>
	internal bool NaContagemDoTorneio(ServerPlayer pl) => _travadosNaContagem.Contains(pl.Id) || ContagemLiga412(pl);

	/// <summary>DEFEITO INJETADO (bancada `--torneioteste`, secoes 4c e 4d): a contagem volta a nao travar o jogador da vez -- o jogo de antes do pedido 128.</summary>
	internal static bool ContagemDoJogadorSoltaDeTeste;

	/// <summary>
	/// OS DOIS DA VEZ, e quem deve estar travado pela contagem agora -- com o efeito pro cliente de quem entrou e de quem saiu. A cada tique e em
	/// toda troca de fase: qualquer saida da contagem (o "COMECEM!", um W.O., o torneio cancelado ou premiado) solta, sem linha pra lembrar.
	/// </summary>
	private void AtualizarOsDaVez()
	{
		bool emLuta = _torneio is { Fase: FaseDoTorneio.Contagem or FaseDoTorneio.Luta };
		if (!emLuta && _lutadorDaVezA == 0 && _lutadorDaVezB == 0 && _travadosNaContagem.Count == 0) return;   // quase todo tique: nada
		_lutadorDaVezA = emLuta ? CorpoDaChave(_torneio!.ChaveA)?.Id ?? 0 : 0;
		_lutadorDaVezB = emLuta ? CorpoDaChave(_torneio!.ChaveB)?.Id ?? 0 : 0;

		bool contagem = !ContagemDoJogadorSoltaDeTeste && _torneio is { Fase: FaseDoTorneio.Contagem };
		bool Trava(int id) => contagem && id != 0 && _players.TryGetValue(id, out ServerPlayer? c) && EhJogador(c);
		foreach (int id in _travadosNaContagem.ToList())
			if (!(id == _lutadorDaVezA && Trava(id)) && !(id == _lutadorDaVezB && Trava(id)))
			{
				_travadosNaContagem.Remove(id);
				if (_players.TryGetValue(id, out ServerPlayer? solto)) MandarEfeito(solto, "torneio_contagem", 0);
			}
		foreach (int id in new[] { _lutadorDaVezA, _lutadorDaVezB })
			if (Trava(id) && _travadosNaContagem.Add(id) && _players.TryGetValue(id, out ServerPlayer? preso))
			{
				MandarEfeito(preso, "torneio_contagem", -1);
				preso.Moving = false;
				preso.QuerSubir = preso.QuerDescer = false;
			}
	}

	/// <summary>DEFEITO INJETADO (bancada `--torneioteste`, secao 4d): a arena volta a ser de todo mundo durante a luta -- o jogo de antes do pedido 129.</summary>
	internal static bool ArenaAbertaDeTeste;

	/// <summary>
	/// (2026-10-27, o pedido 129) A ARENA E SO DOS DOIS DA VEZ, da contagem ao fim da luta -- o dono: *"n permita jogadores de fora entrarem na
	/// arena ou conseguir bater nos participantes da luta"*. O JOGADOR de fora que esta nela (andou, voou, saltou ou teleportou pra dentro) e posto
	/// pra fora pelo lado mais perto, avisado: o `EsvaziarAArena` do torneio do Cell, no torneio de artes marciais. O preso da espera fica na
	/// cadeira dele; o cadaver fica onde caiu.
	/// </summary>
	private void FecharAArena(TorneioVivo t)
	{
		if (ArenaAbertaDeTeste) return;
		List<ServerPlayer>? fora = null;
		foreach (ServerPlayer p in ZoneList(t.Zona.Hash))
			if (p.Id != _lutadorDaVezA && p.Id != _lutadorDaVezB && EhJogador(p) && !EhCadaver(p) && !t.Presos.Contains(p.Id) && t.Arena.ContemEm(p.Pos)
				&& !HospedeEscondido(p))   // (2026-12-24, o pedido 483) o hospede anda com o Neo Tuffle que luta
				(fora ??= []).Add(p);
		if (fora == null) return;
		foreach (ServerPlayer p in fora)
		{
			Avisar(p, "A arena é só dos dois que lutam agora.");
			Transportar(p, t.Zona, PontoForaDaArena(t, p.Pos));
		}
	}

	/// <summary>
	/// PRA FORA DA ARENA, pelo lado mais perto de onde o corpo esta: tres celulas alem da beirada, na mesma linha (ou coluna), num chao que serve.
	/// Sem chao ali, o ponto livre mais perto. (A conta do `PontoForaDaArena` do torneio do Cell.)
	/// </summary>
	private Vec2 PontoForaDaArena(TorneioVivo t, Vec2 de)
	{
		ZoneCollision? mapa = MapaDaZonaOuCatalogo(t.Zona);
		Arena a = t.Arena;
		int cx = Math.Clamp((int)MathF.Floor(de.X / ZoneCollision.TileSize), a.X1, a.X2);
		int cy = Math.Clamp((int)MathF.Floor((de.Y + MoveRules.FeetOffsetY) / ZoneCollision.TileSize), a.Y1, a.Y2);
		var lados = new List<(int Dist, int X, int Y)>
		{
			(cx - a.X1, a.X1 - 3, cy), (a.X2 - cx, a.X2 + 3, cy), (cy - a.Y1, cx, a.Y1 - 3), (a.Y2 - cy, cx, a.Y2 + 3),
		};
		lados.Sort((p, q) => p.Dist.CompareTo(q.Dist));
		foreach ((_, int x, int y) in lados)
			if (mapa == null || mapa.ServeDeChao(x, y)) return new Vec2(x + 0.5f, y + 0.5f) * ZoneCollision.TileSize;
		Vec2 alvo = new Vec2(lados[0].X + 0.5f, lados[0].Y + 0.5f) * ZoneCollision.TileSize;
		return mapa?.PontoLivrePerto(alvo) ?? alvo;
	}

	/// <summary>
	/// (2026-10-27, o pedido 129) QUEM BATE E UM JOGADOR DE FORA DA LUTA, E O ALVO E UM DOS DOIS DA VEZ? Da contagem ao fim da luta o lutador da vez
	/// so apanha do adversario: o soco, o tiro, o feixe e a tecnica de um jogador de fora passam sem efeito. Quem pergunta e o gancho
	/// `CombatState.BarraQuemBate` de todo corpo (`PrepararCombate`), lido pelo `IntocavelPara` de quem sabe quem bate. "Jogadores de fora" e a
	/// letra do dono: o NPC de fora (o companheiro, o clone, um monstro) nao entra.
	/// </summary>
	internal bool ForaDaLutaDoTorneio(ServerPlayer alvo, CombatState atacante)
	{
		if (BarrarNaLiga412(alvo, atacante)) return true;
		if (ArenaAbertaDeTeste || alvo.Id == 0 || (alvo.Id != _lutadorDaVezA && alvo.Id != _lutadorDaVezB)) return false;
		int adversario = alvo.Id == _lutadorDaVezA ? _lutadorDaVezB : _lutadorDaVezA;
		if (_players.TryGetValue(adversario, out ServerPlayer? ele) && ReferenceEquals(ele.Combate, atacante)) return false;
		foreach (ServerPlayer p in ZoneList(alvo.Zone.Hash))
			if (ReferenceEquals(p.Combate, atacante)) return EhJogador(p);
		return false;
	}

	// =====================================================================
	// AS LUTAS (`run_match`)
	// =====================================================================

	// `CorpoDaAssinatura(sig)` mora em `GameServer.Mestre.cs`: o mesmo crivo (pessoa + assinatura) que o discipulado usa.

	private ServerPlayer? CorpoDaChave(string chave)
	{
		if (_torneio is not { } t || chave.Length == 0) return null;
		if (t.CorpoDoNpc.TryGetValue(chave, out int id)) return _players.TryGetValue(id, out ServerPlayer? npc) ? npc : null;
		return CorpoDaAssinatura(chave);
	}

	/// <summary>`fighter_ok`: existe, esta no palco e continua na condicao do torneio (vivo / morto de pe).</summary>
	private bool LutadorOk(TorneioVivo t, ServerPlayer? c)
	{
		if (c == null || c.Zone.Hash != t.Zona.Hash) return false;
		if (t.Tipo == TipoDeTorneio.Alem) return c.Ficha.dead && c.MortoDePe;
		return !c.Ficha.dead;
	}

	private void ProximaLuta(TorneioVivo t)
	{
		Luta? l = t.Chave.LutaAtual;
		if (l == null) { Premiar(t); return; }
		if (l.B.Length == 0)
		{
			// Passa sem lutar (chave impar). O resultado ja esta escrito; so anunciar e seguir.
			DizerAosPresentes(t, $"{t.Chave.NomeDe(l.A)} avanca sem lutar (chave incompleta).");
			t.Chave.Registrar(l.A, l.Como);
			ProximaLuta(t);
			return;
		}
		// (2026-10-27, o pedido 124e) A VEZ DE QUEM SAIU DO TORNEIO e W.O. na hora, sem contagem nem prazo de ausencia. Os dois sairam: o
		// primeiro da chave avanca, como na dupla ausencia (`ConferirAusencias`).
		if (t.Sairam.Contains(l.A) || t.Sairam.Contains(l.B))
		{
			string vencedor = t.Sairam.Contains(l.A) && !t.Sairam.Contains(l.B) ? l.B : l.A;
			string perdedor = vencedor == l.A ? l.B : l.A;
			t.Chave.Registrar(vencedor, "W.O.");
			AnunciarTorneio(t, $"{t.Chave.NomeDe(vencedor)} vence {t.Chave.NomeDe(perdedor)} por W.O.: o adversario saiu do torneio.");
			ProximaLuta(t);
			return;
		}
		t.ChaveA = l.A; t.ChaveB = l.B;
		t.AusenteDesdeA = 0; t.AusenteDesdeB = 0;
		t.LutaSegundos = 0;
		ServerPlayer? a = CorpoDaChave(l.A), b = CorpoDaChave(l.B);
		foreach ((ServerPlayer? c, int lado) in new[] { (a, 1), (b, 2) })
		{
			if (c == null) continue;
			Soltar(t, c);
			CurarPraLuta(c);
			Transportar(c, t.Zona, PontoDoLutador(t, lado));
			c.Facing = lado == 1 ? Facing.East : Facing.West;
			if (EhJogador(c)) { t.LetalAntes[c.Id] = c.Combate.Letal; c.Combate.Letal = false; }
			if (c.Arena == null && !EhJogador(c)) c.Arena = t.Arena;
		}
		// (2026-10-27, o pedido 124e) NPC CONTRA NPC entra com 1/4 da vida -- ver `VidaDaLutaEntreNpcs`
		if (t.Chave.Quem(l.A) is { Npc: true } && t.Chave.Quem(l.B) is { Npc: true })
			foreach (ServerPlayer? c in new[] { a, b })
				if (c != null) PorAVidaEm(c, VidaDaLutaEntreNpcs);
		AnunciarTorneio(t, $"{t.Chave.RodadaDeAgora?.Nome} - luta {t.LutasDisputadas + 1}: {t.Chave.NomeDe(l.A)} VS {t.Chave.NomeDe(l.B)}!");
		t.Contagem = (int)Math.Ceiling(_torneioCfg.ContagemSegundos);
		t.Fase = FaseDoTorneio.Contagem;
		AtualizarOsDaVez();   // (2026-10-27, o pedido 128) a trava da contagem ja neste tique
		MandarChaveATodos(t);   // quem luta agora (`CorpoA`/`CorpoB`) mudou: o canto e a camera precisam saber
		if (t.Contagem <= 0) { ComecarALuta(t); return; }
		DizerAosPresentes(t, $"{t.Contagem}...");
		t.PrazoMs = NowMs() + 1000;
	}

	private void ComecarALuta(TorneioVivo t)
	{
		t.Fase = FaseDoTorneio.Luta;
		AtualizarOsDaVez();   // (2026-10-27, o pedido 128) o "COMECEM!" solta a trava da contagem na hora
		MandarChaveATodos(t);
		t.LutaSegundos = 0;
		t.ReengajarEm = 0;
		DizerAosPresentes(t, "COMECEM!");
		Engajar(t);
	}

	/// <summary>`tourney_engage`: o NPC recebe o oponente como presa IMPOSTA (a mesma do roteiro de chefe).</summary>
	private void Engajar(TorneioVivo t)
	{
		ServerPlayer? a = CorpoDaChave(t.ChaveA), b = CorpoDaChave(t.ChaveB);
		if (a?.Papel != null && b != null) a.Papel.PresaDoRoteiro = b.Id;
		if (b?.Papel != null && a != null) b.Papel.PresaDoRoteiro = a.Id;
	}

	private static void Desengajar(ServerPlayer? c)
	{
		if (c?.Papel != null) c.Papel.PresaDoRoteiro = 0;
	}

	/// <summary>
	/// O W.O.: quem sumiu (deslogou, saiu do palco, morreu na Terra, reviveu no Alem) tem `woSegundos`
	/// pra voltar; os dois sumidos por esse prazo = o primeiro avanca (`run_match`). Devolve true se a
	/// luta acabou por ausencia.
	/// </summary>
	private bool ConferirAusencias(TorneioVivo t)
	{
		long agora = NowMs();
		long limite = (long)(_torneioCfg.WoSegundos * 1000);
		bool aOk = LutadorOk(t, CorpoDaChave(t.ChaveA)), bOk = LutadorOk(t, CorpoDaChave(t.ChaveB));
		t.AusenteDesdeA = aOk ? 0 : t.AusenteDesdeA == 0 ? agora : t.AusenteDesdeA;
		t.AusenteDesdeB = bOk ? 0 : t.AusenteDesdeB == 0 ? agora : t.AusenteDesdeB;
		bool aFora = !aOk && agora - t.AusenteDesdeA >= limite;
		bool bFora = !bOk && agora - t.AusenteDesdeB >= limite;
		if (aFora && bFora) { TerminarLuta(t, t.ChaveA, "dupla ausencia: o primeiro da chave avanca"); return true; }
		if (aFora) { TerminarLuta(t, t.ChaveB, "W.O."); return true; }
		if (bFora) { TerminarLuta(t, t.ChaveA, "W.O."); return true; }
		return false;
	}

	/// <summary>O MONITOR DA LUTA: ausencia, nocaute, ring-out, tempo. A cada tique, na ordem do DM.</summary>
	private void Juiz(TorneioVivo t, double dt)
	{
		if (ConferirAusencias(t)) return;
		ServerPlayer? a = CorpoDaChave(t.ChaveA), b = CorpoDaChave(t.ChaveB);
		if (a == null || b == null) return;   // ausente dentro do prazo: a luta espera

		if (a.Ficha.KO && b.Ficha.KO) { TerminarLuta(t, a.Ficha.HP >= b.Ficha.HP ? t.ChaveA : t.ChaveB, "nocaute duplo: decide a vida"); return; }
		if (a.Ficha.KO) { TerminarLuta(t, t.ChaveB, "nocaute"); return; }
		if (b.Ficha.KO) { TerminarLuta(t, t.ChaveA, "nocaute"); return; }

		// RING-OUT: fora do retangulo SEM voar = derrota na hora (`!A.flight && !in_arena(A)`).
		// (2026-12-24, o pedido 484) com o nome da chave, que e o da frase do fim da luta
		void RingOut(string quem, string vence) { DizerAosPresentes(t, $"{t.Chave.NomeDe(quem)} pisou fora da arena! RING-OUT!"); TerminarLuta(t, vence, "ring-out"); }
		if (t.Arena.PisouFora(a.Pos, a.Voando)) { RingOut(t.ChaveA, t.ChaveB); return; }
		if (t.Arena.PisouFora(b.Pos, b.Voando)) { RingOut(t.ChaveB, t.ChaveA); return; }

		if (t.LutaSegundos >= _torneioCfg.LutaSegundosMax)
		{
			DizerAosPresentes(t, "TEMPO ESGOTADO! Os juizes decidem por pontos...");
			TerminarLuta(t, a.Ficha.HP >= b.Ficha.HP ? t.ChaveA : t.ChaveB, "tempo esgotado: decide a vida");
			return;
		}

		// RE-ENGAJA o NPC que perdeu o alvo, a cada ~3 s (o `t % 30 == 0` do DM).
		t.ReengajarEm -= dt;
		if (t.ReengajarEm <= 0) { t.ReengajarEm = 3; Engajar(t); }
	}

	// =====================================================================
	// O XINGAMENTO DA ARENA (2026-10-25)
	// =====================================================================
	/// <summary>
	/// QUEM FOI CHAMADO DE COVARDE NUMA LUTA DE ARENA, e ate quando vale (relogio real, ms) -- o dono: *"se for IA vs IA a q ta voando
	/// ao ser xingada volta pra arena e luta sem voar"*. Quem marca e o cerebro de quem xingou (`Comando.ChamouDeCovarde`, no tique da
	/// IA); quem le e a percepcao da IA xingada (`Percepcao.ChamadoDeCovarde`). Vale a luta inteira (o teto dela e o
	/// <see cref="XingamentoDuraMs"/>), e o fim da luta o apaga (<see cref="TerminarLuta"/>). Jogador xingado so le a frase.
	/// </summary>
	private readonly Dictionary<int, long> _xingadosDeCovarde = [];

	/// <summary>Quanto vale o xingamento: a luta mais longa do torneio (os 240 s do `torneio.json`), com folga.</summary>
	private const long XingamentoDuraMs = 300_000;

	private void MarcarComoCovarde(ServerPlayer quem) => _xingadosDeCovarde[quem.Id] = NowMs() + XingamentoDuraMs;

	private bool FoiChamadoDeCovarde(ServerPlayer quem) => _xingadosDeCovarde.TryGetValue(quem.Id, out long ate) && NowMs() < ate;

	private void TerminarLuta(TorneioVivo t, string vencedor, string como)
	{
		string perdedor = vencedor == t.ChaveA ? t.ChaveB : t.ChaveA;
		t.Chave.Registrar(vencedor, como);
		t.LutasDisputadas++;
		AnunciarTorneio(t, $"{t.Chave.NomeDe(vencedor)} vence a luta contra {t.Chave.NomeDe(perdedor)} ({como})!");

		foreach (string chave in new[] { t.ChaveA, t.ChaveB })
		{
			ServerPlayer? c = CorpoDaChave(chave);
			if (c == null) continue;
			_xingadosDeCovarde.Remove(c.Id);   // (2026-10-25) o xingamento e desta luta: a proxima comeca do zero
			Desengajar(c);
			if (!EhJogador(c) && c.Voando) AlternarVoo(c);   // `tourney_standdown`: pousa, o voo era ferramenta da luta
			if (EhJogador(c) && t.LetalAntes.Remove(c.Id, out bool letal)) c.Combate.Letal = letal;
			if (t.Sairam.Contains(chave)) { Soltar(t, c); continue; }   // (2026-10-27, o pedido 124e) quem saiu do torneio nao volta pra espera
			if (!LutadorOk(t, c)) continue;
			CurarPraLuta(c);
			Segurar(t, c);
			if (chave == perdedor && EhJogador(c))
				Avisar(c, "voce foi ELIMINADO! Aguarde o encerramento na area de espera (imovel e intocavel) -- ou use Sair do torneio (menu P > Other) pra ir embora.");
		}
		t.ChaveA = ""; t.ChaveB = "";
		t.Fase = FaseDoTorneio.Intervalo;
		t.PrazoMs = NowMs() + (long)(_torneioCfg.IntervaloSegundos * 1000);
		MandarChaveATodos(t);   // o resultado entra no retrato
	}

	/// <summary>`trn_heal`: levanta do nocaute, membros nao decepados inteiros, Ki e folego cheios.</summary>
	private void CurarPraLuta(ServerPlayer c)
	{
		if (c.Ficha.KO) c.Combate.Levantar();
		foreach (BodyPart membro in c.Combate.Corpo.Partes)
			if (!membro.Decepado) membro.Vida = membro.VidaMax;
		c.Combate.SincronizarVida();
		c.Combate.Stun = 0;
		c.Ficha.Ki = c.Ficha.MaxKi;
		c.Ficha.stamina = c.Ficha.maxstamina;
		c.SigAtributos = "";
		MandarFicha(c);
	}

	// =====================================================================
	// PREMIACAO E FIM
	// =====================================================================

	private void Premiar(TorneioVivo t)
	{
		Chave k = t.Chave;
		if (k.Campeao.Length > 0) AnunciarTorneio(t, $"O CAMPEAO do {t.Rotulo} e... {k.NomeDe(k.Campeao)}!!!");
		foreach ((string chave, int lugar, string titulo) in new[] { (k.Campeao, 1, "CAMPEAO"), (k.Vice, 2, "vice-campeao"), (k.Terceiro, 3, "3o lugar") })
		{
			if (chave.Length == 0) continue;
			double premio = _torneioCfg.Premio(lugar);
			AnunciarTorneio(t, $"{k.NomeDe(chave)} ({titulo}) leva {premio:N0} zeni!");
			ServerPlayer? p = CorpoDaAssinatura(chave);
			if (p == null) continue;   // NPC, ou jogador que sumiu: o `if (M.client)` do `award`
			if (lugar == 1) CampeaoClassico412(p, t.Rotulo, k.NomeDe(chave));
			p.Ficha.Zeni += premio;
			Avisar(p, $"Voce recebeu {premio:N0} zeni de premio do torneio!");
			if (lugar == 1 && t.Tipo == TipoDeTorneio.Alem && _torneioCfg.CampeaoDoAlemRevive && p.Ficha.dead)
			{
				Avisar(p, "Enma Daioh carimba a sua ficha: o campeao do Outro Mundo volta a terra dos vivos!");
				Renascer(p);
			}
			MandarFicha(p);
			Persistir(p);
		}
		EncerrarTorneio(t);
	}

	/// <summary>`cleanup`: solta todo mundo, remove os NPCs, e o torneio deixa de existir.</summary>
	private void EncerrarTorneio(TorneioVivo t)
	{
		MandarChaveATodos(t, 2);   // fecha o chaveamento e o canto de assistir em toda tela
		foreach (int id in t.Presos.ToList())
			if (_players.TryGetValue(id, out ServerPlayer? c)) Soltar(t, c);
		foreach ((int id, bool letal) in t.LetalAntes)
			if (_players.TryGetValue(id, out ServerPlayer? c)) c.Combate.Letal = letal;
		foreach (int id in t.Npcs)
			if (_players.TryGetValue(id, out ServerPlayer? npc)) { Desengajar(npc); RemoverNpc(npc); }
		foreach (ServerPlayer p in Jogadores.ToList())
			if (t.Convites.ContainsKey(p.Assinatura)) MandarAvisoDoTorneio(p, 2, t.Tipo, 0, "");
		GD.Print($"[server] torneio: {t.Rotulo} encerrado ({t.LutasDisputadas} luta(s); campeao "
			+ $"'{CorpoDaAssinatura(t.Chave.Campeao)?.Name ?? t.Chave.NomeDe(t.Chave.Campeao)}')");
		_torneio = null;
	}

	/// <summary>
	/// QUEM ENTRA NO SERVIDOR com torneio rolando: convite atrasado nas inscricoes; de volta a area de
	/// espera se estava na chave; de volta ao seu lugar de lutador se a luta dele esta em curso.
	/// </summary>
	private void AoEntrarNoTorneio(ServerPlayer pl)
	{
		if (_torneio is not { } t || !EhJogador(pl)) return;
		string chave = pl.Assinatura;
		if (t.Fase == FaseDoTorneio.Inscricao)
		{
			if (Elegivel(pl, t.Tipo) && !t.Recusaram.Contains(chave)) Convidar(t, pl);
			return;
		}
		MandarChave(t, pl, 1);   // quem chega (participante ou plateia) ve a chave como esta
		if (t.Chave.Quem(chave) == null) return;
		// (2026-10-27, o pedido 124e) QUEM SAIU DO TORNEIO ve a chave, mas nao volta pra espera -- era o "refem" do documento de um jogador
		if (t.Sairam.Contains(chave)) return;
		if (chave == t.ChaveA || chave == t.ChaveB)
		{
			Transportar(pl, t.Zona, PontoDoLutador(t, chave == t.ChaveA ? 1 : 2));
			t.LetalAntes[pl.Id] = pl.Combate.Letal;
			pl.Combate.Letal = false;
			Avisar(pl, "voce voltou no meio da sua luta do torneio -- continue!");
			Engajar(t);
			return;
		}
		Segurar(t, pl);
	}

	private void AnunciarTorneio(TorneioVivo t, string texto)
	{
		EscutaDoTorneio?.Add(texto);
		Anunciar($"{t.Rotulo}: {texto}");
	}

	/// <summary>`tell`: so quem esta no palco (participantes e quem foi assistir).</summary>
	private void DizerAosPresentes(TorneioVivo t, string texto)
	{
		EscutaDoTorneio?.Add(texto);
		foreach (ServerPlayer p in ZoneList(t.Zona.Hash).ToList())
			if (EhJogador(p)) Avisar(p, $"{t.Rotulo}: {texto}");
	}
}
