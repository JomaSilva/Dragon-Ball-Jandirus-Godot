using System.Text.Json.Nodes;
using Godot;
using Jandirus.Core.Magic;
using Jandirus.Core.Races;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// BANCADA `--idadeteste` -- A IDADE PELO RELOGIO (2026-12-02, o pedido 281). O dono: *"faca com q o personagem envelheca 1 ano a cada 6h
/// ingame apos a criacao (envelhece mesmo offline) , mas n mude o calendario nem o tempo de cada dia nem os bonus de treino da sala do
/// tempo"*, e *"o envelhecimento da sala do tempo ainda se mantem"*.
///
/// O tempo da idade anda pela MANIVELA de producao (`AdiantoDaIdadeDeTeste`, somado ao UTC pelo `RelogioDaIdadeMs`), e quem conta e o
/// tique de producao (`TickFichas`) -- ou a porta de verdade (o login do cliente cru, o desejo, a tecnica). Os jogadores entram pela porta
/// (clientes crus), e a ficha lenta chega neles pelo leitor de producao. O dado da velhice fica FORCADO a 0,999 a bancada inteira (o
/// velho de 75 da Sala do Tempo nao pode morrer por acaso); quem prova o sorteio e a `--velhiceteste`.
///
///   I. A CONTA DO CORE: 6 h por ano, 36 min por mes, os meses corridos (o relogio que volta da zero), a soma dos meses, e o relogio da
///      idade (UTC + a manivela dele, e nao o `NowMs()` nem o ceu).
///   C. A CRIACAO: o personagem novo nasce carimbado no relogio da idade, e o carimbo vai pro save.
///   R. O RELOGIO NO JOGO: 35 min nao viram mes e 37 viram (o resto fica no carimbo); a ficha lenta leva o mes; dez meses fecham o ano
///      (um aviso, os dois campos, os anos vividos, o potencial parado); 6 h exatas sao um ano e passam pelo gancho; o salto de 3 anos e 4
///      meses avisa uma vez; o NPC no mesmo tique nao envelhece; o mes de fora do relogio (o Growth Spurt) e o ano calado do login.
///   O. OS OUTROS RELOGIOS NAO ENVELHECEM: o `NowMs()` 100 h adiantado e o calendario 10 meses adiantado.
///   F. O TEMPO LA FORA, pela porta: a saida grava o carimbo; quem volta 15 h 54 min depois volta 2 anos e 6 meses mais velho, ouve a data
///      e os anos -- e nao ouve o aviso de aniversario (o login e calado).
///   N. NAO E RETROATIVO: o save de carimbo zero, e o de antes do pedido (o `MesDaIdade` velho no JSON), entram 50 h depois sem envelhecer.
///   Q. QUEM NAO ENVELHECE: o morto (e o revivido nao recupera), o Deus da Destruicao com o titulo e quem sabe o Time Store -- cada um com o
///      vivo comum ao lado no mesmo tique; a raca imortal envelhece no numero.
///   S. A SALA DO TEMPO POR CIMA: o Humano de 74 faz 75 na sala e continua vivo, o gancho passa, e a sala e o relogio se somam.
///   J. A JUVENTUDE E OS OUTROS ESCRITORES DA IDADE, cada um pela porta dele: o admin, o desejo (o teto no auge, os meses, o carimbo, a
///      frase), o ponto cronico, o Time Store, o Restore_Youth do cargo e a juventude de outra pessoa.
/// </summary>
public sealed partial class GameServer
{
	private bool _rodouABancadaDaIdade;
	private int _okDaIdade, _falhasDaIdade;

	private static readonly string[] ContasDaBancadaDaIdade = ["bancada_idade_um", "bancada_idade_dois", "bancada_idade_tres"];

	private void AfirmarId(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _okDaIdade++; GD.Print($"[idade]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _falhasDaIdade++; GD.PrintErr($"[idade]   FALHA {nome}   [{detalhe}]"); }
	}

	private void ApagarContasDaIdade()
	{
		if (_store == null) return;
		foreach (string conta in ContasDaBancadaDaIdade)
			try
			{
				string caminho = System.IO.Path.Combine(_store.Pasta, AccountStore.NomeDeArquivo(conta) + ".json");
				if (System.IO.File.Exists(caminho)) System.IO.File.Delete(caminho);
			}
			catch (Exception e) { GD.PushWarning($"[idade] nao apaguei '{conta}': {e.Message}"); }
	}

	public void RodarBancadaDaIdade(int porta)
	{
		if (_rodouABancadaDaIdade) return;
		_rodouABancadaDaIdade = true;
		_okDaIdade = _falhasDaIdade = 0;
		GD.Print("[idade] ================ A IDADE PELO RELOGIO: 1 ANO A CADA 6 H (o pedido 281, 2026-12-02) ================");

		// OS NUMEROS DO PEDIDO, ESCRITOS A MAO (nunca lidos da producao): um minuto e uma hora de relogio, em ms
		const long Min = 60_000;
		const long Hora = 60 * Min;

		ApagarContasDaIdade();
		var c = new ClienteCruDeTeste[ContasDaBancadaDaIdade.Length];
		for (int i = 0; i < c.Length; i++) c[i] = new ClienteCruDeTeste();
		var mesa = new MesaDeClientesCrus(this, porta, c);
		string contaA = ContasDaBancadaDaIdade[0], contaB = ContasDaBancadaDaIdade[1], contaC = ContasDaBancadaDaIdade[2];
		long relogioAntes = AdiantoDoRelogioDeTeste;
		double ceuAntes = _adiantoDoCeu;
		ServerPlayer? a = null, b = null, npc = null;
		// O DADO FORCADO: ninguem morre de velhice nesta bancada (o velho da familia S passa pelo tique de producao no lifespan)
		DadoDaVelhiceDeTeste = () => 0.999;
		var setDaBancada = new SetDeEsferas { Id = 993, Poder = 1e6, Desejos = 9, NomeDoDragao = "SHENRON" };

		static long Utc() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
		static string Idd(ServerPlayer? p) =>
			p == null ? "(sem corpo)" : $"{p.Idade}a{p.MesesDaIdade}m (ficha {p.Ficha.Idade:0.##}), contada ate {p.IdadeContadaAteMs}";
		static bool OuviuInicio(List<string> falas, string inicio) => falas.Exists(f => f.StartsWith(inicio, StringComparison.Ordinal));
		static int Vezes(List<string> falas, string inicio) => falas.Count(f => f.StartsWith(inicio, StringComparison.Ordinal));
		static DesejoDef DesejoId(string id) => Desejos.Todos.First(d => d.Id == id);
		// o carimbo de cada um vira AGORA: a familia seguinte comeca com o mes zerado no relogio (palco, e nao medida)
		void Ancorar(params ServerPlayer?[] quem)
		{
			long agora = RelogioDaIdadeMs();
			foreach (ServerPlayer? p in quem) if (p != null) p.IdadeContadaAteMs = agora;
		}
		// A MANIVELA: o relogio da idade anda, e o tique de producao das fichas roda uma vez
		List<string> Andar(long ms) => Ouvir(() => { AdiantoDaIdadeDeTeste += ms; TickFichas(); });
		// palco: a raca e a idade escritas a mao nos dois campos
		static void Vestir(ServerPlayer p, string raca, int idade, int meses)
		{
			p.Race = raca;
			p.Ficha.Race = raca;
			p.Idade = idade;
			p.Ficha.Idade = idade;
			p.MesesDaIdade = meses;
			p.Ficha.Statify();
		}

		try
		{
			// ============================================================ I) a conta do Core
			GD.Print("[idade] -- I) a conta do Core --");
			AfirmarId("(I1) 1 ANO = 6 H e 1 MES = 36 MIN de relogio: `MsPorAno` 21.600.000 e `MsPorMes` 2.160.000",
				Envelhecimento.MsPorAno == 21_600_000L && Envelhecimento.MsPorMes == 2_160_000L,
				$"{Envelhecimento.MsPorAno} | {Envelhecimento.MsPorMes}");
			long m35 = Envelhecimento.MesesCorridos(1_000, 1_000 + 35 * Min), m36 = Envelhecimento.MesesCorridos(1_000, 1_000 + 36 * Min);
			long m6h = Envelhecimento.MesesCorridos(1_000, 1_000 + 6 * Hora);
			long mVolta = Envelhecimento.MesesCorridos(5 * Hora, 1 * Hora), mParado = Envelhecimento.MesesCorridos(1_000, 1_000);
			AfirmarId("(I2) `MesesCorridos`: 35 min -> 0, 36 min -> 1, 6 h -> 10, e o relogio que VOLTA (ou parado) -> 0",
				m35 == 0 && m36 == 1 && m6h == 10 && mVolta == 0 && mParado == 0, $"{m35} | {m36} | {m6h} | {mVolta} | {mParado}");
			var nove = Envelhecimento.MaisMeses(20, 0, 9);
			var dez = Envelhecimento.MaisMeses(20, 0, 10);
			var longe = Envelhecimento.MaisMeses(20, 7, 25);
			var negativo = Envelhecimento.MaisMeses(20, 3, -5);
			var torto = Envelhecimento.MaisMeses(20, -4, 12);
			AfirmarId("(I3) `MaisMeses`: 20a0m+9 = 20a9m; +10 = 21a0m (1 ano); 20a7m+25 = 23a2m (3 anos); meses negativos nao contam",
				nove == (20, 9, 0) && dez == (21, 0, 1) && longe == (23, 2, 3) && negativo == (20, 3, 0) && torto == (21, 2, 1),
				$"{nove} | {dez} | {longe} | {negativo} | {torto}");

			// a manivela da idade em 3 dias (e assim fica pra criacao, logo abaixo); o `NowMs()` 2 dias atras e o ceu 5 dias a frente
			AdiantoDaIdadeDeTeste = 3 * 24 * Hora + 12_345;
			long antesI4, lidoI4, depoisI4;
			AdiantoDoRelogioDeTeste = relogioAntes - 2 * 24 * Hora;
			_adiantoDoCeu = ceuAntes + 5 * 24 * 3600;
			try
			{
				antesI4 = Utc() + AdiantoDaIdadeDeTeste;
				lidoI4 = RelogioDaIdadeMs();
				depoisI4 = Utc() + AdiantoDaIdadeDeTeste;
			}
			finally
			{
				AdiantoDoRelogioDeTeste = relogioAntes;
				_adiantoDoCeu = ceuAntes;
			}
			AfirmarId("(I4) O RELOGIO DA IDADE e o UTC + a manivela dele (3 dias), e nao o `NowMs()` (2 dias atras) nem o ceu (5 a frente)",
				antesI4 <= lidoI4 && lidoI4 <= depoisI4, $"entre {antesI4} e {depoisI4}: {lidoI4}");

			// ============================================================ C) a criacao
			GD.Print("[idade] -- C) a criacao carimba o relogio da idade --");
			long antesC = Utc() + AdiantoDaIdadeDeTeste;
			a = mesa.EntraNoMundo(c[0], contaA, "Cronos");
			long depoisC = Utc() + AdiantoDaIdadeDeTeste;
			AfirmarId("(C0) PRECONDICAO: o jogador novo entrou pela porta -- Humano de 18 anos e 0 meses",
				a is { Race: "Human", Idade: 18, MesesDaIdade: 0 }, Idd(a));
			if (a == null) return;
			AfirmarId("(C1) O PERSONAGEM NOVO NASCE CARIMBADO no relogio da idade (UTC + os 3 dias da manivela), e nao no `NowMs()` nem em zero",
				a.IdadeContadaAteMs >= antesC && a.IdadeContadaAteMs <= depoisC && Math.Abs(a.IdadeContadaAteMs - NowMs()) > 24 * Hora,
				$"entre {antesC} e {depoisC}: {a.IdadeContadaAteMs} (NowMs {NowMs()})");
			CharacterSave? salvoC = mesa.NoDisco(contaA);
			AfirmarId("(C2) ...e o carimbo esta no save em disco, igual ao do corpo",
				salvoC != null && salvoC.IdadeContadaAteMs == a.IdadeContadaAteMs, $"disco {salvoC?.IdadeContadaAteMs}, corpo {a.IdadeContadaAteMs}");

			// ============================================================ R) o relogio no jogo
			GD.Print("[idade] -- R) o relogio no jogo, pelo tique de producao --");
			mesa.TiqueEEntrega();   // a ficha lenta sai: a assinatura dela fica escrita
			string sigR = a.SigAtributos;
			Ancorar(a);
			long r = a.IdadeContadaAteMs;
			double hpR = a.Ficha.hiddenpotential;
			Andar(35 * Min);
			AfirmarId("(R1) 35 MIN NAO FAZEM UM MES: 18 anos e 0 meses, e o carimbo nao anda",
				a is { Idade: 18, MesesDaIdade: 0 } && a.IdadeContadaAteMs == r, $"{Idd(a)}, ancora {r}");
			AfirmarId("(R0) CONTROLE da regua da ficha lenta: o tique sem mes novo nao mexe na assinatura dela",
				sigR.Length > 0 && a.SigAtributos == sigR, $"'{sigR.Length}' -> '{a.SigAtributos.Length}' caracteres");
			List<string> mesR = Andar(2 * Min);
			AfirmarId("(R2) +2 MIN (37 no total) FAZEM 1 MES, e o carimbo anda SO o mes inteiro (36 min): o minuto que sobra fica nele",
				a is { Idade: 18, MesesDaIdade: 1 } && a.IdadeContadaAteMs == r + 36 * Min, $"{Idd(a)}, ancora {r}");
			AfirmarId("(R2b) ...e o mes que nao fecha ano nao faz aniversario: ele NAO ouve 'Você faz'", Vezes(mesR, "Você faz ") == 0,
				Ultimos(mesR));
			AfirmarId("(R3) ...o mes novo zera a assinatura da ficha lenta", a.SigAtributos.Length == 0, $"{a.SigAtributos.Length} caracteres");
			mesa.TiqueEEntrega();
			bool chegouR = mesa.Bombeia(() => c[0].UltimaFicha is { MesesDaIdade: 1 }, 3000);
			AfirmarId("(R4) ...e a FICHA LENTA leva o mes pelo fio: o leitor de producao do cliente le 18 anos e 1 mes",
				chegouR && c[0].UltimaFicha is { Idade: 18, MesesDaIdade: 1 }, $"{c[0].UltimaFicha?.Idade}a{c[0].UltimaFicha?.MesesDaIdade}m");
			AfirmarId("(R5) O MES NAO SOMA POTENCIAL OCULTO", Math.Abs(a.Ficha.hiddenpotential - hpR) < 1e-6, $"{hpR:0} -> {a.Ficha.hiddenpotential:0}");

			int vividosR = a.Ficha.anosDesdeACriacao;
			List<string> ano = Andar(9 * 36 * Min);
			AfirmarId("(R6) MAIS 9 MESES FECHAM O ANO: 19 anos e 0 meses no corpo E na ficha de poder",
				a is { Idade: 19, MesesDaIdade: 0 } && Math.Abs(a.Ficha.Idade - 19) < 1e-9, Idd(a));
			AfirmarId("(R7) ...e ele ouve 'Você faz 19 anos.' UMA vez", ano.Count(f => f == "Você faz 19 anos.") == 1 && Vezes(ano, "Você faz ") == 1,
				Ultimos(ano));
			AfirmarId("(R7b) ...e o aniversario de quem nao saiu do auge (18 -> 19) nao fala de velhice nenhuma",
				!OuviuInicio(ano, "Você passou do auge") && !OuviuInicio(ano, "Você chegou ao fim da vida") && !OuviuInicio(ano, "A velhice aperta"),
				Ultimos(ano));
			AfirmarId("(R8) ...o ano conta nos anos desde a criacao (+1) e NAO soma o potencial oculto",
				a.Ficha.anosDesdeACriacao == vividosR + 1 && Math.Abs(a.Ficha.hiddenpotential - hpR) < 1e-6,
				$"vividos {vividosR} -> {a.Ficha.anosDesdeACriacao}, potencial {hpR:0} -> {a.Ficha.hiddenpotential:0}");

			// o NPC (corpo sem dono, sem tela) no MESMO tique dos 6 h, com o carimbo zero: se contasse, o zero viraria "agora"
			var fichaNpc = new Jandirus.Core.Stats.Fighter
			{
				Name = "Relojoeiro", Race = "Human", BP = 100, Idade = 30, maxstamina = 100, stamina = 100,
			};
			fichaNpc.Statify();
			fichaNpc.Ki = fichaNpc.MaxKi;
			npc = PorNoMundo(new ServerPlayer
			{
				Id = _nextId++, Name = "Relojoeiro", Zone = a.Zone, Pos = a.Pos, Race = "Human", Class = "", Genero = "Male", Idade = 30,
				LastInputMs = NowMs(), Ficha = fichaNpc, Livro = new Jandirus.Core.Skills.SkillBook(),
			});
			mesa.TiqueEEntrega();
			string sigDoAno = a.SigAtributos;
			List<string> seisHoras = Andar(6 * Hora);
			AfirmarId("(R9) 6 H DE RELOGIO SAO UM ANO: 20 anos e 0 meses (dez meses exatos, de 0 a 0) -- e ele ouve 'Você faz 20 anos.'",
				a is { Idade: 20, MesesDaIdade: 0 } && Math.Abs(a.Ficha.Idade - 20) < 1e-9 && seisHoras.Contains("Você faz 20 anos."),
				$"{Idd(a)} | {Ultimos(seisHoras)}");
			AfirmarId("(R10) ...e o ano que fecha sem mudar os meses tambem zera a assinatura da ficha lenta",
				sigDoAno.Length > 0 && a.SigAtributos.Length == 0, $"{sigDoAno.Length} -> {a.SigAtributos.Length} caracteres");
			AfirmarId("(R11) O NPC NAO ENVELHECE no mesmo tique: 30 anos, e o carimbo dele continua ZERO (o `EhJogador` e o portao)",
				npc.Idade == 30 && Math.Abs(npc.Ficha.Idade - 30) < 1e-9 && npc.IdadeContadaAteMs == 0 && a.Idade == 20, Idd(npc));
			RemoverNpc(npc);
			npc = null;

			int vividosSalto = a.Ficha.anosDesdeACriacao;
			List<string> salto = Andar(18 * Hora + 4 * 36 * Min);
			AfirmarId("(R12) UM SALTO DE 3 ANOS E 4 MESES de uma vez (20 h 24 min): 23 anos e 4 meses, tres anos contados",
				a is { Idade: 23, MesesDaIdade: 4 } && Math.Abs(a.Ficha.Idade - 23) < 1e-9 && a.Ficha.anosDesdeACriacao == vividosSalto + 3,
				$"{Idd(a)}, vividos {vividosSalto} -> {a.Ficha.anosDesdeACriacao}");
			AfirmarId("(R13) ...e UM aviso so, com a idade final: 'Você faz 23 anos.'",
				Vezes(salto, "Você faz ") == 1 && salto.Contains("Você faz 23 anos."), Ultimos(salto));

			a.MesesDaIdade = 9;
			double hpE = a.Ficha.hiddenpotential;
			List<string> estirao = Ouvir(() => EnvelhecerMeses(a, 1));
			AfirmarId("(R14) O MES DE FORA DO RELOGIO (o Growth Spurt: `EnvelhecerMeses(pl, 1)`) fecha o ano dos 9 meses: 24a0m, com o aviso",
				a is { Idade: 24, MesesDaIdade: 0 } && Math.Abs(a.Ficha.Idade - 24) < 1e-9 && estirao.Contains("Você faz 24 anos.")
				&& Math.Abs(a.Ficha.hiddenpotential - hpE) < 1e-6, $"{Idd(a)} | {Ultimos(estirao)}");
			List<string> calado = Ouvir(() => EnvelhecerMeses(a, 10, avisar: false));
			AfirmarId("(R15) ...e com `avisar` falso (o do login) o ano fecha CALADO: 25 anos, sem 'Você faz'",
				a is { Idade: 25, MesesDaIdade: 0 } && Math.Abs(a.Ficha.Idade - 25) < 1e-9 && !OuviuInicio(calado, "Você faz "),
				$"{Idd(a)} | {Ultimos(calado)}");

			// ============================================================ O) os outros relogios
			GD.Print("[idade] -- O) os outros relogios nao envelhecem --");
			Ancorar(a);
			int idadeO = a.Idade, mesesO = a.MesesDaIdade;
			long carimboO = a.IdadeContadaAteMs;
			AdiantoDoRelogioDeTeste = relogioAntes + 100 * Hora;
			try { TickFichas(); }
			finally { AdiantoDoRelogioDeTeste = relogioAntes; }
			AfirmarId("(O1) O `NowMs()` 100 H ADIANTADO (o relogio das outras bancadas) e o tique: a idade, os meses e o carimbo ficam",
				a.Idade == idadeO && a.MesesDaIdade == mesesO && a.IdadeContadaAteMs == carimboO, Idd(a));
			long mesAntes = MesDoCalendario;
			List<string> cal = Ouvir(() => AndarMesesDoCalendario(10));
			TickFichas();
			string virou = Hoje.Mes == 1 ? $"Começa o ano {Hoje.Ano}! Hoje é {Hoje.Extenso}." : $"Começa o mês de {Hoje.NomeDoMes}. Hoje é {Hoje.Extenso}.";
			AfirmarId("(O2) O CALENDARIO ANDA 10 MESES (o ceu adiantado e o `TickDoCeu`): a data virou e foi anunciada",
				MesDoCalendario == mesAntes + 10 && cal.Contains(virou), $"mes {mesAntes} -> {MesDoCalendario} | {Ultimos(cal)}");
			AfirmarId("(O3) ...e a idade NAO andou, nem no tique do calendario nem no das fichas logo depois",
				a.Idade == idadeO && a.MesesDaIdade == mesesO && a.IdadeContadaAteMs == carimboO, Idd(a));

			// ============================================================ F) o tempo la fora
			GD.Print("[idade] -- F) o tempo la fora, pela porta --");
			a.MesesDaIdade = 0;
			Ancorar(a);
			int idadeF = a.Idade;
			long carimboF = a.IdadeContadaAteMs;
			double hpF = a.Ficha.hiddenpotential;
			bool saiu = mesa.SaiDoJogo(c[0], contaA);
			CharacterSave? salvoF = mesa.NoDisco(contaA);
			AfirmarId("(F1) A SAIDA GRAVA o carimbo do relogio da idade (e a idade e os meses)",
				saiu && salvoF != null && salvoF.IdadeContadaAteMs == carimboF && salvoF.Idade == idadeF && salvoF.MesesDaIdade == 0,
				$"saiu {saiu}, disco {salvoF?.Idade}a{salvoF?.MesesDaIdade}m contada ate {salvoF?.IdadeContadaAteMs}, corpo {carimboF}");
			AdiantoDaIdadeDeTeste += 15 * Hora + 36 * Min + 18 * Min;   // 2 anos e 6 meses (26 meses), e meio mes de folga
			ServerPlayer? deVolta = null;
			List<string> volta = Ouvir(() => deVolta = mesa.EntraNoMundo(c[0], contaA, "Cronos"));
			AfirmarId("(F2) QUEM VOLTA 15 H 54 MIN DEPOIS VOLTA 2 ANOS E 6 MESES MAIS VELHO: o login conta o tempo de fora",
				deVolta != null && deVolta.Idade == idadeF + 2 && deVolta.MesesDaIdade == 6 && Math.Abs(deVolta.Ficha.Idade - (idadeF + 2)) < 1e-9,
				$"{idadeF}a0m -> {Idd(deVolta)}");
			AfirmarId("(F3) ...e o carimbo andou 26 meses inteiros (56.160.000 ms): os 18 min de folga ficam guardados nele",
				deVolta != null && deVolta.IdadeContadaAteMs == carimboF + 26 * 36 * Min, $"{carimboF} -> {deVolta?.IdadeContadaAteMs}");
			AfirmarId("(F4) ...e ele ouve a DATA DE HOJE e os anos que passaram fora",
				volta.Contains($"Hoje é {Hoje.Extenso}.")
				&& volta.Contains($"2 anos se passaram enquanto você esteve fora: você tem {idadeF + 2} anos agora."), Ultimos(volta));
			AfirmarId("(F5) ...e o login e CALADO: NAO ouve 'Você faz N anos.'", !OuviuInicio(volta, "Você faz "), Ultimos(volta));
			AfirmarId("(F6) ...e os anos la fora nao somam o potencial oculto",
				deVolta != null && Math.Abs(deVolta.Ficha.hiddenpotential - hpF) < 1e-6, $"{hpF:0} -> {deVolta?.Ficha.hiddenpotential:0}");
			if (deVolta == null) return;
			a = deVolta;

			// ============================================================ N) nao e retroativo
			GD.Print("[idade] -- N) nao e retroativo --");
			ServerPlayer? terceiro = mesa.EntraNoMundo(c[2], contaC, "Ampulheta");
			bool terceiroSaiu = terceiro != null && mesa.SaiDoJogo(c[2], contaC);
			AccountSave? contaDoDisco = _store?.Carregar(contaC);
			bool zerou = false;
			if (contaDoDisco?.Slots[0] is { } salvoN)
			{
				salvoN.IdadeContadaAteMs = 0;   // o save de antes do pedido 281
				_store!.Gravar(contaDoDisco);
				zerou = true;
			}
			AfirmarId("(N0) PRECONDICAO: o terceiro jogador entrou e saiu pela porta, e o save dele ficou com o carimbo ZERO",
				terceiroSaiu && zerou && mesa.NoDisco(contaC) is { IdadeContadaAteMs: 0, Idade: 18, MesesDaIdade: 0 },
				$"saiu {terceiroSaiu}, zerou {zerou}");
			AdiantoDaIdadeDeTeste += 50 * Hora;
			long antesN = Utc() + AdiantoDaIdadeDeTeste;
			terceiro = mesa.EntraNoMundo(c[2], contaC, "Ampulheta");
			long depoisN = Utc() + AdiantoDaIdadeDeTeste;
			AfirmarId("(N1) O SAVE DE CARIMBO ZERO volta 50 h depois SEM envelhecer: 18 anos e 0 meses",
				terceiro is { Idade: 18, MesesDaIdade: 0 } && Math.Abs(terceiro.Ficha.Idade - 18) < 1e-9, Idd(terceiro));
			AfirmarId("(N2) ...e o carimbo dele vira AGORA (o relogio da idade do login)",
				terceiro != null && terceiro.IdadeContadaAteMs >= antesN && terceiro.IdadeContadaAteMs <= depoisN,
				$"entre {antesN} e {depoisN}: {terceiro?.IdadeContadaAteMs}");
			Ancorar(a);
			Andar(37 * Min);
			AfirmarId("(N3) ...e dali em diante conta: 37 min depois, 18 anos e 1 mes", terceiro is { Idade: 18, MesesDaIdade: 1 }, Idd(terceiro));

			// o save que ainda traz o campo VELHO (o `MesDaIdade` do calendario) e nao traz o carimbo: a escrita de antes do pedido
			bool terceiroSaiuDeNovo = terceiro != null && mesa.SaiDoJogo(c[2], contaC);
			bool editou = false;
			if (_store != null)
			{
				string caminho = System.IO.Path.Combine(_store.Pasta, AccountStore.NomeDeArquivo(contaC) + ".json");
				if (System.IO.File.Exists(caminho) && JsonNode.Parse(System.IO.File.ReadAllText(caminho)) is { } raiz
					&& raiz["Slots"]?[0] is JsonObject slot && slot.Remove("IdadeContadaAteMs"))
				{
					slot["MesDaIdade"] = 37;
					System.IO.File.WriteAllText(caminho, raiz.ToJsonString(), new System.Text.UTF8Encoding(false));
					editou = true;
				}
			}
			AdiantoDaIdadeDeTeste += 50 * Hora;
			long antesN4 = Utc() + AdiantoDaIdadeDeTeste;
			terceiro = mesa.EntraNoMundo(c[2], contaC, "Ampulheta");
			long depoisN4 = Utc() + AdiantoDaIdadeDeTeste;
			AfirmarId("(N4) O SAVE DE ANTES DO PEDIDO (`MesDaIdade` 37 no JSON, sem o carimbo) volta 50 h depois sem envelhecer, carimbado agora",
				terceiroSaiuDeNovo && editou && terceiro is { Idade: 18, MesesDaIdade: 1 }
				&& terceiro.IdadeContadaAteMs >= antesN4 && terceiro.IdadeContadaAteMs <= depoisN4,
				$"saiu {terceiroSaiuDeNovo}, editou {editou}, {Idd(terceiro)}, entre {antesN4} e {depoisN4}");

			// ============================================================ Q) quem nao envelhece
			GD.Print("[idade] -- Q) quem nao envelhece (cada um com o vivo comum ao lado, no mesmo tique) --");
			b = mesa.EntraNoMundo(c[1], contaB, "Clepsidra");
			AfirmarId("(Q0) PRECONDICAO: o segundo jogador (o controle vivo) entrou pela porta", b is { Race: "Human" }, Idd(b));
			if (b == null) return;

			a.MesesDaIdade = 2;
			b.MesesDaIdade = 2;
			Ancorar(a, b, terceiro);
			a.Combate.Morrer(ignorarSeguro: true);   // a porta unica de toda morte (`AdminMatar`)
			int idadeQ = a.Idade, idadeB = b.Idade;
			long carimboQ = a.IdadeContadaAteMs;
			Andar(6 * Hora);
			AfirmarId("(Q1) O MORTO NAO ENVELHECE pelo relogio: 6 h e a idade e os meses ficam -- e o carimbo ANDA os 10 meses",
				a.Ficha.dead && a.Idade == idadeQ && a.MesesDaIdade == 2 && a.IdadeContadaAteMs == carimboQ + 10 * 36 * Min,
				$"morto {a.Ficha.dead}, {Idd(a)}, ancora {carimboQ}");
			AfirmarId("(Q2) CONTROLE: o vivo ao lado, no MESMO tique, fez um ano", b.Idade == idadeB + 1 && b.MesesDaIdade == 2, Idd(b));
			Ouvir(() => EnvelhecerMeses(a, 10));
			AfirmarId("(Q3) ...nem pelos meses de FORA do relogio (o Toque do Tempo num morto: `EnvelhecerMeses` direto)",
				a.Idade == idadeQ && a.MesesDaIdade == 2, Idd(a));
			Restaurar(a, reviver: true);   // a volta do admin (`AdminReviver`)
			Andar(37 * Min);
			AfirmarId("(Q4) ...e quem volta a vida NAO RECUPERA o tempo de morto: 37 min depois, so um mes a mais",
				!a.Ficha.dead && a.Idade == idadeQ && a.MesesDaIdade == 3, Idd(a));

			Ancorar(a, b, terceiro);
			idadeQ = a.Idade;
			idadeB = b.Idade;
			carimboQ = a.IdadeContadaAteMs;
			_deusesSemDono.Add(a.Id);   // o titulo, pela pergunta que o `EhDeusDaDestruicao` faz (sem gravar trono no disco)
			bool eraDeus = EhDeusDaDestruicao(a);
			try { Andar(6 * Hora); }
			finally { _deusesSemDono.Remove(a.Id); }
			AfirmarId("(Q5) O DEUS DA DESTRUICAO com o titulo NAO ENVELHECE: 6 h e a idade fica -- o carimbo anda",
				eraDeus && a.Idade == idadeQ && a.MesesDaIdade == 3 && a.IdadeContadaAteMs == carimboQ + 10 * 36 * Min,
				$"deus {eraDeus}, {Idd(a)}, ancora {carimboQ}");
			AfirmarId("(Q6) CONTROLE: o vivo comum ao lado fez um ano no mesmo tique", b.Idade == idadeB + 1, Idd(b));
			Andar(37 * Min);
			AfirmarId("(Q7) ...e sem o titulo volta a contar, sem recuperar: so um mes a mais", a.Idade == idadeQ && a.MesesDaIdade == 4, Idd(a));

			Ancorar(a, b, terceiro);
			idadeQ = a.Idade;
			idadeB = b.Idade;
			carimboQ = a.IdadeContadaAteMs;
			a.Livro.Dar(SkillTimeStoreG11);
			bool sabia = a.Livro.Sabe(SkillTimeStoreG11);
			try { Andar(6 * Hora); }
			finally { a.Livro.Esquecer(SkillTimeStoreG11); }
			AfirmarId("(Q8) QUEM SABE O TIME STORE (a idade presa) NAO ENVELHECE pelo relogio: 6 h e a idade fica -- o carimbo anda",
				sabia && a.Idade == idadeQ && a.MesesDaIdade == 4 && a.IdadeContadaAteMs == carimboQ + 10 * 36 * Min,
				$"sabia {sabia}, {Idd(a)}, ancora {carimboQ}");
			AfirmarId("(Q9) CONTROLE: o vivo comum ao lado fez um ano no mesmo tique", b.Idade == idadeB + 1, Idd(b));
			Andar(37 * Min);
			AfirmarId("(Q10) ...e sem a skill volta a contar, sem recuperar: so um mes a mais", a.Idade == idadeQ && a.MesesDaIdade == 5, Idd(a));

			Vestir(b, "Majin", 5000, 0);
			Ancorar(a, b, terceiro);
			Andar(6 * Hora);
			AfirmarId("(Q11) A RACA IMORTAL (Majin, auge 0) envelhece NO NUMERO, como antes: 5000 -> 5001",
				b.Idade == 5001 && Math.Abs(b.Ficha.Idade - 5001) < 1e-9, Idd(b));

			// ============================================================ S) a Sala do Tempo por cima
			GD.Print("[idade] -- S) a Sala do Tempo por cima --");
			Vestir(b, "Human", 74, 3);
			Ancorar(a, b, terceiro);
			mesa.TiqueEEntrega();
			string sigS = b.SigAtributos;
			double hpS = b.Ficha.hiddenpotential;
			List<string> sala = Ouvir(() => EnvelhecerNaSala(b));   // um ano da sala fechou (`HTC_AGE_PER_GAME_DAY`)
			AfirmarId("(S1) O HUMANO DE 74 FAZ 75 NA SALA (o lifespan: auge 50 x 1,5) e CONTINUA VIVO: o ano da sala nao mata mais",
				b.Idade == 75 && Math.Abs(b.Ficha.Idade - 75) < 1e-9 && !b.Ficha.dead && !b.Ficha.aged_out,
				$"{Idd(b)}, morto {b.Ficha.dead}, aged_out {b.Ficha.aged_out}");
			AfirmarId("(S2) ...e o ano da sala zera a assinatura da ficha lenta, como antes",
				sigS.Length > 0 && b.SigAtributos.Length == 0, $"{sigS.Length} -> {b.SigAtributos.Length} caracteres");
			AfirmarId("(S3) ...e o gancho conta a velhice desde a idade de ANTES (74): ele ouve que chegou ao fim da vida",
				OuviuInicio(sala, "Você chegou ao fim da vida da sua raça:"), Ultimos(sala));
			AfirmarId("(S4) ...e o ano da sala nao soma o potencial oculto", Math.Abs(b.Ficha.hiddenpotential - hpS) < 1e-6,
				$"{hpS:0} -> {b.Ficha.hiddenpotential:0}");
			Andar(37 * Min);
			AfirmarId("(S5) A SALA ENVELHECE POR CIMA DO RELOGIO: o ano da sala e o mes do relogio se somam -- 74a3m -> 75a4m",
				b is { Idade: 75, MesesDaIdade: 4 } && !b.Ficha.dead, Idd(b));
			Vestir(b, "Human", 25, 0);   // fora do lifespan: o sorteio nao o ve mais

			// ============================================================ J) a juventude e os outros escritores
			GD.Print("[idade] -- J) a juventude e os outros escritores da idade --");
			Ancorar(a, b, terceiro);
			mesa.TiqueEEntrega();
			List<string> admin = Ouvir(() => PorNaFicha(a, a, "Idade", "60"));
			AfirmarId("(J1) O ADMIN (`/set Idade 60`) escreve os dois campos e passa pelo gancho: ele ouve que passou do auge",
				a.Idade == 60 && Math.Abs(a.Ficha.Idade - 60) < 1e-9 && OuviuInicio(admin, "Você passou do auge da sua raça:"),
				$"{Idd(a)} | {Ultimos(admin)}");

			Ouvir(() => GatilhoCronicoG4(a));   // crava o ponto aos 60
			bool cravou = _pontoCronoG4.ContainsKey(a.Id);

			a.MesesDaIdade = 7;
			a.IdadeContadaAteMs = RelogioDaIdadeMs() - 30 * Min;   // 30 min do mes ja corridos no relogio
			int vividosJ = a.Ficha.anosDesdeACriacao;
			double hpJ = a.Ficha.hiddenpotential;
			long antesJ = RelogioDaIdadeMs();
			List<string> juv = Ouvir(() => Conceder(a, setDaBancada, DesejoId("juventude"), ""));
			long depoisJ = RelogioDaIdadeMs();
			AfirmarId("(J2) A JUVENTUDE DAS ESFERAS: o Humano de 60 anos e 7 meses volta a 25 anos e 0 meses, nos dois campos, e a frase diz 25",
				a is { Idade: 25, MesesDaIdade: 0 } && Math.Abs(a.Ficha.Idade - 25) < 1e-9
				&& juv.Contains("os anos escorrem de você: o seu corpo volta a ter 25."), $"{Idd(a)} | {Ultimos(juv)}");
			AfirmarId("(J3) ...e o carimbo vira AGORA: o resto do ano no relogio zera (eram 30 min corridos)",
				a.IdadeContadaAteMs >= antesJ && a.IdadeContadaAteMs <= depoisJ, $"entre {antesJ} e {depoisJ}: {a.IdadeContadaAteMs}");
			AfirmarId("(J4) ...e nao mexe nos anos desde a criacao nem no potencial oculto: a idade nova nao e tempo vivido",
				a.Ficha.anosDesdeACriacao == vividosJ && Math.Abs(a.Ficha.hiddenpotential - hpJ) < 1e-6,
				$"vividos {vividosJ} -> {a.Ficha.anosDesdeACriacao}, potencial {hpJ:0} -> {a.Ficha.hiddenpotential:0}");
			Andar(35 * Min);
			AfirmarId("(J5) ...e por isso 35 min depois ainda nao ha mes (com os 30 min de antes seriam 65: um mes)",
				a is { Idade: 25, MesesDaIdade: 0 }, Idd(a));
			mesa.TiqueEEntrega();
			bool chegouJ = mesa.Bombeia(() => c[0].UltimaFicha is { Idade: 25, MesesDaIdade: 0 }, 3000);
			AfirmarId("(J6) ...e a ficha lenta leva a idade nova pelo fio: o cliente le 25 anos e 0 meses",
				chegouJ, $"{c[0].UltimaFicha?.Idade}a{c[0].UltimaFicha?.MesesDaIdade}m");

			List<string> cronico = Ouvir(() => GatilhoCronicoG4(a));
			AfirmarId("(J7) O PONTO CRONICO (cravado aos 60) devolve a idade do ponto NOS DOIS CAMPOS e passa pelo gancho: ele ouve que passou do auge",
				cravou && a.Idade == 60 && Math.Abs(a.Ficha.Idade - 60) < 1e-9 && OuviuInicio(cronico, "Você passou do auge da sua raça:"),
				$"cravou {cravou}, {Idd(a)} | {Ultimos(cronico)}");

			a.Livro.Dar(SkillTimeStoreG11);
			a.Ficha.stuckage = 0;
			bool presa;
			int idadeSolta;
			List<string> timeStore;
			try
			{
				TickDoEfetorG11();   // aprender prende a idade de agora (60)
				presa = Math.Abs(a.Ficha.stuckage - 60) < 1e-9;
				Conceder(a, setDaBancada, DesejoId("juventude"), "");
				idadeSolta = a.Idade;
				timeStore = Ouvir(TickDoEfetorG11);
			}
			finally
			{
				a.Livro.Esquecer(SkillTimeStoreG11);
				a.Ficha.stuckage = 0;
				TickDoEfetorG11();
			}
			AfirmarId("(J8) O TIME STORE (idade presa aos 60) devolve a juventude pra 60 nos dois campos e passa pelo gancho: ouve que passou do auge",
				presa && idadeSolta == 25 && a.Idade == 60 && Math.Abs(a.Ficha.Idade - 60) < 1e-9 && OuviuInicio(timeStore, "Você passou do auge da sua raça:"),
				$"presa {presa}, solta {idadeSolta}, {Idd(a)} | {Ultimos(timeStore)}");

			List<string> extremo = Ouvir(() => Conceder(a, setDaBancada, DesejoId("juventude"), "extremo"));
			AfirmarId("(J9) A JUVENTUDE EXTREMA pede 10, abaixo do auge do Humano (50): fica com os 10, e a frase diz 10",
				a.Idade == 10 && Math.Abs(a.Ficha.Idade - 10) < 1e-9 && OuviuInicio(extremo, "os anos escorrem de você: o seu corpo volta a ter 10."),
				$"{Idd(a)} | {Ultimos(extremo)}");

			Vestir(b, "Saibaman", 14, 5);
			_ofertasDeJuventudeG8[b.Conta] = ("bancada_idade", 20, NowMs() + 60_000);
			List<string> g8 = Ouvir(() => ResponderJuventudeG8(b, true));
			AfirmarId("(J10) O RESTORE_YOUTH DO CARGO (oferta de 20) vai pelo funil da juventude: o Saibaman (auge 10) fica com 10 e 0 meses",
				b is { Idade: 10, MesesDaIdade: 0 } && Math.Abs(b.Ficha.Idade - 10) < 1e-9
				&& g8.Contains($"os anos escorrem de {b.Name}: o corpo dele volta a ter 10."), $"{Idd(b)} | {Ultimos(g8)}");

			Vestir(b, "Saibaman", 14, 5);
			b.Pos = a.Pos;   // diante do dragao, ao lado de quem pede
			bool mesmaZona = a.Zone.Hash == b.Zone.Hash;
			List<string> alheia = Ouvir(() => Conceder(a, setDaBancada, DesejoId("juventude_alheia"), b.Name));
			AfirmarId("(J11) A JUVENTUDE DE OUTRA PESSOA (pedida 25) nunca passa do auge: o Saibaman fica com 10, e a frase DELE diz 10",
				mesmaZona && b.Idade == 10 && Math.Abs(b.Ficha.Idade - 10) < 1e-9
				&& alheia.Contains("os anos escorrem de você: o seu corpo volta a ter 10.") && alheia.Contains($"{b.Name} volta ao auge."),
				$"mesma zona {mesmaZona}, {Idd(b)} | {Ultimos(alheia)}");

			Vestir(b, "Majin", 300, 0);
			List<string> majin = Ouvir(() => Conceder(b, setDaBancada, DesejoId("juventude"), ""));
			AfirmarId("(J12) A RACA IMORTAL (Majin, auge 0) fica com a idade pedida: 300 -> 25, e a frase diz 25",
				b.Idade == 25 && Math.Abs(b.Ficha.Idade - 25) < 1e-9 && majin.Contains("os anos escorrem de você: o seu corpo volta a ter 25."),
				$"{Idd(b)} | {Ultimos(majin)}");

			// a juventude PRA SI de quem tem o auge abaixo dos 25: a frase tem de dizer a idade que ficou, e nao a pedida
			Vestir(b, "Saibaman", 14, 5);
			List<string> propria = Ouvir(() => Conceder(b, setDaBancada, DesejoId("juventude"), ""));
			AfirmarId("(J13) A JUVENTUDE PRA SI do Saibaman (pedida 25, auge 10) fica com 10 -- e a frase diz 10, a idade que FICOU",
				b is { Idade: 10, MesesDaIdade: 0 } && Math.Abs(b.Ficha.Idade - 10) < 1e-9
				&& propria.Contains("os anos escorrem de você: o seu corpo volta a ter 10."), $"{Idd(b)} | {Ultimos(propria)}");
			Vestir(b, "Human", 25, 0);
		}
		catch (Exception e)
		{
			AfirmarId("(Z1) a bancada rodou ate o fim", false, e.ToString());
		}
		finally
		{
			AdiantoDoRelogioDeTeste = relogioAntes;
			_adiantoDoCeu = ceuAntes;
			// o calendario voltou os 10 meses da familia O: o dia e o mes ja vistos voltam junto (a mesma origem), senao o tique so
			// anunciaria o proximo mes dali a 10 meses
			PorAOrigemDoCalendario(_calendario.Origem);
			if (a != null)
			{
				_deusesSemDono.Remove(a.Id);
				_pontoCronoG4.Remove(a.Id);
			}
			if (b != null) _ofertasDeJuventudeG8.Remove(b.Conta);
			if (npc != null && _players.ContainsKey(npc.Id)) RemoverNpc(npc);
			mesa.Fecha();
			AdiantoDaIdadeDeTeste = 0;
			DadoDaVelhiceDeTeste = null;
			ApagarContasDaIdade();
			GD.Print($"[idade] ================ {_okDaIdade} OK, {_falhasDaIdade} FALHA(S) ================");
		}
	}
}
