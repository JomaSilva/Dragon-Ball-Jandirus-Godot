using Godot;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// BANCADA `--calendarioteste` -- O CALENDARIO DO MUNDO (2026-10-17; reescrita em 2026-12-02, o pedido 281). O dono, em 2026-10-17: *"a
/// idade avanca quando apssar 1 ano ingame, se nao me engano no dm o ano eram 10 meses de 30 dias ingame algo assim e tinhas os meses e o
/// ano, faca tudo isso"*. E em 2026-12-02: *"faca com q o personagem envelheca 1 ano a cada 6h ingame apos a criacao (envelhece mesmo
/// offline) , mas n mude o calendario nem o tempo de cada dia"*.
///
/// DESDE O PEDIDO 281 O CALENDARIO NAO ENVELHECE NINGUEM: a idade anda pelo relogio de verdade, 1 ano a cada 6 h, e quem a prova e a
/// `--idadeteste`. Aqui ficam a data, a origem, os anuncios -- e a regua de que o mes e o ano do calendario viram SEM a idade andar.
///
/// O tempo anda pela MESMA manivela de producao das outras bancadas do ceu (`_adiantoDoCeu`, o relogio do universo), e quem vira o dia e
/// o mes e o tique de producao (`TickDoCeu`). O jogador entra pela porta (cliente cru).
///
///   A. A CONTA DO CORE: a data de cada dia (28 por mes, 10 meses por ano, os nomes do DM) e o mes corrido; e o ano que so conta (o
///      `ContarOsAnos` nao soma mais potencial: o banco do potencial e o do DU, 2026-10-26).
///   B. A ORIGEM: o boot deste mundo e o 1 de Luty do ano 1, o `calendario.json` guarda o dia da Terra e a leitura devolve o mesmo.
///   C. O DIA QUE VIRA e anunciado a quem esta no jogo.
///   D. O MES QUE VIRA anuncia a data com o ano -- e a idade de quem esta no jogo NAO anda (o pedido 281).
///   E. O ANO NOVO: o 1 de Luty anuncia o ano -- e a idade continua NAO andando.
/// As familias que provavam a idade pelo calendario (o jogador novo que comecava a contar no mes em que nascia, o mes que somava um mes
/// na idade, o ano que fechava, o tempo la fora em meses do calendario, o morto e o Deus que nao envelheciam, a morte de velhice no mes
/// que fechava os 75, a Sala do Tempo por cima, o Growth Spurt, o desejo de juventude e o contra-exemplo do calendario parado) sairam
/// daqui: a verdade nova delas mora na `--idadeteste` (e a morte de velhice, na `--velhiceteste`).
/// </summary>
public sealed partial class GameServer
{
	private bool _calendarioRodando, _calendarioJaRodou;
	private int _caOk, _caFalhou;

	private static readonly string[] ContasDaBancadaDoCalendario = ["bancada_calendario_um"];

	private void AfirmarCa(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _caOk++; GD.Print($"[calendario]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _caFalhou++; GD.PrintErr($"[calendario]   FALHA {nome}   [{detalhe}]"); }
	}

	private void ApagarContasDoCalendario()
	{
		if (_store == null) return;
		foreach (string conta in ContasDaBancadaDoCalendario)
			try
			{
				string caminho = System.IO.Path.Combine(_store.Pasta, conta + ".json");
				if (System.IO.File.Exists(caminho)) System.IO.File.Delete(caminho);
			}
			catch (Exception e) { GD.PushWarning($"[calendario] nao apaguei '{conta}': {e.Message}"); }
	}

	/// <summary>
	/// A MANIVELA DO TEMPO: o relogio do universo anda ate um pouco depois da meia-noite da Terra que abre o dia pedido do calendario, e o
	/// tique de producao do ceu roda uma vez -- e ele que vira o dia e o mes. (A `--idadeteste` a usa tambem: o calendario que anda nao
	/// envelhece.)
	/// </summary>
	private void AndarAteODiaDoCalendario(long alvo)
	{
		RelogioDoPlaneta terra = RelogioDaZona(ZoneKey.Premade("Earth"));
		double agora = terra.DiaLocal(TempoDoMundo) - _calendario.Origem;
		if (alvo > agora) _adiantoDoCeu += (alvo - agora + 0.01) * terra.SegundosPorDia;
		TickDoCeu();
	}

	/// <summary>Anda ate o primeiro dia do mes que fica tantos meses a frente do de hoje.</summary>
	private void AndarMesesDoCalendario(int meses) => AndarAteODiaDoCalendario((MesDoCalendario + meses) * Calendario.DiasPorMes);

	private static string IdadeEscrita(ServerPlayer? p) =>
		p == null ? "(sem corpo)" : $"{p.Idade}a{p.MesesDaIdade}m (ficha {p.Ficha.Idade:0.##}, contada ate {p.IdadeContadaAteMs})";

	public void RodarBancadaDoCalendario(int porta)
	{
		if (_calendarioRodando || _calendarioJaRodou) return;
		_calendarioRodando = _calendarioJaRodou = true;
		_caOk = _caFalhou = 0;
		GD.Print("[calendario] ================ O CALENDARIO (dono, 2026-10-17; sem a idade desde o pedido 281, 2026-12-02) ================");

		ApagarContasDoCalendario();
		var c = new ClienteCruDeTeste[ContasDaBancadaDoCalendario.Length];
		for (int i = 0; i < c.Length; i++) c[i] = new ClienteCruDeTeste();
		var mesa = new MesaDeClientesCrus(this, porta, c);
		string um = ContasDaBancadaDoCalendario[0];
		double ceuAntes = _adiantoDoCeu;
		long origemAntes = _calendario.Origem;
		try
		{
			// ============================================================ A) a conta do Core
			GD.Print("[calendario] -- A) a conta do Core --");
			AfirmarCa("(A1) O PRIMEIRO DIA e Suntag, 1 de Luty do ano 1; o setimo e Sondin; o oitavo volta a Suntag (a semana de `DayNames`)",
				Calendario.De(0).Extenso == "Suntag, 1 de Luty do ano 1" && Calendario.De(6).NomeDoDia == "Sondin"
				&& Calendario.De(7).Extenso == "Suntag, 8 de Luty do ano 1",
				$"{Calendario.De(0).Extenso} | {Calendario.De(6).Extenso} | {Calendario.De(7).Extenso}");
			AfirmarCa("(A2) O MES TEM 28 DIAS (`if(Days>=29)`): o dia 28 e Sondin, 28 de Luty, e o seguinte e o 1 de Sakavik",
				Calendario.De(27).Extenso == "Sondin, 28 de Luty do ano 1" && Calendario.De(28).Extenso == "Suntag, 1 de Sakavik do ano 1",
				$"{Calendario.De(27).Extenso} | {Calendario.De(28).Extenso}");
			AfirmarCa("(A3) O ANO TEM 10 MESES (`if(Month>=11)`): 28 de Alacritas do ano 1, depois o 1 de Luty do ano 2 -- e o mes corrido vai de 9 a 10",
				Calendario.De(279).Extenso == "Sondin, 28 de Alacritas do ano 1" && Calendario.De(280).Extenso == "Suntag, 1 de Luty do ano 2"
				&& Calendario.MesDe(279) == 9 && Calendario.MesDe(280) == 10,
				$"{Calendario.De(279).Extenso} | {Calendario.De(280).Extenso}");
			AfirmarCa("(A4) OS NOMES SAO OS DO DM: os sete dias e os dez meses, na ordem de `DayNames` e `MonthNames`",
				string.Join(",", Calendario.DiasDaSemana) == "Suntag,Veindin,Thordin,Kaidin,Dedin,Fradin,Sondin"
				&& string.Join(",", Calendario.Meses) == "Luty,Sakavik,Frieze,Saiya,Augustus,Plant,Yule,Propositus,Zenkin,Alacritas");
			var amostra = new Jandirus.Core.Stats.Fighter { BP = 1_000_000, UPMod = 3, hiddenpotential = 1 };
			amostra.ContarOsAnos(1);
			amostra.ContarOsAnos(0);
			amostra.ContarOsAnos(2);
			// (2026-10-26) o contra-exemplo e o mutante que devolve a soma ao ano (`ciclo.py` do ag/potencialfora): o defeito injetado que
			// a reproduzia saiu do jogo junto com o sistema antigo
			AfirmarCa("(A5) **O ANO NAO SOMA MAIS O POTENCIAL** (2026-10-26, o dono: o banco e o do DU): 1.000.000 de BP e Potential 3, um ano, "
					  + "zero e dois anos -- o banco fica em 1, e os anos vividos contam 3",
				Math.Abs(amostra.hiddenpotential - 1) < 1e-9 && amostra.anosDesdeACriacao == 3,
				$"banco {amostra.hiddenpotential:0}, vividos {amostra.anosDesdeACriacao}");
			var majinVelho = new Jandirus.Core.Stats.Fighter { BP = 1000, UPMod = 2, hiddenpotential = 1, Idade = 45_356_546 };
			majinVelho.ContarOsAnos(1);
			AfirmarCa("(A6) A IDADE DA FICHA NAO ENTRA: Majin criado com 45356546 anos que vive 1 ano conta 1 ano desde a criacao (e o estoque fica)",
				majinVelho.anosDesdeACriacao == 1 && Math.Abs(majinVelho.hiddenpotential - 1) < 1e-6
				&& Math.Abs(majinVelho.Idade - 45_356_546) < 1e-6,
				$"vividos {majinVelho.anosDesdeACriacao}, estoque {majinVelho.hiddenpotential:0}, idade {majinVelho.Idade:0}");

			// ============================================================ B) a origem
			GD.Print("[calendario] -- B) a origem deste mundo --");
			long origemDoBoot = _calendario.Origem;
			bool noDisco = System.IO.File.Exists(CaminhoDoCalendario);
			_calendario = new CalendarioNoDisco();   // a memoria some...
			CarregarCalendario();                    // ...e volta do arquivo
			AfirmarCa("(B1) O MUNDO NOVO NASCE NO 1 DE LUTY DO ANO 1: o boot gravou a origem (o dia da Terra) no `calendario.json`, e a leitura devolve a mesma",
				noDisco && origemDoBoot > 0 && _calendario.Origem == origemDoBoot && DiaDoCalendario is 0 or 1 && Hoje is { Ano: 1, Mes: 1 },
				$"origem {origemDoBoot} -> {_calendario.Origem}, hoje {Hoje.Extenso}");
			PorAOrigemDoCalendario(DiaDaTerraAgora);   // daqui em diante a bancada parte do primeiro dia, cravado

			// ============================================================ C) o dia que vira
			GD.Print("[calendario] -- C) o dia que vira e anunciado --");
			AndarAteODiaDoCalendario(2 * Calendario.DiasPorMes + 5);   // o mundo ja esta em Frieze quando ele entra
			ServerPlayer? pl = mesa.EntraNoMundo(c[0], um, "Calendario");
			AfirmarCa("(C0) PRECONDICAO: o jogador entrou pela porta -- Humano, 18 anos e 0 meses, num mundo que ja correu dois meses",
				pl is { Race: "Human", Idade: 18, MesesDaIdade: 0 } && MesDoCalendario == 2,
				$"{pl?.Race} {IdadeEscrita(pl)}, mes do calendario {MesDoCalendario}");
			if (pl == null) return;
			List<string> diaNovo = Ouvir(() => AndarAteODiaDoCalendario(DiaDoCalendario + 1));
			DataDoCalendario amanha = Hoje;
			AfirmarCa("(C1) O DIA QUE VIRA E ANUNCIADO a quem esta no jogo -- o `It is now [dia], [mes] the [n]` do DM, sem o ano",
				diaNovo.Contains($"Hoje é {amanha.NomeDoDia}, {amanha.Dia} de {amanha.NomeDoMes}."), Ultimos(diaNovo));

			// ============================================================ D) o mes que vira
			GD.Print("[calendario] -- D) o mes que vira, e a idade que nao anda com ele --");
			int idadeD = pl.Idade, mesesD = pl.MesesDaIdade;
			long carimboD = pl.IdadeContadaAteMs;
			List<string> mesNovo = Ouvir(() => AndarMesesDoCalendario(1));
			AfirmarCa("(D1) O MES QUE VIRA ANUNCIA A DATA COM O ANO (o `Years()` do DM)",
				mesNovo.Contains($"Começa o mês de {Hoje.NomeDoMes}. Hoje é {Hoje.Extenso}."), Ultimos(mesNovo));
			AfirmarCa("(D2) O MES DO CALENDARIO VIRA E A IDADE NAO ANDA (o pedido 281: a idade e do relogio, 1 ano a cada 6 h): os anos, os meses e o carimbo ficam",
				pl.Idade == idadeD && pl.MesesDaIdade == mesesD && Math.Abs(pl.Ficha.Idade - idadeD) < 1e-9 && pl.IdadeContadaAteMs == carimboD,
				$"{idadeD}a{mesesD}m -> {IdadeEscrita(pl)}");

			// ============================================================ E) o ano novo
			GD.Print("[calendario] -- E) o ano novo, e a idade que nao anda com ele --");
			AndarMesesDoCalendario(Calendario.MesesPorAno);   // um ano inteiro do calendario...
			long ateOAnoNovo = (MesDoCalendario / Calendario.MesesPorAno + 1) * Calendario.MesesPorAno - MesDoCalendario;
			List<string> anoNovo = Ouvir(() => AndarMesesDoCalendario((int)ateOAnoNovo));   // ...e ate o 1 de Luty seguinte
			AfirmarCa("(E1) O 1 DE LUTY ANUNCIA O ANO NOVO: 'Começa o ano N!' com a data",
				Hoje is { Mes: 1, Dia: 1 } && anoNovo.Contains($"Começa o ano {Hoje.Ano}! Hoje é {Hoje.Extenso}."), Ultimos(anoNovo));
			AfirmarCa("(E2) MAIS DE UM ANO DO CALENDARIO PASSOU E A IDADE NAO ANDOU: nem o ano, nem os meses, nem o carimbo",
				pl.Idade == idadeD && pl.MesesDaIdade == mesesD && Math.Abs(pl.Ficha.Idade - idadeD) < 1e-9 && pl.IdadeContadaAteMs == carimboD,
				$"{idadeD}a{mesesD}m -> {IdadeEscrita(pl)}, hoje {Hoje.Extenso}");
		}
		catch (Exception e)
		{
			AfirmarCa("(Z1) a bancada rodou ate o fim", false, e.ToString());
		}
		finally
		{
			mesa.Fecha();
			ApagarContasDoCalendario();
			// o ceu e a origem de antes da bancada (o tique ve o dia voltar e nao anuncia nada: ver `TickDoCalendario`)
			_adiantoDoCeu = ceuAntes;
			PorAOrigemDoCalendario(origemAntes);
			_calendarioRodando = false;
			GD.Print($"[calendario] ================ {_caOk} OK, {_caFalhou} FALHA(S) ================");
		}
	}
}
