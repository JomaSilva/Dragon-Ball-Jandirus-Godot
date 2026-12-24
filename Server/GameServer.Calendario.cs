using System.Text.Json;
using Godot;
using Jandirus.Core.Races;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// O CALENDARIO DO MUNDO, E A IDADE QUE ANDA COM ELE (dono, 2026-10-17) -- o `WorldClock.dm` e o `AgeCheck` do original. O pedido:
/// *"tinha um sprite de ovo, a idade avança quando apssar 1 ano ingame, se nao me engano no dm o ano eram 10 meses de 30 dias ingame
/// algo assim e tinhas os meses e o ano, faça tudo isso"* -- e logo depois, *"n esqueça q nas salas do tempo a pessoa envelhece mais
/// rapido mesmo com esse sistema de calendario"*.
///
/// A conta da data e do Core (<see cref="Calendario"/>). Aqui ficam as pecas do servidor:
///
///   1. A ORIGEM deste mundo (`calendario.json`): o dia da Terra do 1 de Luty do ano 1 -- o arquivo `Year` do DM. Nasce no primeiro
///      boot e morre na limpeza (`ZerarCalendario`, inscrito em `GameServer.Limpeza.cs`).
///   2. O TIQUE (`TickDoCalendario`, chamado pelo do ceu, uma vez por segundo): o dia que vira e anunciado a quem esta no jogo -- o
///      `"It is now [dia], [mes] the [n]"` do DM (`WorldClock.dm:34`) --, e o mes que vira anuncia a data com o ano.
///   3. O LOGIN (`AvisarDoCalendarioNoLogin`): ele ouve a data de hoje (o `src<<checkthetimeidiot()` do `AgeCheck`, `Aging.dm:112`).
///
/// ============================ A IDADE SAIU DO CALENDARIO (2026-12-02, o pedido 281) ============================
/// O dono: *"faca com q o personagem envelheca 1 ano a cada 6h ingame apos a criacao (envelhece mesmo offline) , mas n mude o calendario
/// nem o tempo de cada dia nem os bonus de treino da sala do tempo"*. Ate aqui a idade andava um decimo de ano por mes do calendario (1 ano
/// = 112 h reais); agora anda pelo RELOGIO DE VERDADE, 1 ano a cada 6 h desde a criacao, com o personagem dentro ou fora do jogo
/// (<see cref="ContarAIdade"/>, no login e no `TickFichas`). O calendario continua igual em tudo o mais -- so nao envelhece mais ninguem.
/// A SALA DO TEMPO ENVELHECE POR CIMA, como antes: la dentro o ano fecha a cada dia de jogo vezes a dilatacao (`EnvelhecerNaSala`, o
/// `HTC_AGE_PER_GAME_DAY` do DM), e o relogio de fora segue correndo -- a sala soma anos inteiros, o relogio soma meses.
/// E aqui mora tambem a VELHICE do pedido: o gancho de quem escreve a idade (<see cref="AIdadeMudou"/>) e o sorteio de hora em hora
/// (<see cref="SortearAVelhice"/>).
/// ================================================================================================================
///
/// O SAVE GUARDA `ServerPlayer.MesesDaIdade` e o carimbo `IdadeContadaAteMs`; o save de antes do pedido 281 volta com o carimbo zero e
/// comeca a contar no primeiro login (nao e retroativo).
/// </summary>
public sealed partial class GameServer
{
	private sealed class CalendarioNoDisco
	{
		/// <summary>O dia da Terra (`Calendario.DiaDaTerra`) em que este mundo nasceu: o 1 de Luty do ano 1.</summary>
		public long Origem;
	}

	private CalendarioNoDisco _calendario = new();

	private const string NomeDoArquivoDoCalendario = "calendario.json";
	private string CaminhoDoCalendario => System.IO.Path.Combine(_store?.Pasta ?? ".", NomeDoArquivoDoCalendario);

	/// <summary>
	/// O ULTIMO DIA E O ULTIMO MES QUE O TIQUE VIU. Nao vao pro disco: o boot anota onde o calendario esta sem anunciar nada.
	/// </summary>
	private long _diaVistoNoCalendario, _mesVistoNoCalendario;

	/// <summary>Que dia da Terra e agora (o dia vira na meia-noite dela).</summary>
	private long DiaDaTerraAgora => Calendario.DiaDaTerra(RelogioDaZona(ZoneKey.Premade("Earth")), TempoDoMundo);

	/// <summary>Quantos dias o calendario deste mundo ja correu (0 = o primeiro dia).</summary>
	internal long DiaDoCalendario => DiaDaTerraAgora - _calendario.Origem;

	/// <summary>A data de hoje.</summary>
	internal DataDoCalendario Hoje => Calendario.De(DiaDoCalendario);

	/// <summary>O mes do calendario de agora (0 = Luty do ano 1).</summary>
	internal long MesDoCalendario => Calendario.MesDe(DiaDoCalendario);

	/// <summary>A origem que vai pro cliente no `S2C.Ceu`: ele refaz a data com a mesma conta do Core.</summary>
	internal long OrigemDoCalendario => _calendario.Origem;

	/// <summary>O calendario deste mundo ja correu? A contagem binaria da limpeza: zero e o primeiro dia de um mundo novo.</summary>
	private bool CalendarioAndou => DiaDoCalendario > 0;

	// =====================================================================
	// O DISCO
	// =====================================================================
	/// <summary>
	/// LE A ORIGEM. O leitor ESVAZIA antes de ler (a devolucao da caixa da `--wipeteste` le de novo por cima). SEM ARQUIVO E MUNDO NOVO:
	/// hoje vira o 1 de Luty do ano 1, e a origem vai pro disco na hora -- como a semente (`CarregarSemente`), senao cada reinicio
	/// recomecaria o calendario. Vem DEPOIS da semente no boot e na devolucao: e ela que pergunta se a pasta e de um mundo velho.
	/// </summary>
	private void CarregarCalendario()
	{
		_calendario = new CalendarioNoDisco();
		bool leu = false;
		try
		{
			if (System.IO.File.Exists(CaminhoDoCalendario)
				&& JsonSerializer.Deserialize<CalendarioNoDisco>(System.IO.File.ReadAllText(CaminhoDoCalendario),
					   new JsonSerializerOptions { IncludeFields = true }) is { } lido)
			{
				_calendario = lido;
				leu = true;
			}
		}
		catch (Exception e)
		{
			GD.PushWarning($"[server] {NomeDoArquivoDoCalendario} ilegivel ({e.Message}) -- o calendario recomeca hoje, no 1 de Luty do ano 1");
		}

		if (!leu)
		{
			_calendario.Origem = DiaDaTerraAgora;
			SalvarCalendario();
		}
		_diaVistoNoCalendario = DiaDoCalendario;
		_mesVistoNoCalendario = MesDoCalendario;
		GD.Print($"[server] calendario: {(leu ? "" : "mundo novo -- ")}hoje e {Hoje.Extenso} (dia {DiaDoCalendario} deste mundo)");
	}

	private void SalvarCalendario()
	{
		if (_store == null) return;
		try
		{
			string tmp = CaminhoDoCalendario + ".tmp";
			System.IO.File.WriteAllText(tmp, JsonSerializer.Serialize(_calendario,
				new JsonSerializerOptions { IncludeFields = true, WriteIndented = true }));
			System.IO.File.Move(tmp, CaminhoDoCalendario, overwrite: true);
		}
		catch (Exception e) { GD.PushWarning($"[server] nao deu pra salvar {NomeDoArquivoDoCalendario}: {e.Message}"); }
	}

	/// <summary>
	/// A LIMPEZA: o mundo novo comeca hoje, no 1 de Luty do ano 1 -- o `fdel("Year")` da limpeza do DM (`SettingsDatum.dm:225`). So a
	/// memoria; o disco e da vassoura e da proxima gravacao.
	/// </summary>
	private void ZerarCalendario() => PorAOrigemDoCalendario(DiaDaTerraAgora);

	/// <summary>A ORIGEM NOVA, e o tique passa a ver dali -- o que mudou de data por fora do relogio nao se anuncia.</summary>
	private void PorAOrigemDoCalendario(long origem)
	{
		_calendario.Origem = origem;
		_diaVistoNoCalendario = DiaDoCalendario;
		_mesVistoNoCalendario = MesDoCalendario;
	}

	// =====================================================================
	// O TIQUE
	// =====================================================================
	/// <summary>
	/// O DIA E O MES QUE VIRAM, perguntados pelo tique do ceu (uma vez por segundo). O dia novo e anunciado a quem esta no jogo; o mes
	/// novo anuncia a data com o ano (o ano novo, com o nome dele) -- o `Years()` do DM. (2026-12-02, o pedido 281) A idade nao anda mais
	/// por aqui: ver <see cref="ContarAIdade"/>. Um salto de varios dias (o relogio adiantado) anuncia so o dia de chegada.
	/// O RELOGIO QUE VOLTA (um reinicio que perdeu o adianto do ceu) nao anuncia nada de novo: o mes ja visto so vira de novo quando o
	/// calendario passar dele.
	/// </summary>
	private void TickDoCalendario()
	{
		// (2026-10-31, o pedido 198) A PATRULHA GALACTICA carrega e pendura o tique dela daqui (o tique do ceu, uma vez por segundo): a pena de
		// quem esta preso e a cacada valem desde o boot, e nao so depois do primeiro crime. Ver `GameServer.PatrulhaGalactica.cs`.
		GarantirAPatrulha();
		// ...e a REARMA: o pulso de 10 Hz se desliga sozinho quando nenhuma agenda tem trabalho (o servidor vazio do boot), e sem este
		// religar a cacada e a prisao nunca mais andariam sozinhas -- a primeira rodada do robo mostrou isso: o procurado nocauteado nao ia preso.
		if (PatrulhaTemTrabalho) LigarPulso();
		long dia = DiaDoCalendario;
		if (dia == _diaVistoNoCalendario) return;
		bool voltou = dia < _diaVistoNoCalendario;
		_diaVistoNoCalendario = dia;
		if (voltou) return;

		long mes = Calendario.MesDe(dia);
		bool mesNovo = mes > _mesVistoNoCalendario;
		if (mesNovo) _mesVistoNoCalendario = mes;

		DataDoCalendario hoje = Calendario.De(dia);
		string frase = !mesNovo ? $"Hoje é {hoje.NomeDoDia}, {hoje.Dia} de {hoje.NomeDoMes}."
					 : hoje.Mes == 1 ? $"Começa o ano {hoje.Ano}! Hoje é {hoje.Extenso}."
					 : $"Começa o mês de {hoje.NomeDoMes}. Hoje é {hoje.Extenso}.";
		foreach (ServerPlayer pl in Jogadores.ToList())
			Avisar(pl, frase);

		// (2026-10-31, o pedido 198) O JORNAL GALACTICO do dia que acabou sai na virada -- ver `GameServer.JornalGalactico.cs`.
		PublicarOJornal(dia, hoje.Extenso);
	}

	// =====================================================================
	// A IDADE (2026-12-02, o pedido 281: 1 ano a cada 6 h de relogio)
	// =====================================================================
	/// <summary>
	/// (2026-12-02, o pedido 281) DEFEITO DE BANCADA, nao de jogo: quanto o relogio da idade esta adiantado. A idade tem relogio PROPRIO
	/// (<see cref="RelogioDaIdadeMs"/>) pra a bancada alheia que adianta o `NowMs()` em horas (o `AdiantoDoRelogioDeTeste`) nao envelhecer
	/// -- e matar -- os corpos dela. Zero em jogo, sempre.
	/// </summary>
	internal long AdiantoDaIdadeDeTeste;

	/// <summary>
	/// (2026-12-02, o pedido 281) O DADO DO SORTEIO DA VELHICE forcado pela bancada (um numero em [0, 1)), ou nulo -- o sorteio de verdade
	/// e o `_rng` sem semente, e bancada com acaso e bancada instavel. Nulo em jogo, sempre.
	/// </summary>
	internal Func<double>? DadoDaVelhiceDeTeste;

	/// <summary>(2026-12-02, o pedido 281) O relogio da idade: UTC em ms, mais o adianto de bancada. NAO e o `NowMs()` nem o `TempoDoMundo`.</summary>
	private long RelogioDaIdadeMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + AdiantoDaIdadeDeTeste;

	private double DadoDaVelhice() => DadoDaVelhiceDeTeste?.Invoke() ?? _rng.NextDouble();

	/// <summary>
	/// (2026-12-02, o pedido 281) CONTA A IDADE DESTE PERSONAGEM ATE AGORA -- o `AgeCheck` do DM, no relogio do dono: *"faca com q o
	/// personagem envelheca 1 ano a cada 6h ingame apos a criacao (envelhece mesmo offline)"*. Um mes de idade (o decimo de ano de
	/// `MesesDaIdade`) a cada 36 min de relogio desde o carimbo `IdadeContadaAteMs`; o resto do mes fica guardado no carimbo.
	///
	/// QUEM NAO ENVELHECE DEIXA O TEMPO PASSAR POR ELE: o morto e o Deus da Destruicao com o titulo (`Aging.dm:145`) -- o carimbo anda, a
	/// idade nao, e ninguem recupera depois. NAO E RETROATIVO: o carimbo zero (o save de antes do pedido 281) comeca a contar agora, com
	/// a idade que tem. O CALENDARIO NAO ENVELHECE MAIS NINGUEM: ele continua igual em tudo o mais.
	///
	/// Chamada no login (calada: o aviso sai com o mundo na tela, <see cref="AvisarDoCalendarioNoLogin"/>) e no `TickFichas`, pra todo
	/// jogador de verdade (NPC, bicho, companheiro e clone nao envelhecem). Devolve quantos anos fecharam.
	/// </summary>
	private int ContarAIdade(ServerPlayer pl, bool avisar)
	{
		long agora = RelogioDaIdadeMs();
		if (pl.IdadeContadaAteMs <= 0) pl.IdadeContadaAteMs = agora;   // nunca contado: comeca agora (zero meses corridos)
		long meses = Envelhecimento.MesesCorridos(pl.IdadeContadaAteMs, agora);
		if (meses == 0) return 0;
		pl.IdadeContadaAteMs += meses * Envelhecimento.MsPorMes;
		// O carimbo ja andou. O morto, o `EnvelhecerMeses` nao envelhece; o Deus da Destruicao e quem tem a idade PRESA pelo Time Store
		// (`TimeStoreG11`, que a devolve a cada tique: contado, ele faria aniversario a cada 6 h) param aqui.
		if (EhDeusDaDestruicao(pl) || pl.Livro.Sabe(SkillTimeStoreG11)) return 0;
		return EnvelhecerMeses(pl, meses, avisar);
	}

	/// <summary>
	/// (2026-12-23, o pedido 482) A IDADE QUE ELE TEM AGORA, com o personagem fora do jogo: a do save mais o que o relogio andou, sem gravar nada. A carta
	/// da tela de personagens mostra o corpo com que ele vai entrar. Quem nao envelhece aqui e quem nao envelhece no <see cref="ContarAIdade"/>.
	/// </summary>
	private int IdadeNaPorta(AccountSave acc, int slot)
	{
		if (acc.Slots[slot] is not { } c) return 0;
		if (c.IdadeContadaAteMs <= 0 || c.Ficha.dead || c.Skills.Contains(SkillTimeStoreG11)
			|| string.Equals(CargoDoPersonagem(acc.Conta, slot), Jandirus.Core.Ranks.KitDoDeus.Cargo, StringComparison.OrdinalIgnoreCase)) return c.Idade;
		return Envelhecimento.MaisMeses(c.Idade, c.MesesDaIdade, Envelhecimento.MesesCorridos(c.IdadeContadaAteMs, RelogioDaIdadeMs())).Idade;
	}

	/// <summary>A DATA DE HOJE pra quem entra, e os anos que passaram com ele fora -- e o que a velhice fez com ele nesse tempo.</summary>
	private void AvisarDoCalendarioNoLogin(ServerPlayer pl, int anosLaFora)
	{
		Avisar(pl, $"Hoje é {Hoje.Extenso}.");
		if (anosLaFora > 0 && !pl.Ficha.dead)
		{
			Avisar(pl, anosLaFora == 1
				? $"Um ano se passou enquanto você esteve fora: você tem {Envelhecimento.Anos(IdadeDoCorpo(pl))} agora."
				: $"{anosLaFora} anos se passaram enquanto você esteve fora: você tem {IdadeDoCorpo(pl)} anos agora.");
			// (2026-12-23, o pedido 482) a idade anda com ele fora, e e assim que a maioria cresce
			if (CorpoJovemDeVerdade(pl, pl.Idade - anosLaFora) != CorpoJovemDeVerdade(pl)) AvisarQueOCorpoMudou(pl);
			AvisarDaVelhice(pl, pl.Idade - anosLaFora);
		}
	}

	/// <summary>
	/// MESES DE IDADE A MAIS -- A PORTA UNICA de somar meses: os do relogio (<see cref="ContarAIdade"/>) e os de fora dele, o `Age += 0.1`
	/// do Growth Spurt e do Toque do Tempo (G2), que e exatamente um mes. Moram em `ServerPlayer.MesesDaIdade`, e por isso vao pro disco.
	/// MORTO NAO ENVELHECE (o dono, 2026-10-17: *"lembrando q morto n envelhece"*). O ano que fecha e contado (`Fighter.ContarOsAnos`),
	/// anunciado (se `avisar`) e passa pelo gancho <see cref="AIdadeMudou"/>. Devolve quantos anos fecharam. (`meses` pode ser grande: um
	/// ano fora do jogo sao 14.600 meses de idade.)
	/// </summary>
	private int EnvelhecerMeses(ServerPlayer pl, long meses, bool avisar = true)
	{
		if (pl.Ficha.dead) return 0;
		(int idade, int restantes, int anos) = Envelhecimento.MaisMeses(pl.Idade, pl.MesesDaIdade, meses);
		pl.MesesDaIdade = restantes;
		pl.SigAtributos = "";
		if (anos == 0) return 0;

		int antes = pl.Idade;
		pl.Idade = idade;
		pl.Ficha.Idade = IdadeDoCorpo(pl);   // (2026-12-23, o pedido 482) dentro de outro corpo a ficha e a dele, e o ano que virou e o dele tambem
		pl.Ficha.ContarOsAnos(anos);
		pl.Ficha.Statify();
		if (avisar) Avisar(pl, $"Você faz {Envelhecimento.Anos(IdadeDoCorpo(pl))}.");
		AIdadeMudou(pl, antes, avisar);
		return anos;
	}

	// =====================================================================
	// A VELHICE (2026-12-02, o pedido 281)
	// =====================================================================
	/// <summary>
	/// (2026-12-02, o pedido 281) O GANCHO DE TODO ESCRITOR DA IDADE DE JOGADOR -- chamado depois de `pl.Idade` e `pl.Ficha.Idade`
	/// escritos: o relogio (<see cref="EnvelhecerMeses"/>), a Sala do Tempo, os desejos de juventude, o Restore_Youth, o admin, o
	/// ponto cronico e o Time Store. Tudo o que a velhice faz e DERIVADO da idade, entao aqui so se conta ao mundo:
	/// o cabelo (o bit 4 do segundo byte de marcas do `S2C.PeerLook`) quando a idade cruza o auge, e os avisos. A ficha lenta vai
	/// sozinha: a assinatura dela leva a idade.
	///
	/// `avisar` falso e o LOGIN: o corpo ainda nao entrou na zona, a entrada ja manda a aparencia com o bit certo, e os avisos saem com o
	/// mundo na tela (<see cref="AvisarDoCalendarioNoLogin"/>).
	/// </summary>
	private void AIdadeMudou(ServerPlayer pl, int idadeDeAntes, bool avisar = true, (bool NaTela, bool DeVerdade)? jovemAntes = null)
	{
		if (!avisar) return;
		// (2026-12-22, o pedido 481) ...e quem completa a idade de adulto da raca cresce na tela de todo mundo (ou volta a ser jovem, pelo desejo
		// e pelo admin)
		// (2026-12-23, o pedido 482) ...o mundo ve o rosto (o imitado tambem); o aviso e do corpo de verdade. `jovemAntes`: ver `DarAIdade`
		(bool naTela, bool deVerdade) = jovemAntes ?? (JovemNaTela(pl, idadeDeAntes), CorpoJovemDeVerdade(pl, idadeDeAntes));
		if (naTela != JovemNaTela(pl) || Envelhecimento.PassouDoAuge(pl.Ficha.Race, IdadeDoCorpo(pl, idadeDeAntes))
				!= Envelhecimento.PassouDoAuge(pl.Ficha.Race, IdadeDoCorpo(pl)))
		{
			ReapresentarOCorpo(pl);
			CrescerOCorpoLargado(pl);
		}
		if (deVerdade != CorpoJovemDeVerdade(pl)) AvisarQueOCorpoMudou(pl);
		AvisarDaVelhice(pl, idadeDeAntes);
		// (2026-12-09, o pedido 355) ...E QUEM FICOU COM MENOS DE 18 PERDE O BEBE A CAMINHO -- todo escritor da idade passa por aqui (o
		// desejo de juventude, o admin, o Restore_Youth, o Time Store). Ver `GameServer.Filhos.cs`.
		MenorPerdeOsBebes(pl);
	}

	/// <summary>
	/// (2026-12-02, o pedido 281) O QUE A VELHICE FEZ COM ESTE CORPO desde a idade de antes -- so pro vivo, e so quando a idade SOBE: saiu
	/// do auge (o cabelo, a queda lenta do poder, os ganhos e o Ki), chegou ao lifespan (o sorteio e o poder), ou passou mais um ano inteiro dele.
	/// </summary>
	private void AvisarDaVelhice(ServerPlayer pl, int idadeDeAntes)
	{
		if (pl.Ficha.dead) return;
		string raca = pl.Ficha.Race;
		int idade = IdadeDoCorpo(pl);   // (2026-12-23, o pedido 482) as duas idades do corpo em uso, como a raca
		idadeDeAntes = IdadeDoCorpo(pl, idadeDeAntes);
		// (2026-12-03, o pedido 282) a queda lenta do poder entra no aviso, com o passo da raca (Humano 0,4% por ano, Saiyajin 0,25%)
		if (!Envelhecimento.PassouDoAuge(raca, idadeDeAntes) && Envelhecimento.PassouDoAuge(raca, idade))
			Avisar(pl, $"Você passou do auge da sua raça: o cabelo embranquece, o poder passa a cair "
					 + $"{Envelhecimento.QuedaPorAnoNoDeclinio(raca) * 100:0.####}% por ano até o fim da vida, os ganhos de BP caem "
					 + $"{(1 - Envelhecimento.GanhoDepoisDoAuge) * 100:0}% e todo custo de Ki fica {(1 - Envelhecimento.KiDepoisDoAuge) * 100:0}% menor.");

		if (!Envelhecimento.ChegouAoFimDaVida(raca, idade)) return;
		double chance = Envelhecimento.ChanceDeMorrerDeVelhice(raca, idade) * 100;
		// O PODER E O EFEITO INTEIRO DA IDADE (`PoderDaIdade`), e e isso que a ficha dele sente: (2026-12-03, o pedido 282) no ano em que
		// chega ao lifespan sao 10% a menos (x0,90), e 5% a mais por ano inteiro alem
		double debuff = (1 - Envelhecimento.PoderDaIdade(raca, idade, morto: false)) * 100;
		if (!Envelhecimento.ChegouAoFimDaVida(raca, idadeDeAntes))
			Avisar(pl, $"Você chegou ao fim da vida da sua raça: a cada hora no jogo há {chance:0}% de chance de morrer de velhice, e o seu "
					 + $"poder está {debuff:0.#}% menor. Só a juventude das Esferas do Dragão desfaz.");
		else if (Envelhecimento.AnosAlemDaVida(raca, idade) > Envelhecimento.AnosAlemDaVida(raca, idadeDeAntes))
			Avisar(pl, $"A velhice aperta: {chance:0}% de chance de morrer a cada hora, poder {debuff:0.#}% menor.");
	}

	/// <summary>
	/// (2026-12-02, o pedido 281) O SORTEIO DA VELHICE, de hora em hora no jogo -- o dono: *"quando ele atinge a idade de lifespan/expectativa
	/// de vida da raca, a cada 1 hora no jogo, o server vai checar se ele vai morrer pela idade, ao atingir o lifespan ele so tem 10% de
	/// chance de morrer, mas a cada 1 ano a mais essa chance sobe 5% ate ele morrer de velhice"*.
	///
	/// ============================ O RELOGIO E DO CORPO, E SO CONTA NO JOGO ============================
	/// No DM a velhice era corte seco (`if(Body<0.1)`, `Aging.dm:176-183`), perguntado no login e no virar do ano. Aqui e chance, e chance
	/// precisa de relogio: `MsDeVelhice` soma o tempo de relogio que o corpo passa NO JOGO, vivo, no fim da vida e no proprio corpo no mundo,
	/// e cada hora cheia e um sorteio (<see cref="Envelhecimento.ChanceDeMorrerDeVelhice"/>). Ele VAI PRO DISCO: relogar nao zera o relogio
	/// nem compra sorteio novo. A hora fora do jogo nao sorteia (o `VelhiceVistaEmMs` e so da sessao). NUM BOLSO (em transe, passageiro de
	/// uma fusao, absorvido -- `LugarFisicoDe`, a mesma pergunta da Sala do Tempo) o tempo nao conta, mas o acumulado fica. Abaixo do
	/// lifespan, ou morto, ele ZERA: e o *"recomecando quando ele atingir a idade do lifespan novamente"* da juventude. O SERVIDOR PARADO
	/// NAO E TEMPO NO JOGO: cada tique soma no maximo um minuto (<see cref="Envelhecimento.MaiorPassoDoSorteioMs"/>), e por isso nunca ha
	/// mais de um sorteio por tique.
	/// ===============================================================================================
	///
	/// (2026-12-23, o pedido 482) UM CORPO, UM SORTEIO: o hospede escondido espera, e quem anda no corpo dele e sorteado pela idade dele. O acumulado
	/// do proprio Neo Tuffle nao zera por ele entrar num corpo novo.
	///
	/// Roda no `TickFichas`, so pra jogador de verdade. Matar dentro do laco dele e seguro: o `Morrer` so arma a viagem (`AMorteAconteceu`).
	/// </summary>
	private void SortearAVelhice(ServerPlayer pl)
	{
		if (pl.PossuidoPor != 0) { pl.VelhiceVistaEmMs = 0; return; }
		bool noFim = !pl.Ficha.dead && Envelhecimento.ChegouAoFimDaVida(pl.Ficha.Race, IdadeDoCorpo(pl));
		if (!noFim || !LugarFisicoDe(pl).Equals(pl.Zone))
		{
			if (!noFim && pl.CorpoDaPosse == null) pl.MsDeVelhice = 0;
			pl.VelhiceVistaEmMs = 0;
			return;
		}

		long agora = RelogioDaIdadeMs();
		if (pl.VelhiceVistaEmMs > 0) pl.MsDeVelhice += Math.Clamp(agora - pl.VelhiceVistaEmMs, 0, Envelhecimento.MaiorPassoDoSorteioMs);
		pl.VelhiceVistaEmMs = agora;
		if (pl.MsDeVelhice < Envelhecimento.MsEntreSorteios) return;
		pl.MsDeVelhice -= Envelhecimento.MsEntreSorteios;
		if (DadoDaVelhice() < Envelhecimento.ChanceDeMorrerDeVelhice(pl.Ficha.Race, IdadeDoCorpo(pl))) MorrerDeVelhice(pl);
	}
}
