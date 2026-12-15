using Godot;
using Jandirus.Core.Ranks;
using Jandirus.Core.Stats;
using Jandirus.Core.Torneio;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// (2026-12-14, o pedido 377) A bancada --queststeste abre com o leitor do cliente cada pacote que saiu para o protagonista.
/// O silencio e diferente da lista vazia. Para medir o fim de uma quest o painel tem de ter recebido a largada dela.
/// </summary>
public sealed partial class GameServer
{
	private const string ContaDasQuests = "bancada_quests_cn", ContaDoAlvoDasQuests = "bancada_quests_alvo_cn";

	private static QuestsState AbrirPacoteDasQuests(NetDataWriter w)
	{
		var r = new NetDataReader(w.CopyData());
		if (r.GetByte() != 192) throw new InvalidOperationException("opcode das quests diferente de 192");
		QuestsState s = FioDasQuests.Ler(r);
		if (r.AvailableBytes != 0) throw new InvalidOperationException("sobrou texto no fio das quests");
		return s;
	}

	// (2026-12-14, o pedido 377) O mesmo tique do jogo. Um cartao deve sair agora, nao estar perdido entre os de antes.
	private List<QuestsState> PacotesDasQuests(ServerPlayer pl)
	{
		var escuta = EscutaDeQuests!;
		escuta.Clear();
		TickDosServicosDoAlem();
		TickDaSnakeWay();
		TickDasQuests();
		return [.. escuta.Where(e => e.Id == pl.Id).Select(e => AbrirPacoteDasQuests(e.Pacote))];
	}

	private static bool QuestUnica(List<QuestsState> pacotes, byte origem, string titulo, string pe, params TarefaDaQuest[] tarefas) =>
		pacotes is [{ Quests: [var q] }] && q.Origem == origem && q.Titulo == titulo && q.Rodape == pe && q.Tarefas.SequenceEqual(tarefas);

	private static bool PainelVazio(List<QuestsState> pacotes) => pacotes is [{ Quests.Count: 0 }];

	private static string MostrarPacotesDasQuests(List<QuestsState> pacotes) =>
		pacotes.Count == 0 ? "sem pacote" : string.Join(" / ", pacotes.Select(s => s.Quests.Count == 0 ? "vazio" :
			string.Join(", ", s.Quests.Select(q => $"{q.Origem} {q.Titulo} {q.Rodape} {string.Join(", ", q.Tarefas)}"))));

	private void RodarBancadaDasQuests(int porta)
	{
		int ok = 0, falhas = 0;
		void Provar(string nome, bool certo, string detalhe)
		{
			if (certo) { ok++; GD.Print($"[quests]   OK    {nome}"); }
			else { falhas++; GD.PrintErr($"[quests]   FALHA {nome}   [{detalhe}]"); }
		}

		var cli = new ClienteCruDeTeste();
		var segundo = new ClienteCruDeTeste();
		var mesa = new MesaDeClientesCrus(this, porta, cli, segundo);
		var tronos = _tronos.ToArray();
		var personagens = _personagensDosTronos.ToArray();
		var missoes = _missoes.ToArray();
		var terra = _dominios.Where(d => d.Planeta == "Earth").ToArray();
		var titulo = (_tarefaAlvo, _tarefaNomeDoAlvo, _tarefaPrazo, _tarefaProxima, _tarefaFalhas, _tarefaPlanetaChave, _tarefaPlanetaNome);
		var relogio = (_adiantoDoCeu, _proximaVoltaDasMissoes, _cofreDaTerra);
		var inferno = (_vilaoDoInferno, _proximoVilaoDoInferno, _lugarDoInferno, SorteioDoInfernoDeTeste);
		var torneio = _torneio;
		var patrulha = _patrulha;
		var assinaturas = _sigQuests.ToArray();
		var escutaAnterior = EscutaDeQuests;
		try
		{
			_tronos.Clear();
			_personagensDosTronos.Clear();
			_missoes.Clear();
			foreach (var d in terra) _dominios.Remove(d);
			_vilaoDoInferno = null;
			_torneio = null;
			_patrulha = new(StringComparer.Ordinal);
			_sigQuests.Clear();
			EscutaDeQuests = [];
			ServerPlayer? pl = mesa.EntraNoMundo(cli, ContaDasQuests, "Mensageiro");
			ServerPlayer? alvo = mesa.EntraNoMundo(segundo, ContaDoAlvoDasQuests, "Visitante");
			if (pl == null || alvo == null || !EhJogador(pl) || !EhJogador(alvo))
				throw new InvalidOperationException($"falhou a entrada dos dois clientes crus ({cli.Recusa}, {segundo.Recusa})");

			ServicosDasQuests(pl, Provar);
			CorridaDasQuests(pl, Provar);
			pl = DeverDasQuests(pl, mesa, cli, Provar);
			DeusDasQuests(pl, alvo, Provar);
			PatrulhaDasQuests(pl, Provar);
			InfernoDasQuests(pl, Provar);
			TorneioDasQuests(pl, alvo, Provar);
			FioLongoDasQuests(Provar);
			// O id passa a outro corpo na ultima cena.
			RepeticaoDasQuests(pl, mesa, cli, Provar);
		}
		catch (Exception e) { Provar("a bancada rodou inteira", false, e.ToString()); }
		finally
		{
			try
			{
				EscutaDeQuests = escutaAnterior;
				_torneio = null;
				if (_vilaoDoInferno is { } v && _players.TryGetValue(v.Npc, out var npc)) RemoverNpc(npc);
				mesa.Fecha();
			}
			catch (Exception e) { Provar("a despedida dos clientes e do vilao", false, e.ToString()); }
			finally
			{
				_torneio = torneio;
				(_vilaoDoInferno, _proximoVilaoDoInferno, _lugarDoInferno, SorteioDoInfernoDeTeste) = inferno;
				(_adiantoDoCeu, _proximaVoltaDasMissoes, _cofreDaTerra) = relogio;
				(_tarefaAlvo, _tarefaNomeDoAlvo, _tarefaPrazo, _tarefaProxima, _tarefaFalhas, _tarefaPlanetaChave, _tarefaPlanetaNome) = titulo;
				_patrulha = patrulha;
				_dominios.AddRange(terra);
				_sigQuests.Clear();
				foreach (var (k, v) in assinaturas) _sigQuests[k] = v;
				_tronos.Clear();
				foreach (var (k, v) in tronos) _tronos[k] = v;
				_personagensDosTronos.Clear();
				foreach (var (k, v) in personagens) _personagensDosTronos[k] = v;
				_missoes.Clear();
				foreach (var (k, v) in missoes) _missoes[k] = v;
				try { SalvarCargos(); SalvarMissoes(); SalvarTitulo(); }
				catch (Exception e) { Provar("a volta dos tronos e deveres", false, e.ToString()); }
				GD.Print($"[quests] ================ {ok} OK, {falhas} FALHA(S) ================");
			}
		}
	}

	// (2026-12-14, o pedido 377) A Princesa fica DENTRO do palacio. A conversa vem primeiro, a saida e que tira a marca.
	private void ServicosDasQuests(ServerPlayer pl, Action<string, bool, string> provar)
	{
		MatarSv(pl);
		ZerarSv(pl);
		pl.Ficha.med = pl.Ficha.train = false;
		const string cha = "Chá da Princesa", tarefa = "estar no palácio da Princesa Serpente", inicio = "0:00 de 3:00 meditando";
		void Princesa() => AoLadoSv(pl, Alem.ZonaDoOutroMundo, ServicosDoAlem.PrincesaX, ServicosDoAlem.PrincesaY);
		Princesa();
		VerboSv(pl, ServicosDoAlem.VerboPedir, cha);
		IrSv(pl, Alem.ZonaDoOutroMundo, 286, 152);
		var fora = PacotesDasQuests(pl);
		provar("Q1. o cha fora do palacio mostra as duas pendencias e o prazo",
			QuestUnica(fora, 1, cha, "prazo: 15 min", new(tarefa, false), new(inicio, false)), MostrarPacotesDasQuests(fora));
		Princesa();
		var dentro = PacotesDasQuests(pl);
		provar("Q1b. de volta ao palacio so o lugar ganha a marca",
			QuestUnica(dentro, 1, cha, "prazo: 15 min", new(tarefa, true), new(inicio, false)), MostrarPacotesDasQuests(dentro));

		VerboSv(pl, ServicosDoAlem.VerboDesistir);
		var desistiu = PacotesDasQuests(pl);
		bool desistir = fora is [{ Quests: [{ Origem: 1 }] }] && PainelVazio(desistiu);
		bool FimDoConvite(Action terminar)
		{
			ZerarSv(pl);
			AoLadoSv(pl, Alem.ZonaDoOutroMundo, ServicosDoAlem.RecepcaoX, ServicosDoAlem.RecepcaoY);
			VerboSv(pl, ServicosDoAlem.VerboPedir, "Convite à Princesa");
			var recebeu = PacotesDasQuests(pl);
			terminar();
			var fim = PacotesDasQuests(pl);
			return recebeu is [{ Quests: [{ Origem: 1, Titulo: "Convite à Princesa" }] }] && PainelVazio(fim) && FichaSv(pl).Atual.Length == 0;
		}
		bool entrega = FimDoConvite(() => { Princesa(); VerboSv(pl, ServicosDoAlem.VerboEntregar); });
		bool prazo = FimDoConvite(() => FichaSv(pl).PrazoMs = NowMs() - 1);
		bool revive = FimDoConvite(() => ReviverSv(pl));
		provar("Q2. os quatro fins do servico mandam apagar a lista", desistir && entrega && prazo && revive,
			$"desistiu {desistir}, entregou {entrega}, venceu {prazo}, reviveu {revive}");
	}

	private void CorridaDasQuests(ServerPlayer pl, Action<string, bool, string> provar)
	{
		MatarSv(pl);
		var alem = ZoneKey.Premade(Alem.ZonaDoOutroMundo);
		var enma = _noChao.First(o => o.Tipo == Alem.TipoDoEnma && o.Zona.Equals(alem));
		MoveToZone(pl.Id, alem, new Vec2(enma.X, enma.Y + ZoneCollision.TileSize));
		pl.Karma = 0;
		pl.Ficha.hell_lockout_until = 0;
		pl.Ficha.BP = 1000;
		pl.Ficha.SnakeWayFeita = false;
		pl.Voando = false;
		VerboSv(pl, SnakeWay.Verbo);
		var largada = PacotesDasQuests(pl);
		pl.Voando = true;
		var fim = PacotesDasQuests(pl);
		provar("Q3. a corrida do Enma tem aviso e voar a cancela",
			QuestUnica(largada, 2, "Snake Way", "voar antes do fim cancela a corrida",
				new TarefaDaQuest("correr a pé até a cabeça da serpente", false)) && PainelVazio(fim),
			$"{MostrarPacotesDasQuests(largada)} -> {MostrarPacotesDasQuests(fim)}");
		pl.Voando = false;
		ReviverSv(pl);
		pl.MorteJaViajou = false;
		IrSv(pl, "Earth", 100, 100);
	}

	// (2026-12-14, o pedido 377) Verba da um passo visivel entre o pagamento e a volta do minuto. Fora do ar o prazo renasce inteiro.
	private ServerPlayer DeverDasQuests(ServerPlayer pl, MesaDeClientesCrus mesa, ClienteCruDeTeste cli, Action<string, bool, string> provar)
	{
		const string vaga = "president";
		string titulo = Cargos.Get(vaga)!.Nome;
		bool Verba(List<QuestsState> ps, int minutos, int falhas, bool paga = false) =>
			QuestUnica(ps, 3, titulo, $"prazo: {minutos} min | falhas: {falhas}/3", new TarefaDaQuest("financiar a Terra", paga));

		_proximaVoltaDasMissoes = TempoDoMundo;
		_tronos[vaga] = pl.Conta;
		var f = new FichaDeMissao { Dono = ContaDoAlvoDasQuests, Tarefa = TipoDeTarefa.Verba, Meta = 1, Prazo = TempoDoMundo + 600 };
		_missoes[vaga] = f;
		var antiga = PacotesDasQuests(pl);
		f.Dono = pl.Conta;
		var antes = PacotesDasQuests(pl);
		provar("Q4. o presidente ve a propria verba em aberto e nao herda a do anterior",
			antiga.All(s => s.Quests.Count == 0) && Verba(antes, 10, 0),
			$"{MostrarPacotesDasQuests(antiga)} -> {MostrarPacotesDasQuests(antes)}");

		// (2026-12-14, o pedido 377) Sai pela rede com dez minutos de prazo e volta DEPOIS de uma volta do motor sem ele.
		bool saiu = mesa.SaiDoJogo(cli, ContaDasQuests);
		AdiantarMundo(MissoesDeCargo.SegundosDePrazo);
		UmaVoltaDoMotor();
		pl = mesa.EntraNoMundo(cli, ContaDasQuests, "Mensageiro") ?? throw new InvalidOperationException("o presidente nao voltou");
		var voltou = PacotesDasQuests(pl);
		int inteiro = (int)Math.Round(MissoesDeCargo.SegundosDePrazo / 60);
		provar("Q4f. a volta do presidente mostra o prazo inteiro no primeiro tique",
			saiu && f.Prazo > TempoDoMundo + MissoesDeCargo.SegundosDePrazo - 30 && Verba(voltou, inteiro, 0),
			$"saiu {saiu}, prazo {f.Prazo - TempoDoMundo:0} s, {MostrarPacotesDasQuests(voltou)}");

		pl.Ficha.Zeni = MissoesDeCargo.VerbaDoPresidente;
		VerboDepositarVerba(pl);
		var paga = PacotesDasQuests(pl);
		provar("Q4b. a verba paga ganha a marca antes da volta do minuto", Verba(paga, inteiro, 0, true), MostrarPacotesDasQuests(paga));
		UmaVoltaDoMotor();
		var cumpriu = PacotesDasQuests(pl);
		provar("Q4c. o minuto cumpre o dever e apaga o cartao",
			f.Cumpridas == 1 && f.Tarefa == TipoDeTarefa.Nenhuma && PainelVazio(cumpriu), MostrarPacotesDasQuests(cumpriu));

		FichaDeMissao NovoDever()
		{
			_missoes[vaga].Proxima = TempoDoMundo - 1;
			UmaVoltaDoMotor();
			return _missoes[vaga];
		}
		f = NovoDever();
		var assumiu = PacotesDasQuests(pl);
		f.Prazo = TempoDoMundo - 1;
		UmaVoltaDoMotor();
		var venceu = PacotesDasQuests(pl);
		f = NovoDever();
		var outra = PacotesDasQuests(pl);
		provar("Q4d. o prazo apaga o dever e a tarefa seguinte traz uma falha",
			Verba(assumiu, inteiro, 0) && PainelVazio(venceu) && f.Falhas == 1 && Verba(outra, inteiro, 1),
			$"{MostrarPacotesDasQuests(assumiu)} -> {MostrarPacotesDasQuests(venceu)} -> {MostrarPacotesDasQuests(outra)}");

		f.Falhas = 2;
		f.Prazo = TempoDoMundo - 1;
		UmaVoltaDoMotor();
		var perdeu = PacotesDasQuests(pl);
		UmaVoltaDoMotor();
		var depois = PacotesDasQuests(pl);
		provar("Q4e. a terceira falha tira o cargo e o painel continua vazio",
			f.Falhas == 3 && !_tronos.ContainsKey(vaga) && !_missoes.ContainsKey(vaga) && PainelVazio(perdeu) && depois.All(s => s.Quests.Count == 0),
			$"{MostrarPacotesDasQuests(perdeu)} -> {MostrarPacotesDasQuests(depois)}");
		return pl;
	}

	private void DeusDasQuests(ServerPlayer pl, ServerPlayer alvo, Action<string, bool, string> provar)
	{
		Ocupar(CargoEmDisputa, pl);
		_tarefaAlvo = alvo.Conta;
		_tarefaNomeDoAlvo = alvo.Name;
		_tarefaPrazo = NowMs() + 75 * 60_000 + 30_000;
		_tarefaPlanetaChave = _tarefaPlanetaNome = "";
		_tarefaFalhas = 0;
		var ordem = PacotesDasQuests(pl);
		alvo.Ficha.dead = true;
		TickDaTarefaDoDeus(NowMs());
		var fim = PacotesDasQuests(pl);
		provar("Q5. o Deus ve o alvo e o prazo ate a morte do alvo",
			QuestUnica(ordem, 4, "", "prazo: 1h 15min | falhas: 0/3", new TarefaDaQuest($"eliminar {alvo.Name}", false))
			&& OnlinePorConta(alvo.Conta) == alvo && _tarefaAlvo.Length == 0 && PainelVazio(fim),
			$"{MostrarPacotesDasQuests(ordem)} -> {MostrarPacotesDasQuests(fim)}");
		alvo.Ficha.dead = false;
		Desocupar(CargoEmDisputa);
	}

	private void PatrulhaDasQuests(ServerPlayer pl, Action<string, bool, string> provar)
	{
		IrSv(pl, "Earth", 100, 100);
		FichaDaPatrulha f = FichaDe(pl);
		f.Membro = true;
		// (2026-12-14, o pedido 377) A Patrulha trunca o minuto. A metade do minuto tira a corrida de 1 ms na leitura.
		var m = new MissaoDaPatrulha { Tipo = MissaoForagido, Ate = NowMs() + 48 * 60_000 + 30_000 };
		m.PorZona(ZoneKey.Premade("Namek"));
		f.Missao = m;
		string ir = "seguir para " + NomeDoPlaneta("Namek");
		bool Missao(List<QuestsState> p, bool chegou) =>
			QuestUnica(p, 5, "Foragido", "prazo: 48 min", new(ir, chegou), new("derrotar o foragido", false));
		var partida = PacotesDasQuests(pl);
		provar("Q6. a Patrulha manda ir ao planeta e derrotar o foragido", Missao(partida, false), MostrarPacotesDasQuests(partida));
		IrSv(pl, "Namek", 100, 100);
		var chegada = PacotesDasQuests(pl);
		provar("Q6b. chegar ao planeta marca apenas a viagem", Missao(chegada, true), MostrarPacotesDasQuests(chegada));
		f.Membro = false;
		f.Missao = null;
	}

	private void InfernoDasQuests(ServerPlayer pl, Action<string, bool, string> provar)
	{
		MatarSv(pl);
		IrSv(pl, Alem.ZonaDoOutroMundo, 286, 135);
		SorteioDoInfernoDeTeste = 0;
		var chefe = NascerVilaoDoInferno(NowMs(), qualquerDaCadeia: true);
		if (chefe == null || _vilaoDoInferno is not { } v || v.Npc != chefe.Id)
			throw new InvalidOperationException("o vilao do Inferno nao nasceu");
		bool Vilao(List<QuestsState> p, bool chegou) =>
			QuestUnica(p, 6, chefe.Name, "prazo: 15 min", new("ir ao Inferno", chegou), new($"derrotar o alvo {chefe.Name}", false));
		var fora = PacotesDasQuests(pl);
		provar("Q10. o Outro Mundo recebe a quest do vilao do Inferno", Vilao(fora, false), MostrarPacotesDasQuests(fora));
		IrSv(pl, Alem.ZonaDoInferno, 65, 258);
		var dentro = PacotesDasQuests(pl);
		provar("Q10b. a chegada ao Inferno marca a viagem", Vilao(dentro, true), MostrarPacotesDasQuests(dentro));
		v.Derrotado = true;
		var derrotado = PacotesDasQuests(pl);
		provar("Q10c. o aviso some com a derrota mesmo antes da retirada do corpo", PainelVazio(derrotado), MostrarPacotesDasQuests(derrotado));

		// (2026-12-14, o pedido 377) Uma tela nova na Terra recebe a lista vazia mesmo com o vilao de pe.
		v.Derrotado = false;
		ReviverSv(pl);
		IrSv(pl, "Earth", 100, 100);
		EsquecerAsQuests(pl.Id);
		var terra = PacotesDasQuests(pl);
		provar("Q10d. o vivo na Terra nao recebe o vilao do Inferno",
			!Alem.EhOAlem(pl.Zone) && PainelVazio(terra), MostrarPacotesDasQuests(terra));
		v.Derrotado = true;
		TickDosViloesDoInferno();
	}

	private void TorneioDasQuests(ServerPlayer pl, ServerPlayer alvo, Action<string, bool, string> provar)
	{
		MatarSv(pl);
		IrSv(pl, Alem.ZonaDoOutroMundo, 286, 135);
		var t = new TorneioVivo { Tipo = TipoDeTorneio.Alem, Fase = FaseDoTorneio.Inscricao, Zona = pl.Zone };
		_torneio = t;
		Inscrever(pl);
		bool Torneio(List<QuestsState> p, string tarefa) =>
			QuestUnica(p, 7, "", "", new("inscrever-se no torneio", true), new(tarefa, false), new("vencer o torneio", false));
		var inscricao = PacotesDasQuests(pl);
		provar("Q11. o inscrito do Outro Mundo espera sua luta", Torneio(inscricao, "esperar a sua luta"), MostrarPacotesDasQuests(inscricao));
		t.Tipo = TipoDeTorneio.Terra;
		EsquecerAsQuests(pl.Id);
		var terra = PacotesDasQuests(pl);
		provar("Q11b. a mesma inscricao no torneio da Terra fica fora do painel", PainelVazio(terra), MostrarPacotesDasQuests(terra));

		t.Tipo = TipoDeTorneio.Alem;
		t.Fase = FaseDoTorneio.Luta;
		t.ChaveA = pl.Assinatura;
		t.ChaveB = alvo.Assinatura;
		t.Chave = Chave.Montar([new Competidor { Chave = t.ChaveA, Nome = pl.Name }, new Competidor { Chave = t.ChaveB, Nome = alvo.Name }], new Random(377));
		var luta = PacotesDasQuests(pl);
		provar("Q11d. o lutador ve o nome do outro na vez deles", Torneio(luta, "vencer a luta contra " + alvo.Name), MostrarPacotesDasQuests(luta));
		t.Chave.Registrar(t.ChaveB, "pontos");
		t.ChaveA = t.ChaveB = "";
		t.Fase = FaseDoTorneio.Intervalo;
		var perdeu = PacotesDasQuests(pl);
		provar("Q11c. o eliminado sai do painel sem ter desistido",
			t.Chave.Eliminado(pl.Assinatura) && !t.Sairam.Contains(pl.Assinatura) && PainelVazio(perdeu), MostrarPacotesDasQuests(perdeu));
		_torneio = null;
	}

	// (2026-12-14, o pedido 377) O texto longo nao pode chegar vazio. O corte tambem nao pode abrir um par substituto.
	private static void FioLongoDasQuests(Action<string, bool, string> provar)
	{
		bool certo = false;
		string detalhe;
		try
		{
			string linha = new('a', 300);
			string par = new string('b', 199) + "\U0001F680!";
			var w = Protocol.Begin(Protocol.S2C.Quests);
			var quest = new QuestAtiva(2, "", "", [new(linha, false), new(par, true)]);
			FioDasQuests.Escrever(w, new QuestsState([quest]));
			var leu = AbrirPacoteDasQuests(w);
			certo = QuestUnica([leu], 2, "", "", new(linha[..200], false), new(par[..199], true));
			detalhe = MostrarPacotesDasQuests([leu]);
		}
		catch (Exception e) { detalhe = e.Message; }
		provar("Q9. o fio corta o texto longo antes da leitura e nao parte um par", certo, detalhe);
	}

	private void RepeticaoDasQuests(ServerPlayer pl, MesaDeClientesCrus mesa, ClienteCruDeTeste cli, Action<string, bool, string> provar)
	{
		MatarSv(pl);
		ZerarSv(pl);
		AoLadoSv(pl, Alem.ZonaDoOutroMundo, ServicosDoAlem.PrincesaX, ServicosDoAlem.PrincesaY);
		VerboSv(pl, ServicosDoAlem.VerboPedir, "Chá da Princesa");
		var inicio = PacotesDasQuests(pl);
		var repetiu = PacotesDasQuests(pl);
		pl.Ficha.med = true;
		var mudou = PacotesDasQuests(pl);
		pl.Ficha.med = false;
		bool Andamento(List<QuestsState> p, string texto) =>
			p is [{ Quests: [{ Origem: 1, Tarefas: [_, var segunda] }] }] && !segunda.Feita && segunda.Texto == texto;
		provar("Q7. um pacote em dois tiques e outro ao meditar um segundo",
			Andamento(inicio, "0:00 de 3:00 meditando") && repetiu.Count == 0 && Andamento(mudou, "0:01 de 3:00 meditando"),
			$"{MostrarPacotesDasQuests(inicio)} -> {MostrarPacotesDasQuests(repetiu)} -> {MostrarPacotesDasQuests(mudou)}");

		// (2026-12-14, o pedido 377) O Drop chama DespedirCorpo. O primeiro tique do id reusado tem a MESMA lista do ultimo do anterior.
		var f = FichaSv(pl);
		var herdeiro = new ServerPlayer
		{
			Id = pl.Id, Name = "Sucessor", Race = "Human", Genero = "Male", Idade = 25, Zone = pl.Zone, Pos = pl.Pos, Conta = pl.Conta, Slot = pl.Slot,
			Ficha = new Fighter
			{
				Race = "Human", Class = "Normal", BP = 1000,
				ServicosNoAlem = new FichaDoAlem { Atual = f.Atual, Progresso = f.Progresso, PrazoMs = f.PrazoMs },
			},
			Livro = new Jandirus.Core.Skills.SkillBook(),
		};
		bool tinha = _sigQuests.ContainsKey(pl.Id);
		bool saiu = mesa.SaiDoJogo(cli, ContaDasQuests);
		bool esqueceu = !_sigQuests.ContainsKey(pl.Id);
		if (!saiu || _players.ContainsKey(pl.Id)) throw new InvalidOperationException("o id anterior nao saiu");
		try
		{
			PorNoMundo(herdeiro);
			MatarSv(herdeiro);
			var nova = PacotesDasQuests(herdeiro);
			bool igual = mudou is [{ Quests: [var a] }] && nova is [{ Quests: [var b] }] && a.Origem == 1 && b.Origem == 1
				&& a.Titulo == b.Titulo && a.Rodape == b.Rodape && a.Tarefas.SequenceEqual(b.Tarefas);
			provar("Q8. o id esquecido recebe o mesmo cartao ja no primeiro tique",
				tinha && esqueceu && igual, $"tinha {tinha}, esqueceu {esqueceu}, {MostrarPacotesDasQuests(nova)}");
		}
		finally { if (_players.ContainsKey(herdeiro.Id)) DespedirCorpo(herdeiro); }
	}
}
