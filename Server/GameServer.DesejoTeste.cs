using Godot;
using Jandirus.Core.Forms;
using Jandirus.Core.Magic;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// BANCADA DOS DESEJOS, DA LINGUA DOS DEUSES E DO PROCURADOR (`--desejoteste`).
///
/// ============================ O QUE SO DAQUI SE RESPONDE ============================
///   1. **A ESCADA DE PODER E A DO DM?** `log()` do BYOND e logaritmo NATURAL. Com `Log10` toda a
///      tabela acima do patamar 3 desapareceria em silencio -- e o jogo continuaria funcionando, com
///      tres desejos. Ancorada num numero conhecido.
///   2. **O PORUNGA E DIFERENTE DO SHENRON?** As duas metades: o set de 3 pedidos **nao** oferece
///      "Revive-All" nem "Kill Somebody", e o de 1 pedido **oferece**. Essa e a unica diferenca
///      mecanica entre os dois dragoes, e so a segunda metade prova que a lista nao esta vazia.
///   3. **O NAO-PORTADO COBRA?** As duas metades: pedir um desejo nao portado **nao** consome, e
///      pedir um portado **consome**. So a primeira ficaria verde num sistema que nunca conta nada.
///   4. **O CRIADOR SE AMPLIFICA?** As duas metades: o criador leva recusa, e um estranho leva o BP.
///   5. **O DESEJO DE REVIVER COBRA O PRECO DO CARGO?** A pergunta que a Fase 0 mandou medir. Medida
///      pelo RESULTADO: o morto volta **e** o `ResurrectedCount` dele NAO subiu -- e quem revive nao
///      cai morto. Mais a outra metade: quem morreu de VELHICE nao volta.
///   6. **O "MAIS FORTE DO UNIVERSO" E UM BUFF?** Nao: o BP dobra, a divida nasce, e adiantado o
///      relogio o **tique de producao** MATA e marca `aged_out`. Sem a terceira, o desejo mais caro
///      do jogo seria um presente.
///   7. **A LINGUA TEM OS EIXOS?** Cargo divino liga, cargo NAO divino nao liga; sangue Kai liga,
///      sangue comum nao liga. E os onze globais do DM resolvem pra um cargo deste port -- um global
///      orfao faria o cargo sair da lingua **calado**. (2026-12-07, o pedido 306) E o terceiro, a lingua
///      aprendida ouvindo: inteira liga, a 0,99 nao -- na conta, no `ConferirALingua`, no Super Shenron e
///      no recebedor da guarda; e a recusa e o placar de quem nao fala ensinam que ela se aprende.
///   8. **A LINGUA ESQUECE?** Nao: destituido, ela fica. E o `if(godtongue) return 1` do original.
///   9. **O PORTAO DO SUPER SHENRON MORDE?** Sem lingua, com as sete: recusa **e o ciclo nao anda**
///      (nada foi consumido). Com lingua: concede **e o ciclo anda**.
///  10. **A ORDEM DAS GUARDAS E A DO DM?** Com 3 de 7 e sem lingua, a frase e a DAS SETE. Invertida,
///      ninguem jamais leria a recusa que ENSINA o procurador.
///  11. **QUEM RECEBE O DESEJO?** O PEDINTE. Medido no bolso: o zeni entra no doador e **nao** no
///      falante.
///  12. **O FALANTE PODE TROCAR O DESEJO?** Nao, e esta e a prova que o dono pediu: o falante manda
///      `sdb_invocar sdb_supremo` e o que acontece e a RIQUEZA que o pedinte registrou -- e o pedinte
///      **nao** fica com a divida do supremo. As duas metades do mesmo tiro.
///  13. **A PROCURACAO SE REPASSA?** Nao (buraco A da Fase 0). E o pedinte pode RETOMAR.
///  14. **O PEDINTE FORA DO MUNDO?** Recusa, e **nada e consumido** (buraco B da Fase 0).
///  15. **O CORPO SAIYAJIN ABRE A ESCADA ROSE?** Medido no `Avaliar` de producao: antes a linha esta
///      fechada pra ele, depois nao esta -- e um Saiyajin de OUTRA classe continua fechado.
///      (2026-12-07, o pedido 307) E ele so se pede ao SUPER SHENRON: o pedido ao dragao comum e recusado
///      como desejo desconhecido, sem gastar nada nem tocar no Kaioshin, e o Super o concede pelo verbo
///      dele. O menu da estatua nao o oferece, e o set gravado com ele desligado ainda se refaz.
/// ================================================================================
///
/// ============================ AS TRES FAMILIAS COM DEFEITO INJETADO ============================
///   A. **O PORTAO DA LINGUA** -> reprova se o Super Shenron atender quem nao fala. Defeito injetado:
///      o campo `godtongue` ligado na mao. Prova que o criterio le O PORTAO, e nao "deu erro".
///   B. **A PROCURACAO NAO SE REPASSA** -> reprova se o procurador conseguir transferir. Defeito
///      injetado: a procuracao apagada. Prova que quem barra e a PROCURACAO, e nao "ele nao tem as
///      sete" -- que era a unica pergunta do DM.
///   C. **A VELHICE FECHA O REVIVE** -> reprova se um morto de velhice aparecer como alvo. Defeito
///      injetado: `aged_out` desligado. Prova que o filtro le o campo.
/// ==========================================================================================
///
///     Godot --headless --path . --host --rede 7978 --conta bancada_desejo --senha teste
///            --nome DesejoBanca --raca Namekian --desejoteste
/// </summary>
public partial class GameServer
{
	private bool _desejoDeTeste;

	private delegate void ChecagemDeDesejo(string nome, bool cond, string detalhe = "");

	/// <summary>Roda uma vez, no primeiro login. MEXE no mundo e no disco -- so com a flag.</summary>
	private void RodarBancadaDosDesejos(ServerPlayer pl)
	{
		GD.Print("\n===== BANCADA DOS DESEJOS, DA LINGUA E DO PROCURADOR =====");

		int ok = 0, falhou = 0;
		void Checa(string nome, bool cond, string detalhe = "")
		{
			if (cond) { ok++; GD.Print($"  OK   {nome}"); }
			else { falhou++; GD.PrintErr($"  FALHA {nome}   {detalhe}"); }
		}

		// ============================ O MUNDO VOLTA COMO ESTAVA ============================
		// Ela ergue estatuas, mata e ressuscita gente, troca a raca e a classe do testador, forja
		// corpos, mexe nos tronos, adianta o relogio do ceu e escreve nos dois arquivos das esferas.
		// Tudo fotografado aqui e devolvido no `finally`.
		// ==============================================================================
		var setsGuardados = new List<SetDeEsferas>(_sets);
		var esferasGuardadas = new List<Esfera>(_esferas);
		var supersGuardadas = _supers.Select(s => (s.Numero, s.Dono, s.DonoNome)).ToList();
		int cicloGuardado = _cicloDasSupers;
		double dormemGuardado = _supersDormemAte;   // (2026-12-10, o pedido 360) o descanso do Super Shenlong volta no fim
		(string bs, string bn, string bp2, string ba) benefGuardado =
			(_benefSig, _benefNome, _pedidoDoBenef, _alvoDoPedido);
		double ceuGuardado = _adiantoDoCeu;
		ZoneKey zonaGuardada = pl.Zone;
		Vec2 posGuardada = pl.Pos;
		string racaGuardada = pl.Race, classeGuardada = pl.Class;
		string racaMaeGuardada = pl.Ficha.ParentRace;
		double bpGuardado = pl.Ficha.BP, zeniGuardado = pl.Ficha.Zeni;
		int idadeGuardada = pl.Idade;
		bool linguaGuardada = pl.Ficha.godtongue;
		var tronosGuardados = new Dictionary<string, string>(_tronos, StringComparer.OrdinalIgnoreCase);
		var forjados = new List<ServerPlayer>();

		EscutaDosDesejos = [];
		EscutaDasSupers = [];
		List<string>? escutaDeAvisosAntes = EscutaDeAvisos;

		try
		{
			// =====================================================================
			// 1. A ESCADA DE PODER -- e ela e `log` NATURAL
			// =====================================================================
			// ANCORA CONHECIDA: com Wishs=1 e WishPower = e^2, `log(e^2)^2 + 1` = 2^2 + 1 = 5.
			double ancora = Desejos.PoderVerdadeiro(Math.E * Math.E, 1);
			Checa("o patamar sai de `log(max(Poder/Pedidos,1))^2 + 1` (WishTable.dm:117)",
				  Math.Abs(ancora - 5) < 0.0001, $"deu {ancora:0.####}, esperado 5");

			// A METADE QUE PEGA O `Log10`: com 100 e 1 pedido, o natural da ~22,2 e o decimal daria 5.
			// Com 5, a tabela pararia no patamar 5 e "Revive-All", "Kill Somebody" e "Imortalidade"
			// sumiriam do jogo sem uma linha de erro (o "Super Saiyajin" saiu da tabela: o pedido 357).
			double cem = Desejos.PoderVerdadeiro(100, 1);
			Checa("...e e logaritmo NATURAL, e nao base 10 (com Log10 a tabela pararia no patamar 5)",
				  cem > 20 && cem < 24, $"deu {cem:0.##} (Log10 daria 5)");

			// MAIS PEDIDOS = PEDIDOS MAIS FRACOS: e a unica coisa que o divisor faz.
			Checa("...e mais pedidos por invocacao BAIXAM o patamar de cada um",
				  Desejos.PoderVerdadeiro(1_000_000, 3) < Desejos.PoderVerdadeiro(1_000_000, 1));

			// =====================================================================
			// 2. O MENU -- a diferenca SHENRON x PORUNGA, as duas metades
			// =====================================================================
			const double poderAlto = 2_000_000;
			string[] shenron = [.. Desejos.Menu(poderAlto, 1, false, 100).Select(d => d.Id)];
			string[] porunga = [.. Desejos.Menu(poderAlto, 3, false, 100).Select(d => d.Id)];

			Checa("um set de 1 pedido OFERECE 'Revive-All' e 'Kill Somebody' (WishTable.dm:142)",
				  shenron.Contains("reviver_todos") && shenron.Contains("matar"),
				  string.Join(",", shenron));

			// ESTA E A METADE QUE VALE: o gate `Wishs<=2` e a UNICA diferenca mecanica entre os dois
			// dragoes, e o Porunga eterno tem 3 por define.
			Checa("...e o PORUNGA (3 pedidos) NAO oferece nenhum dos dois -- e a diferenca entre eles",
				  !porunga.Contains("reviver_todos") && !porunga.Contains("matar"),
				  string.Join(",", porunga));

			Checa("o desejo supremo so aparece se o criador o COMPROU (WishTable.dm:147-148)",
				  !shenron.Contains("supremo")
				  && Desejos.Menu(poderAlto, 1, true, 100).Any(d => d.Id == "supremo"));

			// (2026-12-09, o pedido 357) O SUPER SAIYAJIN SAIU DA TABELA -- o dono: *"tira os pedidos da esferas de poder liberar super
			// saiyajins"*. Nem o sangue 100% nem o patamar alto o trazem; o Super Shenron, que copia a tabela, mais abaixo. E o reset das
			// skills entrou, no patamar dos Marcos, em todo dragao.
			Checa("o 'Super Saiyajin' NAO esta em menu nenhum -- nem com 100% de sangue Saiyajin, nem com o supremo (o pedido 357)",
				  !Desejos.Todos.Any(d => d.Id == "super_saiyajin") && !shenron.Contains("super_saiyajin") && !porunga.Contains("super_saiyajin")
				  && !Desejos.Menu(poderAlto, 1, true, 100).Any(d => d.Id == "super_saiyajin"),
				  string.Join(",", shenron));
			Checa("...e o 'Resetar as skills' esta no Shenron e no Porunga, no patamar dos Marcos (o pedido 357)",
				  shenron.Contains(Desejos.IdDeResetarAsSkills) && porunga.Contains(Desejos.IdDeResetarAsSkills)
				  && Desejos.Todos.FirstOrDefault(d => d.Id == Desejos.IdDeResetarAsSkills)?.Patamar == 2,
				  string.Join(",", porunga));

			Checa("o 'Corpo de um Saiyajin' some do menu do Super quando ha PROCURACAO (:1598)",
				  Desejos.MenuDoSuper(true, false).Any(d => d.Id == "sdb_corpo_saiyajin")
				  && !Desejos.MenuDoSuper(true, true).Any(d => d.Id == "sdb_corpo_saiyajin"));

			Checa($"a tabela conta {Desejos.Portados} desejos portados e {Desejos.NaoPortados} nao portados",
				  Desejos.Portados > 0 && Desejos.NaoPortados > 0);

			// TODO NAO-PORTADO DIZ O PORQUE. Um "nao foi portado" sem motivo e uma recusa que nao ensina
			// nada -- e vira uma linha que ninguem sabe se ainda e verdade daqui a um ano.
			Checa("...e todo nao-portado carrega o MOTIVO por escrito",
				  Desejos.Todos.Where(d => !d.Portado).All(d => d.Falta.Length > 20),
				  string.Join(", ", Desejos.Todos.Where(d => !d.Portado && d.Falta.Length <= 20)
										  .Select(d => d.Id)));

			// =====================================================================
			// 3. O SET DE VERDADE -- ergue, acorda, invoca
			// =====================================================================
			_sets.RemoveAll(s => !s.Eterno);
			_esferas.RemoveAll(e => !_sets.Any(s => s.Id == e.Set));
			var terra = ZoneKey.Premade("Earth");
			MoveToZone(pl.Id, terra, PontoDeNascimento(terra));

			pl.Race = "Namekian";
			pl.Class = "Dragon clan";
			(pl.Livro ??= new Jandirus.Core.Skills.SkillBook()).Dar(Jandirus.Core.Skills.AcendedoresDoPort.EstatuaDoDragao);   // (2026-10-13) a estatua pede a skill dela -- ver `ErguerEstatua`
			_tronos["guardian"] = pl.Conta;
			pl.Ficha.BP = 5_000_000;
			pl.Ficha.Statify();

			ErguerEstatua(pl, "");
			SetDeEsferas? set = _sets.Find(s => !s.Eterno && s.Zona.Hash == terra.Hash);
			Checa("o verbo de producao ergueu a estatua e criou as sete",
				  set != null && _esferas.Count(e => e.Set == set.Id) == Esferas.Total);

			if (set == null) throw new InvalidOperationException("sem set: o resto da bancada nao roda");

			// TRES PEDIDOS, pra medir o consumo mais de uma vez sem re-erguer o set a cada desejo.
			set.Desejos = 3;
			_adiantoDoCeu += (set.AtivoEm - TempoDoMundo) + 5;
			Checa("...e passada a espera de nascimento elas ACORDAM", SetAtivo(set));

			// ---------------------------------------------------------------- o dragao de pe
			JuntarAsSete(pl, set);
			InvocarODragao(pl);
			Checa("com as sete reunidas o dragao SOBE (o plugue da Fase 1, agora ligado)",
				  _invocacoes.ContainsKey(set.Id));

			// =====================================================================
			// 4. O NAO-PORTADO NAO COBRA -- as duas metades
			// =====================================================================
			int pedidosAntes = set.Pedidos;
			PedirDesejo(pl, "alma");
			Checa("um desejo NAO PORTADO nao consome pedido (o caminho das tecnicas nao portadas)",
				  set.Pedidos == pedidosAntes, $"{pedidosAntes} -> {set.Pedidos}");
			Checa("...e o dragao continua de pe pra ele pedir outra coisa",
				  _invocacoes.ContainsKey(set.Id));

			// A OUTRA METADE: um desejo PORTADO consome. Sem ela, "nao consome" seria indistinguivel de
			// um contador quebrado.
			double zeniAntes = pl.Ficha.Zeni;
			EscutaDosDesejos!.Clear();
			PedirDesejo(pl, "dinheiro");
			Checa("...e um desejo PORTADO consome (senao 'nao consome' nao quer dizer nada)",
				  set.Pedidos == pedidosAntes + 1, $"{pedidosAntes} -> {set.Pedidos}");
			// (2026-10-22) A FORCA DIVIDIDA: este set tem 3 pedidos, e cada um vale um terco da forca dele
			// (2026-12-09, o pedido 359) ...e a riqueza das esferas comuns sao 3.000.000 divididos pelos pedidos que o set TEM: 1.000.000 aqui
			const double riquezaDoSet = 1_000_000;
			Checa($"...e a riqueza entrou: +{riquezaDoSet:N0} zeni -- um terco dos 3.000.000, os 3 milhoes divididos pelos 3 pedidos do set (o pedido 359)",
				  set.Desejos == 3 && Math.Abs(pl.Ficha.Zeni - (zeniAntes + riquezaDoSet)) < 1,
				  $"PRECONDICAO o set tem {set.Desejos} pedidos (3); {zeniAntes:N0} -> {pl.Ficha.Zeni:N0}");

			// ============================ E O MUNDO OUVIU ============================
			// Todo desejo do original e anunciado (`to_chat(view(originator), ...)` em cada ramo, e
			// `to_chat(world, ...)` nos grandes) -- e isso **e mecanica**, e nao enfeite: um desejo que
			// acontece em silencio nao da a ninguem a chance de reagir a ele. Esta e a linha que le a
			// `EscutaDosDesejos`; sem ela o canal seria mais um campo escrito pra ninguem.
			// =====================================================================
			Checa("...e o MUNDO ouviu o pedido (o anuncio de cada desejo, e nao so o efeito)",
				  EscutaDosDesejos.Any(t => t.Contains("RIQUEZA", StringComparison.OrdinalIgnoreCase)
										 && t.Contains(pl.Name, StringComparison.Ordinal)),
				  string.Join(" | ", EscutaDosDesejos));

			// =====================================================================
			// 5. O BLOQUEIO DO CRIADOR -- as duas metades
			// =====================================================================
			// O testador E o criador deste set: ele nao pode pedir "poder".
			double bpAntes = pl.Ficha.BP;
			PedirDesejo(pl, "poder");
			Checa("o CRIADOR do set nao amplifica a si mesmo (WishTable.dm:199 e :207)",
				  Math.Abs(pl.Ficha.BP - bpAntes) < 1, $"{bpAntes:N0} -> {pl.Ficha.BP:N0}");
			Checa("...e a recusa ENCERRA a invocacao, como o `break` do original (:173)",
				  !_invocacoes.ContainsKey(set.Id));

			// A OUTRA METADE: um ESTRANHO recebe. Forjado com assinatura propria -- e a assinatura que
			// o bloqueio compara (`CreatorSig`), e nao o nome.
			ServerPlayer estranho = Forjar("bancada: o estranho", pl.Pos, terra, "bancada_desejo_b");
			forjados.Add(estranho);
			estranho.Ficha.BP = 1_000_000;

			// `Tick()` E NAO `Statify()`: quem recalcula o `relBPmax` (o teto pessoal de treino) e o
			// `PowerLevel`, e o `CapCheck` do desejo de "Poder" LE esse teto. Escrever o BP e chamar so o
			// `Statify` deixa o teto colado no BP antigo -- e o `CapCheck` devolve ZERO. A bancada leu
			// "1.000.000 -> 1.000.000" e chamou o desejo de quebrado; o quebrado era o corpo de teste.
			// (Em jogo isso nao aparece: o tique do servidor roda o `PowerLevel` todo quadro.)
			estranho.Ficha.Tick();

			// as sete vao pro estranho e ele invoca -- pelo helper, que DERRUBA o dragao anterior
			PorODragaoDePe(estranho, set);
			// (2026-10-29, o pedido 156) O PODER E A LIBERACAO DO POTENCIAL: o estranho guarda um banco (o que o treino guardaria) pra soltar
			estranho.Ficha.hiddenpotential = 200_000;
			double bpEstranhoAntes = estranho.Ficha.BP;
			PedirDesejo(estranho, "poder");
			Checa("...e quem NAO e o criador recebe o poder (senao o bloqueio seria 'ninguem pede')",
				  estranho.Ficha.BP > bpEstranhoAntes,
				  $"{bpEstranhoAntes:N0} -> {estranho.Ficha.BP:N0}");

			// ============================ O NUMERO SO COM SCOUTER (dono, 2026-10-12) ============================
			// A frase do desejo dizia "sobe de A para B" a qualquer um. A regra principal do BP: em numero so pra
			// quem tem medidor; os outros ouvem o quanto cresceram (`PoderNaFrase`). Medido no texto que o
			// desejo de poder de producao manda (o `DesejoDePotencial`, desde 2026-10-29), tres vezes -- cada rodada anota o antes e o depois DELA, porque o
			// desejo mexe no poder de novo.
			// ====================================================================================================
			var rodadas = new List<(double Antes, double Depois)>();
			var (semScouter, comScouter, comDefeito) = AsTresLeiturasDoPoder(estranho, () =>
			{
				estranho.Ficha.Tick();   // o teto de treino acompanha o BP novo -- ver a nota do `Tick`, acima
				estranho.Ficha.hiddenpotential = 200_000;   // (2026-10-29) cada leitura solta um banco
				double a = estranho.Ficha.BP;
				DesejoDePotencial(estranho, set);
				rodadas.Add((a, estranho.Ficha.BP));
			});
			Checa("SEM scouter, o desejo de poder diz o quanto ele cresceu e NAO traz o numero de antes nem o de depois",
				  Disse(semScouter, "você se sente") && !TrazOPoder(semScouter, rodadas[0].Antes)
				  && !TrazOPoder(semScouter, rodadas[0].Depois), Ultimos(semScouter));
			Checa("COM o scouter ligado, a mesma frase traz os dois numeros",
				  TrazOPoder(comScouter, rodadas[1].Antes) && TrazOPoder(comScouter, rodadas[1].Depois), Ultimos(comScouter));
			Checa("(defeito injetado: o numero sem medidor) sem scouter a frase volta a trazer o numero -- a regua de cima reprovaria",
				  TrazOPoder(comDefeito, rodadas[2].Depois), Ultimos(comDefeito));

			// =====================================================================
			// 6. O DESEJO DE REVIVER -- a pergunta que a Fase 0 mandou medir
			// =====================================================================
			ServerPlayer morto = Forjar("bancada: o caido", pl.Pos, terra, "bancada_desejo_c");
			forjados.Add(morto);
			morto.Combate.Morrer(ignorarSeguro: true);
			int contagemAntes = morto.Ficha.ResurrectedCount;

			PorODragaoDePe(pl, set);
			PedirDesejo(pl, "reviver " + morto.Name);

			Checa("o desejo RESSUSCITA de verdade (pelo `Combate.Reviver` de producao)",
				  !morto.Ficha.dead);

			// ============================ A METADE QUE A FASE 0 PEDIU, E ELA E A DECISAO ============================
			// O DM chama `ReviveMe()` direto (`WishTable.dm:229`) e **nao encosta** no `ResurrectedCount`;
			// quem soma nele e so o verb de CARGO (`OtherworldRankSkills.dm:237`), e e la que mora o
			// preco ("a partir da 2a volta, quem ressuscita morre no lugar"). Se a Fase 2 tivesse reusado
			// o `RessuscitarG4` "porque ja existe", esta linha ficaria vermelha -- e a de baixo tambem.
			// ==================================================================================================
			Checa("...e NAO cobra o preco do cargo: `ResurrectedCount` nao subiu (ProceduralSpace.dm:1614)",
				  morto.Ficha.ResurrectedCount == contagemAntes,
				  $"{contagemAntes} -> {morto.Ficha.ResurrectedCount}");
			Checa("...e quem pediu NAO morreu no lugar (o castigo do cargo nao alcanca a esfera)",
				  !pl.Ficha.dead);

			// FAMILIA C -- a velhice fecha o revive, com defeito injetado.
			ServerPlayer velho = Forjar("bancada: o ancião", pl.Pos, terra, "bancada_desejo_d");
			forjados.Add(velho);
			velho.Combate.Morrer(ignorarSeguro: true);
			velho.Ficha.aged_out = true;

			bool VelhiceNaoVolta()
			{
				EscutaDeAvisos = [];
				try
				{
					PorODragaoDePe(pl, set);
					PedirDesejo(pl, "reviver " + velho.Name);
					return velho.Ficha.dead;   // continua morto: nem o dragao traz de volta
				}
				finally { EscutaDeAvisos = null; }
			}

			MutacaoDeDesejo(Checa,
				"quem morreu de VELHICE nao volta por desejo nenhum (WishTable.dm:222)",
				"a marca `aged_out` desligada",
				VelhiceNaoVolta,
				() => velho.Ficha.aged_out = false,
				() => { velho.Ficha.aged_out = true; velho.Combate.Morrer(ignorarSeguro: true); });

			// =====================================================================
			// 7. MARCOS -- uma vez por vida, as duas metades
			// =====================================================================
			pl.Ficha.wishedpoints = 0;
			int marcosAntes = pl.Livro?.MarcosLivres ?? 0;
			PorODragaoDePe(pl, set);
			PedirDesejo(pl, "marcos");
			// (2026-10-22) os 2 Marcos do DM na forca dividida deste set de 3 pedidos: 1 (`Desejos.MarcosDoFator`, nunca menos de 1)
			Checa($"o desejo de Marcos da {MarcosNoDragao(set)} neste set de 3 pedidos (os {Desejos.MarcosDoDesejo} do WishTable.dm:367-370, na forca dividida)",
				  (pl.Livro?.MarcosLivres ?? 0) == marcosAntes + MarcosNoDragao(set) && MarcosNoDragao(set) == 1,
				  $"{marcosAntes} -> {pl.Livro?.MarcosLivres}");

			int pedidosDepois = set.Pedidos;
			PedirDesejo(pl, "marcos");
			Checa("...e a SEGUNDA vez e recusada, sem consumir pedido (uma vez por vida)",
				  (pl.Livro?.MarcosLivres ?? 0) == marcosAntes + MarcosNoDragao(set)
				  && set.Pedidos == pedidosDepois,
				  $"marcos {pl.Livro?.MarcosLivres}, pedidos {pedidosDepois} -> {set.Pedidos}");

			// =====================================================================
			// 8. "O MAIS FORTE DO UNIVERSO" -- as TRES metades
			// =====================================================================
			set.TemSupremo = true;
			PorODragaoDePe(estranho, set);

			double maiorDoMundo = _players.Values.Max(o => o.Ficha.BP);
			PedirDesejo(estranho, "supremo");

			Checa($"o supremo poe o BP no DOBRO do maior do jogo (SW_STRONGEST_MULT 2)",
				  estranho.Ficha.BP >= maiorDoMundo * Desejos.MultiplicadorDoSupremo - 1,
				  $"maior {maiorDoMundo:N0} -> {estranho.Ficha.BP:N0}");

			Checa("...e a DIVIDA nasce junto (`sw_doom_year`) -- sem ela seria um buff de graca",
				  estranho.Ficha.sw_doom_year > TempoDoMundo);

			// A TERCEIRA METADE, E A QUE IMPORTA: adiantar o relogio e deixar o TIQUE DE PRODUCAO cobrar.
			// Sem ela, "tem prazo" seria indistinguivel de "o prazo nunca chega" (corolario 0.7).
			_adiantoDoCeu += (estranho.Ficha.sw_doom_year - TempoDoMundo) + 5;
			TickDasEsferas();
			Checa("...e vencido o prazo o TIQUE cobra: ele MORRE",
				  estranho.Ficha.dead);
			Checa("...e a morte e de VELHICE (`aged_out`): nem as Super Esferas a desfazem",
				  estranho.Ficha.aged_out);

			// O SUPREMO TAMBEM SO DIZ O NUMERO A QUEM TEM SCOUTER -- as mesmas tres leituras, no `DesejoSupremo` de
			// producao. O corpo e o que acabou de morrer do proprio desejo (a frase nao pergunta se ele esta vivo);
			// o poder e o prazo dele voltam ao que eram no fim, pra as secoes de baixo nao herdarem o dobro do dobro.
			double bpDoSupremo = estranho.Ficha.BP, prazoDoSupremo = estranho.Ficha.sw_doom_year;
			rodadas.Clear();
			(semScouter, comScouter, comDefeito) = AsTresLeiturasDoPoder(estranho, () =>
			{
				// (2026-10-21) CADA LEITURA PARTE DO MESMO PODER. O supremo dobra o mais forte, e as tres em cadeia (91 mi, 183 mi, 366 mi)
				// passavam do teto do vidro (`Scouter.TetoDeLeitura`, 100 mi, desde 2026-10-18) justo na leitura COM scouter: ele marcava
				// "???", a frase saia sem numero (o certo) e esta bancada ficou vermelha desde 2026-10-19.
				estranho.Ficha.BP = bpDoSupremo;
				estranho.Ficha.Statify();
				double a = estranho.Ficha.BP;
				DesejoSupremo(estranho, set, estranho);
				rodadas.Add((a, estranho.Ficha.BP));
			});
			estranho.Ficha.BP = bpDoSupremo;
			estranho.Ficha.sw_doom_year = prazoDoSupremo;
			estranho.Ficha.Statify();
			Checa("SEM scouter, o supremo diz quantas vezes ele ficou mais forte e NAO traz o numero do poder absoluto",
				  Disse(semScouter, "queima nas suas veias") && Disse(semScouter, "mais forte")
				  && !TrazOPoder(semScouter, rodadas[0].Depois), Ultimos(semScouter));
			Checa("COM o scouter ligado, o numero aparece", TrazOPoder(comScouter, rodadas[1].Depois), Ultimos(comScouter));
			Checa("(defeito injetado: o numero sem medidor) sem scouter o numero volta -- a regua de cima reprovaria",
				  TrazOPoder(comDefeito, rodadas[2].Depois), Ultimos(comDefeito));

			// =====================================================================
			// 9. A LINGUA DOS DEUSES -- os TRES eixos, cada um com as duas metades
			// =====================================================================
			GD.Print("  -- a lingua dos deuses --");

			// (a) OS ONZE GLOBAIS DO DM RESOLVEM PRA UM CARGO DESTE PORT.
			// Um global orfao nao quebra nada: o cargo continua existindo e simplesmente sai da lingua,
			// em silencio. E exatamente por isso esta linha existe.
			string[] orfaos = [.. LinguaDosDeuses.GlobaisSemCargo];
			Checa($"os {LinguaDosDeuses.GlobaisDivinos.Length} cargos divinos do `divine_rank_now` "
				+ "acham cargo neste port", orfaos.Length == 0, "orfaos: " + string.Join(", ", orfaos));

			// (b) EIXO CARGO -- as duas metades.
			ServerPlayer kaio = Forjar("bancada: o Kaio", pl.Pos, terra, "bancada_desejo_e");
			forjados.Add(kaio);
			kaio.Race = "Human";
			kaio.Ficha.ParentRace = "";

			_tronos["turtle"] = kaio.Conta;
			ConferirALingua(kaio);
			Checa("um cargo NAO divino (Eremita Tartaruga) NAO ensina a lingua",
				  !kaio.Ficha.godtongue);

			_tronos.Remove("turtle");
			_tronos["nkai"] = kaio.Conta;
			ConferirALingua(kaio);
			Checa("...e um cargo DIVINO (Kaio do Norte) ensina", kaio.Ficha.godtongue);

			// (c) ELA NUNCA SE ESQUECE -- `if(godtongue) return 1` (WishTable.dm:38).
			_tronos.Remove("nkai");
			ConferirALingua(kaio);
			Checa("...e DESTITUIDO ele continua falando ('rank divino atual ou PASSADO')",
				  kaio.Ficha.godtongue);

			// (d) EIXO SANGUE -- as duas metades. E o eixo que a Fase 0 avisou que seria esquecido.
			ServerPlayer humano = Forjar("bancada: o humano", pl.Pos, terra, "bancada_desejo_f");
			forjados.Add(humano);
			humano.Race = "Human";
			ConferirALingua(humano);
			Checa("sangue comum NAO fala a lingua", !humano.Ficha.godtongue);

			ServerPlayer sangue = Forjar("bancada: o Kai de sangue", pl.Pos, terra, "bancada_desejo_g");
			forjados.Add(sangue);
			sangue.Race = "Kai";
			sangue.Ficha.Race = "Kai";
			ConferirALingua(sangue);
			Checa("...e a RACA Kai nasce falando, sem cargo nenhum (WishTable.dm:39)",
				  sangue.Ficha.godtongue);

			ServerPlayer meio = Forjar("bancada: o meio-Demigod", pl.Pos, terra, "bancada_desejo_h");
			forjados.Add(meio);
			meio.Race = "Human";
			meio.Ficha.ParentRace = "Demigod";
			ConferirALingua(meio);
			Checa("...e o `Parent_Race` conta tambem (metade do teste do DM, e a que se esquece)",
				  meio.Ficha.godtongue);

			// (e) (2026-12-07, o pedido 306) EIXO DA LINGUA APRENDIDA -- o dono: *"mesmo aprendendo a lingua dos deuses nao da pra usar as super
			// esferas, somente quem nasce ta conseguindo, corrija"*. O limiar e o do `Linguas.PodeFalar` (>= 1): a conta pura, sem cargo nem
			// sangue, e depois a porta de producao (o `ConferirALingua` do login e da coroacao) num Humano forjado, com as duas metades.
			Checa("(306) A CONTA PURA DO PORTAO, sem cargo nem sangue -- a lingua aprendida a 0,99 nao liga, e a 1,0 liga",
				  !LinguaDosDeuses.Reavaliar(false, "", "Human", "", 0.99) && LinguaDosDeuses.Reavaliar(false, "", "Human", "", 1.0),
				  $"0,99 -> {LinguaDosDeuses.Reavaliar(false, "", "Human", "", 0.99)}, 1,0 -> {LinguaDosDeuses.Reavaliar(false, "", "Human", "", 1.0)}");
			ServerPlayer aprendiz = Forjar("bancada: o aprendiz", pl.Pos, terra, "bancada_desejo_306a");
			forjados.Add(aprendiz);
			aprendiz.Ficha.Linguas[Jandirus.Core.Races.Linguas.DosDeuses] = 0.99;
			List<string> comQuase = Ouvir(() => ConferirALingua(aprendiz));
			bool quaseFala = aprendiz.Ficha.godtongue;
			aprendiz.Ficha.Linguas[Jandirus.Core.Races.Linguas.DosDeuses] = 1;
			List<string> comInteira = Ouvir(() => ConferirALingua(aprendiz));
			Checa("(306) QUEM APRENDEU A LINGUA INTEIRA OUVINDO PASSA A FALA-LA pelo `ConferirALingua` (o do login e da coroacao), com a frase "
				+ "de quem aprende -- e a 0,99 continua sem ela",
				  !quaseFala && !comQuase.Contains(LinguaDosDeuses.FraseAoAprender)
				  && aprendiz.Ficha.godtongue && comInteira.Contains(LinguaDosDeuses.FraseAoAprender),
				  $"0,99: fala {quaseFala} ({Ultimos(comQuase)}) | 1,0: fala {aprendiz.Ficha.godtongue} ({Ultimos(comInteira)})");
			_players.Remove(aprendiz.Id);
			ZoneList(aprendiz.Zone.Hash).Remove(aprendiz);

			// =====================================================================
			// 10. O PORTAO DO SUPER SHENRON
			// =====================================================================
			GD.Print("  -- o Super Shenlong --");

			// (palco) O ELENCO DAQUI ESTA NA TERRA, e o dragao so e chamado ao lado de uma Super Esfera (`set src in
			// oview(2)`, `ProceduralSpace.dm:1580`): quem mede o LUGAR e a `--validacoesteste`, e a corrente inteira,
			// de esfera em esfera, e a `--avessoteste`. Daqui ate o fim esta bancada mede as sete, a lingua e a
			// procuracao com o portao de lugar aberto -- e ele volta a fechar no `finally`.
			SuperShenronDeQualquerLugarDeTeste = true;

			ServerPlayer mudo = Forjar("bancada: o mudo", pl.Pos, terra, "bancada_desejo_i");
			forjados.Add(mudo);
			mudo.Race = "Human";
			mudo.Ficha.ParentRace = "";
			mudo.Ficha.godtongue = false;

			// A ORDEM DAS GUARDAS: com 3 de 7 e sem lingua, a frase tem que ser a DAS SETE.
			DarSupers(mudo, 3);
			EscutaDeAvisos = [];
			ChamarOSuperShenron(mudo, "");
			bool falouDasSete = EscutaDeAvisos.Any(t => t.Contains("de 7") || t.Contains("das 7"));
			bool falouDaLingua = EscutaDeAvisos.Any(t => t.Contains("LÍNGUA DOS DEUSES"));
			EscutaDeAvisos = null;
			Checa("com 3 de 7 a recusa e a DAS SETE, e nao a da lingua (a ordem do DM, :1584 antes de :1587)",
				  falouDasSete && !falouDaLingua);

			// SEM LINGUA, COM AS SETE: recusa, e o ciclo NAO anda.
			DarSupers(mudo, SuperEsferas.Total);

			bool SuperRecusaSemLingua()
			{
				EscutaDeAvisos = [];
				try
				{
					int c = _cicloDasSupers;
					ChamarOSuperShenron(mudo, "sdb_riqueza");
					return _cicloDasSupers == c;   // nada consumido
				}
				finally { EscutaDeAvisos = null; }
			}

			// FAMILIA A -- o defeito injetado e a flag ligada na mao.
			MutacaoDeDesejo(Checa,
				"sem a LINGUA o Super Shenlong recusa, e NADA e consumido (:1587-1589)",
				"o campo `godtongue` ligado na mao",
				SuperRecusaSemLingua,
				() => mudo.Ficha.godtongue = true,
				() => { mudo.Ficha.godtongue = false; DarSupers(mudo, SuperEsferas.Total); });

			// O CICLO E LIDO **DEPOIS** DA FAMILIA A, e nao antes: o defeito injetado faz o desejo
			// ACONTECER de propósito, e acontecer consome as sete e anda o ciclo. Comparar com o valor
			// de antes da mutacao mediria o estrago da mutacao e chamaria isso de falha da recusa.
			int cicloAntes = _cicloDasSupers;
			ChamarOSuperShenron(mudo, "sdb_riqueza");
			Checa("...e as sete continuam com ele depois da recusa (recusa LIMPA, o `return` seco)",
				  QuantasSupersTem(mudo.Assinatura) == SuperEsferas.Total
				  && _cicloDasSupers == cicloAntes,
				  $"tem {QuantasSupersTem(mudo.Assinatura)}, ciclo {cicloAntes} -> {_cicloDasSupers}");

			// A OUTRA METADE: COM lingua, ele atende e o ciclo ANDA.
			ServerPlayer falante = Forjar("bancada: o falante", pl.Pos, terra, "bancada_desejo_j");
			forjados.Add(falante);
			falante.Race = "Kai";
			falante.Ficha.Race = "Kai";
			ConferirALingua(falante);
			DarSupers(falante, SuperEsferas.Total);

			double zeniFalanteAntes = falante.Ficha.Zeni;
			int cicloAntesDoDesejo = _cicloDasSupers;
			ChamarOSuperShenron(falante, "sdb_riqueza");
			Checa("...e COM a lingua ele atende: a riqueza chega e o ciclo ANDA",
				  falante.Ficha.Zeni > zeniFalanteAntes && _cicloDasSupers == cicloAntesDoDesejo + 1,
				  $"zeni {zeniFalanteAntes:N0} -> {falante.Ficha.Zeni:N0}, "
				  + $"ciclo {cicloAntesDoDesejo} -> {_cicloDasSupers}");

			// (2026-12-10, o pedido 360) O DESCANSO DAS SUPER ESFERAS (o dono: "da super esferas 48h"): o desejo de cima pos o Super
			// Shenlong pra dormir 48 h REAIS. As sete voltam pra mao do falante SEM acordar o dragao (o Dono direto: o DarSupers acorda).
			double descanso360 = _supersDormemAte - TempoDoMundo;
			Checa("**(360) O DESEJO DAS SUPER POE O DRAGAO PRA DORMIR 48 H REAIS**",
				  descanso360 > 48 * 3600 - 5 && descanso360 < 48 * 3600 + 1,   // absoluta: 48 h, e nao "a constante, seja ela qual for"
				  $"descanso {descanso360:0} s");
			foreach (SuperEsfera s in _supers) { s.Dono = falante.Assinatura; s.DonoNome = falante.Name; }
			int ciclo360 = _cicloDasSupers;
			double zeni360 = falante.Ficha.Zeni;
			List<string> recusa360 = Ouvir(() => ChamarOSuperShenron(falante, "sdb_riqueza"));
			Checa("**(360) DESCANSANDO, O SUPER SHENLONG NAO ATENDE**: com as sete de novo na mao, o pedido e recusado com as horas que "
				  + "faltam; o ciclo nao anda, o zeni fica e as sete continuam dele",
				  _cicloDasSupers == ciclo360 && Math.Abs(falante.Ficha.Zeni - zeni360) < 1 && Disse(recusa360, "descansam do último desejo")
				  && QuantasSupersTem(falante.Assinatura) == SuperEsferas.Total,
				  $"ciclo {ciclo360} -> {_cicloDasSupers}; zeni {zeni360:N0} -> {falante.Ficha.Zeni:N0} | {Ultimos(recusa360)}");
			MenuDoDragao janela360 = MenuDoSuperShenron(falante);
			Checa("(360) ...e a janela dele apaga os desejos (nao oferece o que o dragao recusaria)",
				  !janela360.DePe && janela360.Entrada("sdb_riqueza") is { Pode: false },
				  $"de pe {janela360.DePe}; riqueza {janela360.Entrada("sdb_riqueza")?.Pode}");
			Checa("(360) ...e o estado da janela diz o descanso", janela360.Estado.Contains("descansa do último desejo"), janela360.Estado);
			List<string> placar360 = Ouvir(() => StatusDasSupers(falante));
			Checa("(360) ...e o placar (sdb_status) tem a linha do descanso", Disse(placar360, "descanso: o Super Shenlong"), Ultimos(placar360));
			double gravado360 = _supersDormemAte;
			SalvarSupers();
			_supersDormemAte = 0;
			CarregarSupers();
			Checa("(360) O DESCANSO VAI PRO DISCO: salvo e lido de volta, o prazo e o mesmo",
				  gravado360 > TempoDoMundo && Math.Abs(_supersDormemAte - gravado360) < 1e-6,
				  $"gravado {gravado360:0}, lido {_supersDormemAte:0}");
			foreach (SuperEsfera s in _supers) { s.Dono = falante.Assinatura; s.DonoNome = falante.Name; }
			_supersDormemAte = TempoDoMundo - 1;
			int ciclo360b = _cicloDasSupers;
			double zeni360b = falante.Ficha.Zeni;
			ChamarOSuperShenron(falante, "sdb_riqueza");
			Checa("(360) PASSADO O DESCANSO ELE ATENDE DE NOVO: o mesmo pedido e atendido e o ciclo anda",
				  _cicloDasSupers == ciclo360b + 1 && falante.Ficha.Zeni > zeni360b,
				  $"ciclo {ciclo360b} -> {_cicloDasSupers}; zeni {zeni360b:N0} -> {falante.Ficha.Zeni:N0}");
			var ingles360 = Jandirus.Core.Lingua.Tradutor.DoJson(Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json"));
			string[] en360 = [ingles360.Traduzir(string.Format(SuperEsferas.FraseDoDescanso, "47,5")),
							  ingles360.Traduzir(string.Format(SuperEsferas.FraseDoDescansoNaJanela, "47,5")),
							  ingles360.Traduzir(string.Format(SuperEsferas.FraseDoDescansoNoPlacar, "47,5"))];
			string[] enEsperado360 = ["the Super Dragon Balls are still resting from the last wish: the Super Shenlong will only answer again "
									 + "in 47,5 h (real time).",
									 "The Super Shenlong is resting from the last wish: it will only answer again in 47,5 h (real time).",
									 "  resting: the Super Shenlong will only answer again in 47,5 h (real time)."];
			Checa("(360) ...e o descanso tem ingles (a recusa, a janela e o placar)", en360.SequenceEqual(enEsperado360), string.Join(" | ", en360));

			// (2026-12-07, o pedido 306) O HUMANO QUE APRENDEU OUVINDO, COM AS SETE: a 0,99 o dragao recusa, e a recusa e o placar ensinam que a
			// lingua tambem se aprende (em portugues e em ingles); a 1,0 ele ACORDA o Super Shenron. Depois o RECEBEDOR da guarda que aprendeu
			// vale como quem fala. Os corpos saem do mundo no fim: as secoes de baixo leem o mundo de antes.
			ServerPlayer ouvinte = Forjar("bancada: o ouvinte", pl.Pos, terra, "bancada_desejo_306b");
			forjados.Add(ouvinte);
			ouvinte.Ficha.Linguas[Jandirus.Core.Races.Linguas.DosDeuses] = 0.99;
			DarSupers(ouvinte, SuperEsferas.Total);
			int cicloDoQuase = _cicloDasSupers;
			List<string> recusaDoQuase = Ouvir(() => ChamarOSuperShenron(ouvinte, "sdb_riqueza"));
			Checa("(306) A 0,99 DA LINGUA O SUPER SHENRON RECUSA, com a frase que ensina que ela tambem se aprende ouvindo -- e nada e consumido",
				  !ouvinte.Ficha.godtongue && _cicloDasSupers == cicloDoQuase && QuantasSupersTem(ouvinte.Assinatura) == SuperEsferas.Total
				  && recusaDoQuase.Contains(LinguaDosDeuses.FraseDaRecusa) && Disse(recusaDoQuase, "aprende por inteiro, ouvindo")
				  && Disse(recusaDoQuase, "TRANSFIRA"),
				  $"fala {ouvinte.Ficha.godtongue}, ciclo {cicloDoQuase} -> {_cicloDasSupers} | {Ultimos(recusaDoQuase)}");
			var ingles = Jandirus.Core.Lingua.Tradutor.DoJson(Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json"));
			Checa("(306) EM INGLES a recusa nova sai inteira",
				  ingles.Traduzir(LinguaDosDeuses.FraseDaRecusa) == "You shout to the heavens... and NOTHING happens. Only the LANGUAGE OF THE GODS awakens Super "
					  + "Shenron -- divine ranks (current or former) know it, and those of Kai or Demigod blood are born "
					  + "with it. Whoever learns it fully, by listening, speaks it too. Or TRANSFER all seven to someone "
					  + "who speaks it (the Transfer Super Dragon Balls verb).",
				  ingles.Traduzir(LinguaDosDeuses.FraseDaRecusa));
			List<string> placarDoQuase = Ouvir(() => StatusDasSupers(ouvinte));
			string linhaDoPlacar = placarDoQuase.Find(t => t.StartsWith("  você NÃO fala", StringComparison.Ordinal)) ?? "";
			Checa("(306) O PLACAR DAS SUPER ESFERAS DE QUEM NAO FALA ensina que a lingua tambem se aprende ouvindo",
				  linhaDoPlacar.Contains("aprende por inteiro, ouvindo", StringComparison.Ordinal), Ultimos(placarDoQuase));
			Checa("(306) EM INGLES a linha nova do placar sai inteira",
				  ingles.Traduzir(linhaDoPlacar) == "  you do NOT speak the Language of the Gods (divine ranks do, and Kai or Demigod blood is born "
					  + "with it; whoever learns it fully, by listening, speaks it too) -- or lend all seven to someone "
					  + "who does, with sdb_transferir.",
				  ingles.Traduzir(linhaDoPlacar));

			ouvinte.Ficha.Linguas[Jandirus.Core.Races.Linguas.DosDeuses] = 1;
			double zeniDoOuvinte = ouvinte.Ficha.Zeni;
			int cicloDoOuvinte = _cicloDasSupers;
			ChamarOSuperShenron(ouvinte, "sdb_riqueza");
			Checa("(306) **O HUMANO QUE APRENDEU A LINGUA OUVINDO ACORDA O SUPER SHENRON** com as sete -- a riqueza chega e o ciclo ANDA",
				  ouvinte.Ficha.godtongue && ouvinte.Ficha.Zeni > zeniDoOuvinte && _cicloDasSupers == cicloDoOuvinte + 1,
				  $"fala {ouvinte.Ficha.godtongue}, zeni {zeniDoOuvinte:N0} -> {ouvinte.Ficha.Zeni:N0}, ciclo {cicloDoOuvinte} -> {_cicloDasSupers}");

			ServerPlayer recebedor = Forjar("bancada: o recebedor", pl.Pos, terra, "bancada_desejo_306c");
			ServerPlayer recebedorQuase = Forjar("bancada: o quase", pl.Pos, terra, "bancada_desejo_306d");
			forjados.AddRange([recebedor, recebedorQuase]);
			recebedor.Ficha.Linguas[Jandirus.Core.Races.Linguas.DosDeuses] = 1;
			recebedorQuase.Ficha.Linguas[Jandirus.Core.Races.Linguas.DosDeuses] = 0.99;
			DarSupers(falante, SuperEsferas.Total);
			List<string> aoRecebedor = Ouvir(() => TransferirAGuarda(falante, "#" + recebedor.Id));
			List<string> aoQuase = Ouvir(() => TransferirAGuarda(falante, "#" + recebedorQuase.Id));
			bool ofertasNasceram = _ofertasDeGuarda.ContainsKey(recebedor.Conta) && _ofertasDeGuarda.ContainsKey(recebedorQuase.Conta);
			_ofertasDeGuarda.Clear();
			Checa("(306) O RECEBEDOR DA GUARDA QUE APRENDEU A LINGUA OUVINDO VALE COMO QUEM FALA -- o doador nao leva o AVISO, e a 0,99 leva",
				  ofertasNasceram && recebedor.Ficha.godtongue && !Disse(aoRecebedor, "também NÃO fala") && Disse(aoQuase, "também NÃO fala"),
				  $"ofertas {ofertasNasceram} | {Ultimos(aoRecebedor)} || {Ultimos(aoQuase)}");
			foreach (ServerPlayer corpo306 in new[] { ouvinte, recebedor, recebedorQuase })
			{
				_players.Remove(corpo306.Id);
				ZoneList(corpo306.Zone.Hash).Remove(corpo306);
			}

			// =====================================================================
			// 10b. (2026-10-29, o pedido 169) O SUPER RESTAURA TODOS OS PLANETAS -- no lugar do "Curar um planeta"
			// =====================================================================
			// O dono: *"Super esfera no lugar do pedido de restaurar um planeta, teria restaurar TODOS os planetas"*. Dois mundos levados ate o
			// fim pelo relogio de producao (`ComecarDestruicao` + `TickDaDestruicao`), dentro do palco que segura o livro dos mortos no disco.
			using (PalcoDeMortesDeBancada())
			{
				Checa("(169) o menu do Super NAO tem mais o 'Curar um planeta' do Shenron -- e tem o 'Restaurar TODOS os planetas'",
					  !Desejos.MenuDoSuper(true, false).Any(d => d.Id == "curar_planeta")
					  && Desejos.MenuDoSuper(true, false).Any(d => d.Id == Desejos.IdDeRestaurarTodos));
				ZoneKey mundoA = ZoneKey.Premade("Vegeta"), mundoB = ZoneKey.Premade("Arlia");
				ComecarDestruicao(mundoA, 1e9, "bancada: o Super restaura todos");
				ComecarDestruicao(mundoB, 1e9, "bancada: o Super restaura todos");
				for (int i = 0; i < 400 && (MorteDaZona(mundoA)?.Fase == FaseDaMorte.Explodindo || MorteDaZona(mundoB)?.Fase == FaseDaMorte.Explodindo); i++)
					TickDaDestruicao(1);
				bool mortos = ZonaMorta(mundoA) && ZonaMorta(mundoB);
				DarSupers(falante, SuperEsferas.Total);
				int cicloDoTodos = _cicloDasSupers;
				ChamarOSuperShenron(falante, Desejos.IdDeRestaurarTodos);
				Checa("**(169) 'RESTAURAR TODOS OS PLANETAS': os dois mundos destruidos voltam de uma vez** -- e o ciclo das Supers anda",
					  mortos && !ZonaCondenada(mundoA) && !ZonaCondenada(mundoB) && _cicloDasSupers == cicloDoTodos + 1,
					  $"mortos antes {mortos}; Vegeta {MorteDaZona(mundoA)?.Fase.ToString() ?? "viva"}, Arlia {MorteDaZona(mundoB)?.Fase.ToString() ?? "viva"}; "
					  + $"ciclo {cicloDoTodos} -> {_cicloDasSupers}");
				DarSupers(falante, SuperEsferas.Total);
				int cicloSemMorto = _cicloDasSupers;
				List<string> semMorto = Ouvir(() => ChamarOSuperShenron(falante, Desejos.IdDeRestaurarTodos));
				Checa("...e sem mundo destruido ele recusa -- e as esferas NAO se gastam",
					  _cicloDasSupers == cicloSemMorto && Disse(semMorto, "nenhum mundo foi destruído"), string.Join(" | ", semMorto));
			}

			// =====================================================================
			// 11. O PROCURADOR -- a metade que o dono descreveu com mais detalhe
			// =====================================================================
			GD.Print("  -- o procurador --");

			// O PEDINTE nao fala; o PORTA-VOZ fala. Os dois lado a lado (o gesto e presencial).
			ServerPlayer pedinte = Forjar("bancada: o pedinte", pl.Pos, terra, "bancada_desejo_k");
			forjados.Add(pedinte);
			pedinte.Race = "Human";
			pedinte.Ficha.ParentRace = "";
			pedinte.Ficha.godtongue = false;
			DarSupers(pedinte, SuperEsferas.Total);

			ServerPlayer portaVoz = Forjar("bancada: o porta-voz", pl.Pos, terra, "bancada_desejo_l");
			forjados.Add(portaVoz);
			portaVoz.Race = "Kai";
			portaVoz.Ficha.Race = "Kai";
			ConferirALingua(portaVoz);

			// A oferta e a aceitacao -- os dois lados, como no DM.
			TransferirAGuarda(pedinte, portaVoz.Name);
			Checa("a oferta de guarda fica de pe esperando o SIM (o `alert(R,...)` virou oferta com prazo)",
				  _ofertasDeGuarda.ContainsKey(portaVoz.Conta));

			// A RECUSA NAO MOVE NADA -- a borda "o falante recusa".
			ResponderAGuarda(portaVoz, aceitou: false);
			Checa("...e RECUSADA, as sete ficam com quem as tinha (o falante pode dizer nao)",
				  QuantasSupersTem(pedinte.Assinatura) == SuperEsferas.Total && !HaProcuracao);

			// Agora aceitando.
			TransferirAGuarda(pedinte, portaVoz.Name);
			ResponderAGuarda(portaVoz, aceitou: true);
			Checa("aceita, as SETE passam ao porta-voz",
				  QuantasSupersTem(portaVoz.Assinatura) == SuperEsferas.Total
				  && QuantasSupersTem(pedinte.Assinatura) == 0);
			Checa("...e o BENEFICIARIO gravado e o PEDINTE (:1676-1677)",
				  string.Equals(_benefSig, pedinte.Assinatura, StringComparison.Ordinal));

			// ============================ "DOIS PEDINTES AO MESMO TEMPO" E IMPOSSIVEL ============================
			// A tarefa mandou pensar essa borda. O slot de beneficiario e UNICO (como o `sdb_benef_sig` do
			// DM), e a razao nao e simplificacao: **so existem SETE Super Esferas no universo**, entao so
			// pode haver um dono das sete e portanto um pedinte. Deixar isso implicito seria deixar a
			// unica coisa que sustenta o slot unico fora do teste.
			// ==================================================================================================
			int comSete = _supers.Where(x => x.Dono.Length > 0)
								 .GroupBy(x => x.Dono, StringComparer.Ordinal)
								 .Count(g => g.Count() >= SuperEsferas.Total);
			Checa("DOIS PEDINTES ao mesmo tempo e impossivel: so ha um conjunto de sete no universo",
				  comSete <= 1, $"{comSete} assinaturas com as sete");

			// ---------------------------------------------------------------- buraco (A)
			ServerPlayer comparsa = Forjar("bancada: o comparsa", pl.Pos, terra, "bancada_desejo_m");
			forjados.Add(comparsa);

			bool NaoRepassa()
			{
				EscutaDeAvisos = [];
				try
				{
					TransferirAGuarda(portaVoz, comparsa.Name);
					return !_ofertasDeGuarda.ContainsKey(comparsa.Conta);   // nem oferta ele abre
				}
				finally { EscutaDeAvisos = null; }
			}

			// FAMILIA B -- o defeito injetado e a procuracao apagada. Ela prova que quem barra e a
			// PROCURACAO (o buraco A do DM) e nao "ele nao tem as sete" -- que era a unica pergunta la.
			string sigGuardada = _benefSig, nomeGuardado = _benefNome;
			MutacaoDeDesejo(Checa,
				"PROCURACAO NAO SE REPASSA: o porta-voz nao transfere a ninguem (buraco A da Fase 0)",
				"a procuracao apagada -- que e o estado em que o DM sempre esteve",
				NaoRepassa,
				() => { _benefSig = ""; _benefNome = ""; },
				() => { _benefSig = sigGuardada; _benefNome = nomeGuardado; _ofertasDeGuarda.Clear(); });

			// ---------------------------------------------------------------- o pedido e do PEDINTE
			RegistrarPedido(pedinte, "sdb_riqueza");
			Checa("so o PEDINTE registra o desejo, e ele foi gravado",
				  _pedidoDoBenef == "sdb_riqueza");

			EscutaDeAvisos = [];
			RegistrarPedido(portaVoz, "sdb_supremo");
			EscutaDeAvisos = null;
			Checa("...e o PORTA-VOZ nao consegue registrar nada (o pedido continua o do pedinte)",
				  _pedidoDoBenef == "sdb_riqueza", $"virou '{_pedidoDoBenef}'");

			// ---------------------------------------------------------------- buraco (B)
			// O pedinte SAI DO MUNDO: nada acontece, e nada e consumido.
			_players.Remove(pedinte.Id);
			ZoneList(pedinte.Zone.Hash).Remove(pedinte);
			int cicloComPedinteFora = _cicloDasSupers;
			EscutaDeAvisos = [];
			ChamarOSuperShenron(portaVoz, "");
			EscutaDeAvisos = null;
			Checa("com o PEDINTE fora do mundo o desejo e recusado, e nada e consumido (buraco B)",
				  _cicloDasSupers == cicloComPedinteFora
				  && QuantasSupersTem(portaVoz.Assinatura) == SuperEsferas.Total);

			// volta pro mundo
			_players[pedinte.Id] = pedinte;
			ZoneList(pedinte.Zone.Hash).Add(pedinte);

			// ---------------------------------------------------------------- **A PROVA CENTRAL**
			// O falante manda `sdb_supremo`. O registrado e `sdb_riqueza`. Os dois lados do mesmo tiro:
			// o que acontece e a RIQUEZA, e ela cai no PEDINTE.
			double zeniPedinteAntes = pedinte.Ficha.Zeni;
			double zeniVozAntes = portaVoz.Ficha.Zeni;
			double dividaPedinteAntes = pedinte.Ficha.sw_doom_year;
			int cicloAntesDaProcuracao = _cicloDasSupers;

			// (2026-12-10, o pedido 360) com o Super Shenlong descansando, a janela de quem pronuncia pelo pedinte diz o descanso e apaga o
			// PRONUNCIAR (o prazo e posto e tirado na hora: o pedido de baixo e o de sempre)
			_supersDormemAte = TempoDoMundo + 3600;
			EntradaDoDragao? pronunciar360 = MenuDoSuperShenron(portaVoz).Entrada(AcoesDoDragao.Pronunciar);
			_supersDormemAte = 0;
			Checa("(360) DESCANSANDO, a janela de quem pronuncia pela procuracao apaga o PRONUNCIAR e diz o descanso",
				  pronunciar360 is { Pode: false } && pronunciar360.Motivo.Contains("descansa"),
				  $"{pronunciar360?.Pode} | {pronunciar360?.Motivo}");

			ChamarOSuperShenron(portaVoz, "sdb_supremo");   // <- ele TENTA trocar o desejo

			Checa("O DESEJO CAI NO PEDINTE: a riqueza entrou no bolso de quem emprestou",
				  Math.Abs(pedinte.Ficha.Zeni - (zeniPedinteAntes + Desejos.ZeniDoSuperDesejo)) < 1,
				  $"{zeniPedinteAntes:N0} -> {pedinte.Ficha.Zeni:N0}");

			Checa("...e NAO no porta-voz (a metade que prova que nao foi so 'alguem recebeu')",
				  Math.Abs(portaVoz.Ficha.Zeni - zeniVozAntes) < 1,
				  $"{zeniVozAntes:N0} -> {portaVoz.Ficha.Zeni:N0}");

			// **O FALANTE NAO TROCA O DESEJO** -- ele pediu o supremo e ninguem ficou com a divida.
			Checa("O FALANTE NAO TROCOU O DESEJO: ele pediu 'supremo' e o supremo NAO aconteceu",
				  Math.Abs(pedinte.Ficha.sw_doom_year - dividaPedinteAntes) < 1
				  && portaVoz.Ficha.sw_doom_year <= 0,
				  $"divida do pedinte {dividaPedinteAntes:0} -> {pedinte.Ficha.sw_doom_year:0}, "
				  + $"do porta-voz {portaVoz.Ficha.sw_doom_year:0}");

			Checa("...e as sete foram consumidas e re-espalhadas (o ciclo andou)",
				  _cicloDasSupers == cicloAntesDaProcuracao + 1);

			Checa("...e a PROCURACAO caiu junto (`pspace_sdb_scatter` zera o beneficiario)",
				  !HaProcuracao && _pedidoDoBenef.Length == 0);

			// ---------------------------------------------------------------- o preco da vida
			// O UNICO DESEJO DO JOGO QUE MATA QUEM O PEDE, e por isso o unico que pede a palavra literal
			// do original ("ACEITO O PRECO", :1632-1635). As duas metades: sozinho ele NAO acontece, e com
			// a frase ele acontece -- senao "pede confirmacao" seria indistinguivel de "nao funciona".
			DarSupers(falante, SuperEsferas.Total);
			falante.Ficha.sw_doom_year = 0;
			int cicloAntesDoPreco = _cicloDasSupers;
			EscutaDeAvisos = [];
			ChamarOSuperShenron(falante, "sdb_supremo");
			EscutaDeAvisos = null;
			Checa("o desejo que cobra a VIDA nao acontece sem a palavra (nem pro dono das sete)",
				  falante.Ficha.sw_doom_year <= 0 && _cicloDasSupers == cicloAntesDoPreco);

			AceitarOPreco(falante, "ACEITO O PREÇO");
			Checa("...e com ela acontece, e as sete se consomem",
				  falante.Ficha.sw_doom_year > 0 && _cicloDasSupers == cicloAntesDoPreco + 1,
				  $"divida {falante.Ficha.sw_doom_year:0}, ciclo {cicloAntesDoPreco} -> {_cicloDasSupers}");
			Checa("(360) ...e o desejo do PRECO aceito tambem poe o Super Shenlong pra descansar", SupersDescansam(),
				  $"{_supersDormemAte - TempoDoMundo:0} s");
			falante.Ficha.sw_doom_year = 0;   // a bancada nao deixa uma sentenca de morte de pe

			// ---------------------------------------------------------------- revogar
			DarSupers(pedinte, SuperEsferas.Total);
			TransferirAGuarda(pedinte, portaVoz.Name);
			ResponderAGuarda(portaVoz, aceitou: true);
			RevogarAGuarda(pedinte);
			Checa("QUEM EMPRESTA PODE RETOMAR: as sete voltam e a procuracao morre",
				  QuantasSupersTem(pedinte.Assinatura) == SuperEsferas.Total && !HaProcuracao);

			// ---------------------------------------------------------------- tomar a forca
			// `:1571-1573` -- o claim tomado a forca QUEBRA a procuracao. Sem isso, o porta-voz infiel
			// lavaria a procuracao combinando uma disputa com um comparsa.
			TransferirAGuarda(pedinte, portaVoz.Name);
			ResponderAGuarda(portaVoz, aceitou: true);
			SuperEsfera alvo1 = _supers[0];
			FecharADisputa(comparsa, alvo1, new DisputaDeSuper
			{
				Numero = alvo1.Numero, Quem = comparsa.Id, Tomada = true, DonoNoInicio = alvo1.Dono,
			});
			Checa("tomar uma esfera A FORCA QUEBRA a procuracao (:1571-1573)", !HaProcuracao);

			// =====================================================================
			// 12. O CORPO SAIYAJIN -- a escada ROSE, que estava orfa
			// =====================================================================
			GD.Print("  -- o corpo saiyajin (e a escada Rose) --");

			ServerPlayer molde = Forjar("bancada: o molde", pl.Pos, terra, "bancada_desejo_n");
			forjados.Add(molde);
			molde.Race = "Saiyan";
			molde.Ficha.Race = "Saiyan";
			molde.Ficha.SaiyanLineage = "Saiyan";
			molde.Ficha.BP = 9_000_000;
			DespertarOKiDivino(molde);
			molde.Ficha.Tick();

			ServerPlayer zamasu = Forjar("bancada: o Kaioshin", pl.Pos, terra, "bancada_desejo_o");
			forjados.Add(zamasu);
			zamasu.Race = "Kai";
			zamasu.Ficha.Race = "Kai";
			zamasu.Class = "Golden Apple";
			zamasu.Ficha.Class = "Golden Apple";
			_tronos["kaioshin"] = zamasu.Conta;

			// ============================ O KI DIVINO E PRE-REQUISITO DAS TRES ESCADAS DIVINAS ============================
			// `LinhasAbertas` so abre GodKi/Rose/Mistico com `p.GodKi >= 0` (ki divino DESPERTO), e a
			// classe so escolhe QUAL das tres. Sem despertar, medir "a Rose abriu" leria `LinhaFechada`
			// dos dois lados e a checagem seria sobre o ki divino, e nao sobre o desejo -- a bancada
			// pegou exatamente isso na primeira rodada.
			//
			// E o DM concorda: `godki_mod` (a "variavel do Rose") e lido em `SaiyanObjects.dm:13` e
			// `:104`, **os dois dentro de `if(container.ssj)`** e depois do despertar. O desejo nao
			// entrega o ki divino -- ele entrega o CORPO que faz o ki divino sair rosa.
			// ========================================================================================================
			DespertarOKiDivino(zamasu);

			Checa("o portao do desejo do Zamasu e TRIPLO: raca Kai + Golden Apple + Kaioshin atual",
				  EhKaioshinDoCorpo(zamasu) && !EhKaioshinDoCorpo(molde));

			// (2026-12-07, o pedido 307) O DRAGAO COMUM NAO CONHECE O CORPO DE SAIYAJIN -- o dono: *"Pedido do corpo de saiyajin deveria ser
			// exclusivo das super esferas , outros sets nem deveriam ter esse pedido"*. O Kaioshin de verdade (o portao triplo de cima), diante
			// do Shenron da estatua da bancada, manda o id pelo verbo de producao (o cliente antigo, ou mexido): e a recusa de desejo
			// desconhecido, o dragao continua de pe, nenhum pedido e gasto, e ele continua Kai da classe Golden Apple.
			if (!SetAtivo(set)) _adiantoDoCeu += Math.Max(0, set.AtivoEm - TempoDoMundo) + 5;
			PorODragaoDePe(zamasu, set);
			int pedidosDoComum = set.Pedidos;
			bool dePeAntes = _invocacoes.ContainsKey(set.Id);
			List<string> aoComum = Ouvir(() => PedirDesejo(zamasu, "corpo_saiyajin " + molde.Name));
			Checa("(307) O PEDIDO DO CORPO DE SAIYAJIN AO DRAGAO COMUM E RECUSADO como desejo desconhecido -- nada e gasto e o Kaioshin continua Kai",
				  dePeAntes && Disse(aoComum, "não conhece esse desejo") && set.Pedidos == pedidosDoComum && _invocacoes.ContainsKey(set.Id)
				  && zamasu.Race == "Kai" && zamasu.Class == "Golden Apple" && MenuDaqui(zamasu, set).Any(d => d.Id == "dinheiro")
				  && !MenuDaqui(zamasu, set).Any(d => d.Alvo == AlvoDoDesejo.Saiyajin),
				  $"de pe {dePeAntes}; pedidos {pedidosDoComum} -> {set.Pedidos}; {zamasu.Race}/{zamasu.Class} | {Ultimos(aoComum)}");
			FecharAInvocacao(set.Id, "");

			// A ESCADA ROSE ANTES: fechada por IDENTIDADE, com o ki divino ja desperto -- entao o que
			// esta fechado e a linha do Kaio, e nao "ele nao tem ki divino".
			RecusaForma antes = zamasu.Forma.Avaliar("rose_ssg", zamasu.Ficha.BP, 1, false, Perfil(zamasu));
			Checa("ANTES do desejo a escada ROSE esta fechada pra ele (com o ki divino JA desperto)",
				  antes is RecusaForma.LinhaFechada or RecusaForma.SemClasse, $"recusa: {antes}");

			// (2026-12-07, o pedido 307) ...E O SUPER SHENRON O CONCEDE, pelo verbo de producao: o Kaioshin com as sete, sem procuracao (a de
			// cima foi quebrada a forca). As reguas de baixo medem a troca de corpo que ele fez.
			DarSupers(zamasu, SuperEsferas.Total);
			int cicloDoCorpo = _cicloDasSupers;
			EscutaDosDesejos!.Clear();
			ChamarOSuperShenron(zamasu, "sdb_corpo_saiyajin " + molde.Name);
			Checa("(307) O SUPER SHENRON CONCEDE O CORPO DE UM SAIYAJIN AO KAIOSHIN sem procuracao -- ele vira Saiyajin, as sete se consomem e o "
				+ "anuncio e do Super",
				  !HaProcuracao && zamasu.Race == "Saiyan" && _cicloDasSupers == cicloDoCorpo + 1
				  && EscutaDosDesejos!.Exists(t => t.Contains("vestiu a carne", StringComparison.Ordinal) && t.Contains("(SUPER SHENLONG)", StringComparison.Ordinal)),
				  $"procuracao {HaProcuracao}; raca {zamasu.Race}; ciclo {cicloDoCorpo} -> {_cicloDasSupers} | {string.Join(" | ", EscutaDosDesejos!)}");

			Checa("o desejo troca a RACA e a CLASSE (`Class = \"Kaio\"`, WishTable.dm:65)",
				  string.Equals(zamasu.Race, "Saiyan", StringComparison.Ordinal)
				  && string.Equals(zamasu.Class, Catalogo.ClasseRose, StringComparison.Ordinal),
				  $"{zamasu.Race}/{zamasu.Class}");

			// ============================ (2026-12-08, o pedido 327) O SAIYAN KAI ============================
			// O dono: *"quem faz o pedido do corpo saiyajin perde o god ki e o kai kai pq o jogo acha q e um saiyajin normal, seria bom
			// colocar eles como classe saiyan kai pra facilitar a separacao"*. A regua de cima compara com a constante (seguiria qualquer
			// nome); esta escreve o nome por extenso. O Kai Kai do Saiyan Kai e medido na `--ensinoteste` (a familia 11k8).
			// ================================================================================================
			Checa("(o pedido 327) **A CLASSE DO CORPO ROUBADO SE CHAMA 'Saiyan Kai'** -- no jogador, na ficha e no genoma",
				  zamasu.Class == "Saiyan Kai" && zamasu.Ficha.Class == "Saiyan Kai" && zamasu.Ficha.Genoma?.Class == "Saiyan Kai",
				  $"{zamasu.Class} / {zamasu.Ficha.Class} / {zamasu.Ficha.Genoma?.Class}");
			bool mesmoBloco = _racas?.Get("Saiyan") is { } saiyajin
							  && saiyajin.ClassStats.TryGetValue(Catalogo.ClasseRose, out Dictionary<string, double>? doNome)
							  && saiyajin.ClassStats.TryGetValue(Catalogo.ClasseRoseLegada, out Dictionary<string, double>? doDm)
							  && ReferenceEquals(doNome, doDm);
			Checa("(o pedido 327) ...e o nome novo le o MESMO bloco de stats que o DM chama de 'Kaio' (o `races.json` gerado nao muda)",
				  mesmoBloco, $"mesmo bloco {mesmoBloco}");
			Checa("(o pedido 327) **O KI DIVINO CONTINUA DELE**: o uso constante do Golden Apple que ele era (o scouter nao o le na base)",
				  KiDivinoEmUso(zamasu), $"forma {zamasu.Forma.Atual}");

			// O SANGUE DIVINO: o Saiyan Kai que so desperta DEPOIS do desejo desperta nos 33% do Kaioshin. Pelo `Despertar` de producao,
			// com o ki divino dele guardado e devolvido.
			var kiDoZamasu = zamasu.Ficha.godki;
			double exposicaoDoZamasu = zamasu.Ficha.ExposicaoDivina;
			zamasu.Ficha.godki = null;
			Jandirus.Core.Forms.DespertarDivino.Despertar(zamasu.Ficha);
			double despertouCom = zamasu.Ficha.godki?.mastery ?? -1;
			zamasu.Ficha.godki = kiDoZamasu;
			zamasu.Ficha.ExposicaoDivina = exposicaoDoZamasu;
			Checa("(o pedido 327) ...e o SANGUE DIVINO: o Saiyan Kai que despertar depois do desejo desperta nos 33% (e nao em 0%)",
				  despertouCom >= Jandirus.Core.Forms.DespertarDivino.MaestriaDoSangueDivino, $"despertou com {despertouCom:0.#}%");

			// A MAESTRIA DIVINA SOBE NA BASE, como subia no Golden Apple (e nao so nas formas Rose): o tique de producao, 600 s.
			double maestriaDoZamasu = zamasu.Ficha.godki?.mastery ?? 0;
			if (zamasu.Ficha.godki != null) zamasu.Ficha.godki.mastery = 40;
			TickDaMaestriaDivina(zamasu, 600);
			double maestriaDepois = zamasu.Ficha.godki?.mastery ?? 0;
			if (zamasu.Ficha.godki != null) zamasu.Ficha.godki.mastery = maestriaDoZamasu;
			Checa("(o pedido 327) ...e a MAESTRIA DIVINA SOBE no corpo de base, como subia no Golden Apple que ele era",
				  maestriaDepois > 40, $"40% -> {maestriaDepois:0.###}% em 600 s, na forma {zamasu.Forma.Atual}");

			// O SAVE DE ANTES DO PEDIDO, montado a mao (o molde da `--bercoteste`): a classe gravada com o nome do DM e o ki divino
			// desperto DEPOIS do desejo, sem o sangue (10%). A carga de producao (`AccountStore.ParaJogador`) traduz e repoe.
			var gravadoAntes = new CharacterSave
			{
				Nome = "bancada: Saiyan Kai de antes", Raca = "Saiyan", Linhagem = "Saiyan", CriadoEm = 1_700_000_000_000, Zona = "Earth",
				Ficha = new Jandirus.Core.Stats.Fighter
				{
					Name = "bancada: Saiyan Kai de antes", Race = "Saiyan", Class = Catalogo.ClasseRoseLegada,
					Genoma = new Jandirus.Core.Races.Genome { Class = Catalogo.ClasseRoseLegada },
					godki = new Jandirus.Core.Stats.GodKiState { awakened = true, mastery = 10 },
				},
			};
			var carregado = new ServerPlayer { Id = 990_841, Peer = null, Conta = "bancada_desejo_saiyankai", Slot = 0 };
			AccountStore.ParaJogador(gravadoAntes, carregado);
			Checa("(o pedido 327) **O SAVE DE ANTES DO PEDIDO CARREGA COM O NOME NOVO**: 'Kaio' vira 'Saiyan Kai' no jogador, na ficha e no genoma",
				  carregado.Class == "Saiyan Kai" && carregado.Ficha.Class == "Saiyan Kai" && carregado.Ficha.Genoma?.Class == "Saiyan Kai",
				  $"{carregado.Class} / {carregado.Ficha.Class} / {carregado.Ficha.Genoma?.Class}");
			Checa("(o pedido 327) ...e QUEM DESPERTOU O KI DIVINO DEPOIS DO DESEJO sobe ao piso do sangue divino (10% -> 33%)",
				  carregado.Ficha.godki?.mastery >= Jandirus.Core.Forms.DespertarDivino.MaestriaDoSangueDivino,
				  $"maestria {carregado.Ficha.godki?.mastery:0.#}%");

			// ...e os dois recados novos do pedido, no ingles (`lingua-en.json`)
			var tradutor327 = Jandirus.Core.Lingua.Tradutor.DoJson(Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json"));
			string corpoEmIngles = tradutor327.Traduzir("o corpo é seu. Você é um Saiyajin de classe SAIYAN KAI: o ki divino continua "
													 + "seu, e tinge as suas formas de ROSE em vez de azul.");
			string kaiKaiEmIngles = tradutor327.Traduzir("o Kai Kai voltou pro seu livro: o corpo de Saiyajin não apaga o que um Kaioshin sabe.");
			Checa("(o pedido 327) ...E OS DOIS RECADOS NOVOS SAEM EM INGLES (o corpo do Saiyan Kai e o Kai Kai devolvido)",
				  corpoEmIngles.Contains("SAIYAN KAI class", StringComparison.Ordinal) && kaiKaiEmIngles.Contains("Kai Kai is back", StringComparison.Ordinal),
				  $"{corpoEmIngles} | {kaiKaiEmIngles}");

			Checa("...e leva o PODER do molde (`K.BP = T.BP`, :89)",
				  Math.Abs(zamasu.Ficha.BP - molde.Ficha.BP) < 1,
				  $"{zamasu.Ficha.BP:N0} vs {molde.Ficha.BP:N0}");

			Checa("...e corta a idade em 25 (:91-92 -- um Kai de séculos morreria de velhice na hora)",
				  zamasu.Idade <= Jandirus.Core.Races.Envelhecimento.IdadeAdulta,
				  $"idade {zamasu.Idade}");

			// ============================ E AQUI A ESCADA ORFA ACORDA ============================
			// Medido no `Avaliar` DE PRODUCAO, e nao no campo: a linha Rose inteira (`rose_ssg`, `rose`,
			// `rose2`, ...) vive em `Formas.cs` gateada por `PedeClasseUmaDe = [ClasseRose]`, e nada
			// neste port escrevia `Class = "Kaio"`. Este desejo e o unico consumidor -- como no DM.
			// ================================================================================
			RecusaForma depois = zamasu.Forma.Avaliar("rose_ssg", zamasu.Ficha.BP, 1, false, Perfil(zamasu));
			Checa("...e a escada ROSE deixa de estar fechada pra ele (era uma linha inteira ORFA)",
				  depois is not (RecusaForma.LinhaFechada or RecusaForma.SemClasse),
				  $"recusa: {depois}");

			// A METADE NEGATIVA: um Saiyajin de OUTRA classe continua fechado. Sem ela, "abriu" poderia
			// significar "esta aberta pra todo mundo, e sempre esteve".
			RecusaForma doMolde = molde.Forma.Avaliar("rose_ssg", molde.Ficha.BP, 1, false, Perfil(molde));
			Checa("...e um Saiyajin de outra classe CONTINUA fechado (o portao e real)",
				  doMolde is RecusaForma.LinhaFechada or RecusaForma.SemClasse, $"recusa: {doMolde}");

			// ============================ O ZENKAI DO KAIO NAO SE APOSENTA (dono, 2026-10-24) ============================
			// *"o unico q n deveria ter cap de zenkai é o kaioshin q roubou corpo de saiyajin pelas esferas"*. O DM ja dizia isso
			// (`combatgains.dm:36`), e o port tinha o parametro sem chamador: o Kaio se aposentava no teto de todo Saiyajin. Medido no
			// `GainZenkai` DE PRODUCAO, com o BP base no DOBRO do teto e um inimigo muito mais forte: o Kaio ganha, e o molde -- como
			// Saiyajin comum e depois como Legendary -- se aposenta no mesmo BP.
			// ===========================================================================================================
			// (2026-10-26) PELO BANCO DO ZENKAI: com o BP base no dobro do teto e um banco do tamanho do teto, o que o nocaute solta.
			double ZenkaiNoDobroDoTeto(ServerPlayer quem, string classe)
			{
				string classeDaFicha = quem.Ficha.Class;
				double bpDaFicha = quem.Ficha.BP, bancoDaFicha = quem.Ficha.zenkaiGuardado;
				bool mortoDaFicha = quem.Ficha.dead;
				try
				{
					if (classe.Length > 0) quem.Ficha.Class = classe;
					double tetoDaFicha = quem.Ficha.ZenkaiCeiling();
					quem.Ficha.BP = tetoDaFicha * 2;
					quem.Ficha.zenkaiGuardado = tetoDaFicha;
					quem.Ficha.dead = false;
					return quem.Ficha.SoltarOZenkai(morreuAgora: false, maioriaCritica: false, requisitoDoSsj3: 0);
				}
				finally
				{
					quem.Ficha.Class = classeDaFicha; quem.Ficha.BP = bpDaFicha; quem.Ficha.zenkaiGuardado = bancoDaFicha; quem.Ficha.dead = mortoDaFicha;
				}
			}
			double zenkaiDoKaio = ZenkaiNoDobroDoTeto(zamasu, "");
			double zenkaiDoComum = ZenkaiNoDobroDoTeto(molde, "Normal");
			double zenkaiDoLendario = ZenkaiNoDobroDoTeto(molde, "Legendary");
			Checa("ZENKAI SEM TETO SO NO KAIO (dono, 2026-10-24): com o BP base no dobro do teto, o Kaioshin no corpo Saiyajin solta o banco do Zenkai, e o Saiyajin comum e o Legendary no mesmo BP se aposentam (nada sai)",
				  zenkaiDoKaio > 0 && zenkaiDoComum == 0 && zenkaiDoLendario == 0,
				  $"Kaio {zenkaiDoKaio:N0}; comum {zenkaiDoComum:N0}; Legendary {zenkaiDoLendario:N0}");
			Jandirus.Core.Stats.Fighter.KaioSeAposentaDeTeste = true;
			try
			{
				double zenkaiDoKaioComDefeito = ZenkaiNoDobroDoTeto(zamasu, "");
				Checa("   (defeito injetado: `KaioSeAposentaDeTeste`, o jogo de antes) o Kaio se APOSENTA no teto -- a regua de cima REPROVA",
					  zenkaiDoKaioComDefeito == 0, $"Kaio {zenkaiDoKaioComDefeito:N0}");
			}
			finally { Jandirus.Core.Stats.Fighter.KaioSeAposentaDeTeste = false; }

			// =====================================================================
			// 13. SOBREVIVE AO REINICIO?
			// =====================================================================
			DarSupers(pedinte, SuperEsferas.Total);
			TransferirAGuarda(pedinte, portaVoz.Name);
			ResponderAGuarda(portaVoz, aceitou: true);
			RegistrarPedido(pedinte, "sdb_riqueza");
			SalvarSupers();

			string sigNoDisco = _benefSig, pedidoNoDisco = _pedidoDoBenef;
			_benefSig = ""; _benefNome = ""; _pedidoDoBenef = ""; _alvoDoPedido = "";
			_supers.Clear();
			CarregarSupers();

			Checa("a PROCURACAO volta do disco (o DM tambem a persiste, :186-187)",
				  string.Equals(_benefSig, sigNoDisco, StringComparison.Ordinal)
				  && _pedidoDoBenef == pedidoNoDisco,
				  $"'{_benefSig}'/'{_pedidoDoBenef}' vs '{sigNoDisco}'/'{pedidoNoDisco}'");

			// =====================================================================
			// (2026-10-26) O "AUMENTAR O MEU POTENCIAL" SAIU DO JOGO -- o dono, ao tirar o potencial antigo: ele somava no estoque uma parte
			// de "um ano de vida", a conta da idade que nao soma mais. O "Liberar o meu potencial" fica (solta o banco 1,5x).
			// =====================================================================
			Checa("**O 'AUMENTAR O MEU POTENCIAL' SAIU DO JOGO** (o dono, 2026-10-26): nem na tabela do Shenron, nem na do Super Shenlong -- e o 'Liberar o meu potencial' entrou no 'Poder' (2026-10-29)",
				  !Desejos.Todos.Any(d => d.Id == "aumentar_potencial") && !Desejos.DoSuper.Any(d => d.Id == "sdb_aumentar_potencial")
				  && !Desejos.Todos.Any(d => d.Id == "potencial") && Desejos.Todos.Any(d => d.Id == "poder")
				  && !Desejos.Menu(Esferas.PoderDoEterno, 1, false, 0).Any(d => d.Id.Contains("aumentar")),
				  string.Join(",", Desejos.Todos.Select(d => d.Id).Concat(Desejos.DoSuper.Select(d => d.Id)).Where(i => i.Contains("potencial"))));
			// o set FRACO das reguas do Super, logo abaixo (o poder do set mais fraco de um Shenron de jogador)
			var fraco = new SetDeEsferas { Id = 990, Poder = 1e4, Desejos = 1, NomeDoDragao = "SHENRON" };

			// =====================================================================
			// (2026-10-21) O SUPER SHENLONG: A LISTA INTEIRA DAS BLACK STAR, A 4x -- regra do dono
			// =====================================================================
			// *"super shenlong seria 4 vezes o poder da black star em tudo, menos no potencial, super shenlong sempre vai ter o pedido supremo"*
			// e *"ele daria 15 marcos pra n ficar muito broken"*. Medido pelo `ConcederDoSuper` de producao, com o testador de pedinte.
			string[] doSuper = [.. Desejos.MenuDoSuper(false, false, 0).Select(d => d.Id)];
			// (2026-10-29, o pedido 169) o "Curar um planeta" saiu do Super: o "Restaurar TODOS os planetas" e a versao dele
			string[] precisaTer = ["sdb_riqueza", "marcos", "tecnologia", "juventude", "poder", "inteligencia", "juventude_alheia",
								   "reviver_todos", "matar", "sdb_reviver", "sdb_supremo", Desejos.IdDeRestaurarTodos];
			bool listaInteira(string[] ids) => precisaTer.All(ids.Contains) && !ids.Contains("dinheiro") && !ids.Contains("reviver")
											   && !ids.Contains("supremo") && !ids.Contains("aumentar_potencial") && !ids.Contains("nada")
											   && !ids.Contains("curar_planeta") && !ids.Contains("cancelar");
			Checa("**O SUPER SHENLONG TEM A LISTA INTEIRA DAS BLACK STAR** (os desejos do Shenron que ele nao tinha) e o Supremo SEMPRE -- sem os "
				  + "repetidos: a riqueza, o reviver, o potencial e o supremo so na versao dele", listaInteira(doSuper), string.Join(",", doSuper));
			Desejos.SuperSoComOsDeleDeTeste = true;
			string[] soOsDele;
			try { soOsDele = [.. Desejos.MenuDoSuper(false, false, 0).Select(d => d.Id)]; }
			finally { Desejos.SuperSoComOsDeleDeTeste = false; }
			Checa("   CONTRA-EXEMPLO (defeito injetado: o Super so com os cinco dele, o jogo de antes) -- a regua de cima REPROVA",
				  !listaInteira(soOsDele), string.Join(",", soOsDele));
			// (2026-12-09, o pedido 357) o Super copia a tabela: o 'Super Saiyajin' saiu dele junto, e o reset das skills entrou
			Checa("...e o Super NAO oferece o 'Super Saiyajin' nem a quem tem 100% de sangue Saiyajin, e oferece o 'Resetar as skills' (o pedido 357)",
				  !doSuper.Contains("super_saiyajin") && !Desejos.MenuDoSuper(false, false, 100).Any(d => d.Id == "super_saiyajin")
				  && doSuper.Contains(Desejos.IdDeResetarAsSkills));

			DesejoDef DefDe(string id) => Desejos.Todos.Concat(Desejos.DoSuper).First(d => d.Id == id);
			double zeniDoTeste = pl.Ficha.Zeni;
			ConcederDoSuper(pl, pl, DefDe("sdb_riqueza"), "");
			double riquezaDoSuper = pl.Ficha.Zeni - zeniDoTeste;
			pl.Ficha.Zeni = zeniDoTeste;
			Checa("**A RIQUEZA DO SUPER VALE 4 VEZES A DAS BLACK STAR**: 1 bilhao de zeni (as Black Star dao 250 milhoes, o Shenron 50)",
				  Math.Abs(riquezaDoSuper - 1e9) < 1 && Math.Abs(riquezaDoSuper - 4 * EsferasNegras.MultiplicadorDaBlackStar * Desejos.ZeniDoDesejo) < 1,
				  $"{riquezaDoSuper:N0}");

			double techDoTeste = pl.Ficha.techmod;
			double IntelDo(Func<bool> pedir) { pl.Ficha.techmod = techDoTeste; pedir(); double d = pl.Ficha.techmod - techDoTeste; pl.Ficha.techmod = techDoTeste; return d; }
			double intelSuper = IntelDo(() => ConcederDoSuper(pl, pl, DefDe("inteligencia"), ""));
			double intelNegra = IntelDo(() => DesejoDeInteligencia(pl, _setNegro));
			Checa("**A INTELIGENCIA DO SUPER (UM DESEJO DO SHENRON QUE ELE NAO TINHA) VALE 4 VEZES A DAS BLACK STAR**: +40 (as Black Star dao +10, o "
				  + "Shenron +2)", Math.Abs(intelSuper - 40) < 1e-9 && Math.Abs(intelSuper - 4 * intelNegra) < 1e-9, $"super {intelSuper}, negra {intelNegra}");
			double intelSemFator;
			SuperSemMultiplicadorDeTeste = true;
			try { intelSemFator = IntelDo(() => ConcederDoSuper(pl, pl, DefDe("inteligencia"), "")); }
			finally { SuperSemMultiplicadorDeTeste = false; }
			Checa("   CONTRA-EXEMPLO (defeito injetado: o Super com os numeros do Shenron): +2 -- a regua de cima REPROVA",
				  Math.Abs(intelSemFator - 40) > 1e-9, $"{intelSemFator}");

			// os marcos: UMA vez por vida (`wishedpoints`) -- zerados entre um dragao e outro, e devolvidos no fim
			int livresDoTeste = pl.Livro?.MarcosLivres ?? 0;
			var pedidosDoTeste = pl.Ficha.wishedpoints;
			double MarcosDo(Func<bool> pedir) { pl.Ficha.wishedpoints = 0; pedir(); double m = pl.Ficha.wishedpoints; pl.Ficha.wishedpoints = 0; return m; }
			double marcosSuper = MarcosDo(() => ConcederDoSuper(pl, pl, DefDe("marcos"), ""));
			double marcosNegra = MarcosDo(() => DesejoDeMarcos(pl, _setNegro));
			double marcosShenron = MarcosDo(() => DesejoDeMarcos(pl, fraco));
			pl.Ficha.wishedpoints = pedidosDoTeste;
			if (pl.Livro != null) pl.Livro.MarcosLivres = livresDoTeste;
			Checa("**OS MARCOS DO SUPER SAO 15** (*\"ele daria 15 marcos pra n ficar muito broken\"*), e nao os 40 do fator: as Black Star dao 10, "
				  + "o Shenron 2", marcosSuper == Desejos.MarcosDoSuper && marcosSuper == 15 && marcosNegra == 10 && marcosShenron == 2,
				  $"super {marcosSuper}, negra {marcosNegra}, shenron {marcosShenron}");

			// a janela: os numeros DESTE dragao (antes as Black Star diziam "50.000.000" e davam 250 milhoes)
			// (2026-12-09, o pedido 359) ...com os pedidos que o set TEM: o Shenron de 1 pedido (o `fraco`) diz os 3.000.000 inteiros
			string Texto(string id, SetDeEsferas s) => Desejos.DescricaoNoDragao(DefDe(id), FatorDoDragao(s), MarcosNoDragao(s), false, s.Desejos);
			bool numerosCertos() => Texto("dinheiro", _setNegro).Contains("250.000.000") && Texto("dinheiro", fraco) == "3.000.000 de zeni no bolso."
									// ...e a LINHA da janela, pelo construtor de producao (e nao so a funcao do texto)
									&& EntradaDoDesejo(pl, _setNegro, DefDe("dinheiro"), posso: true, juntas: false).Desc.Contains("250.000.000")
									&& Texto("marcos", SetDoSuper).StartsWith("15 Marcos", StringComparison.Ordinal)
									&& Texto("marcos", _setNegro).StartsWith("10 Marcos", StringComparison.Ordinal)
									&& Texto("inteligencia", SetDoSuper).Contains("+40", StringComparison.Ordinal);
			Checa("**A JANELA DIZ OS NUMEROS DE CADA DRAGAO**: a riqueza das Black Star em 250.000.000, a do Shenron de 1 pedido em 3.000.000 (o "
				  + "pedido 359), os marcos do Super em 15 e os das Black Star em 10, a inteligencia do Super em +40", numerosCertos(),
				  $"{Texto("dinheiro", _setNegro)} | {Texto("dinheiro", fraco)} | {Texto("marcos", SetDoSuper)} | {Texto("inteligencia", SetDoSuper)}");
			bool numerosComDefeito;
			Desejos.DescricaoFixaDeTeste = true;
			try { numerosComDefeito = numerosCertos(); }
			finally { Desejos.DescricaoFixaDeTeste = false; }
			Checa("   CONTRA-EXEMPLO (defeito injetado: o texto fixo, o jogo de antes) -- a regua de cima REPROVA", !numerosComDefeito);

			// (2026-12-09, o pedido 357) O RESET DAS SKILLS, pelo efeito do desejo: num corpo proprio (o reset mexe no livro inteiro), a
			// skill COMPRADA sai e o marco dela volta; sem nada comprado, o desejo e recusado e NAO gasta o pedido.
			ServerPlayer resetado = Forjar("bancada: o que reseta", pl.Pos, terra, "bancada_desejo_357a");
			forjados.Add(resetado);
			// (2026-12-15, o pedido 401) Pelas tres rotas de producao, o tratado so vale um pedido se ensina algo.
			var ficha401 = (resetado.Ficha.techskill, resetado.Ficha.techXp, resetado.Ficha.techmod);
			bool Tratado401(double nivel, bool concede)
			{
				foreach (var dragao in new[] { fraco, _setNegro, SetDoSuper })
				{
					resetado.Ficha.techskill = nivel;
					resetado.Ficha.techXp = 0;
					resetado.Ficha.techmod = 1;
					DesejoDef tratado = DefDe("tecnologia");
					bool saiu = dragao.Id == Desejos.IdDoSetDoSuper
						? ConcederDoSuper(resetado, resetado, tratado, "") : Conceder(resetado, dragao, tratado, "");
					if (saiu != concede || resetado.Ficha.techXp != 0 || resetado.Ficha.techskill != (concede ? 100 : nivel)) return false;
				}
				return true;
			}
			Checa("D401.1. Shenron, Black Star e Super recusam Tecnologia a zero", Tratado401(0, false));
			Checa("D401.2. nenhum dos tres cobra no teto", Tratado401(100, false));
			Checa("D401.3. o ultimo nivel e concedido sem passar de 100 nem guardar XP", Tratado401(99, true));
			(resetado.Ficha.techskill, resetado.Ficha.techXp, resetado.Ficha.techmod) = ficha401;

			resetado.Livro.Conceder(2);
			AplicarEfeitos(resetado);
			Aprender(resetado, "/datum/skill/training");
			int livresAntesDoReset = resetado.Livro.MarcosLivres;
			bool comprouParaResetar = resetado.Livro.Sabe("/datum/skill/training") && resetado.Livro.FoiComprada("/datum/skill/training");
			bool gastouOReset = false;
			List<string> doReset = Ouvir(() => gastouOReset = DesejoDeResetarAsSkills(resetado, fraco));
			Checa("**O RESET DAS SKILLS** (o pedido 357): a Basic Training COMPRADA sai do livro, o marco dela volta e o pedido e gasto",
				  comprouParaResetar && gastouOReset && !resetado.Livro.Sabe("/datum/skill/training")
				  && resetado.Livro.MarcosLivres == livresAntesDoReset + 1 && Disse(doReset, "Marco(s) de volta"),
				  $"comprou {comprouParaResetar}, gastou {gastouOReset}, marcos {livresAntesDoReset}->{resetado.Livro.MarcosLivres} | {Ultimos(doReset)}");
			bool gastouSemNada = true;
			int livresSemNada = resetado.Livro.MarcosLivres;
			List<string> semNada = Ouvir(() => gastouSemNada = DesejoDeResetarAsSkills(resetado, fraco));
			Checa("...e SEM NADA COMPRADO o desejo e recusado e NAO gasta o pedido -- o jogador le que nenhum pedido foi gasto",
				  !gastouSemNada && resetado.Livro.MarcosLivres == livresSemNada && Disse(semNada, "Nenhum pedido foi gasto"),
				  $"gastou {gastouSemNada} | {Ultimos(semNada)}");

			// (2026-12-09, o pedido 357) AS FALAS NOVAS TEM INGLES (o `lingua-en.json`), como saem em jogo: o nome e a descricao do desejo,
			// o motivo da linha apagada (nada comprado), o anuncio, o reset, a recusa -- e as duas do verbo de esquecer, que parou de devolver
			// marco (a Basic Training recomprada e a Speed Drills dada, ouvidas pelo funil do verbo).
			DesejoDef reset357 = Desejos.Todos.First(d => d.Id == Desejos.IdDeResetarAsSkills);
			var linha357 = EntradaDoDesejo(resetado, fraco, reset357, posso: true, juntas: false);
			Aprender(resetado, "/datum/skill/training");
			resetado.Livro.Dar("/datum/skill/drills");
			List<string> esqueceComprada = Ouvir(() => VerboEsquecerSkill(resetado, "/datum/skill/training"));
			List<string> esqueceDada = Ouvir(() => VerboEsquecerSkill(resetado, "/datum/skill/drills"));
			var ingles357 = Jandirus.Core.Lingua.Tradutor.DoJson(Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json"));
			string Fala357(List<string> falas, string pedaco) => falas.Find(f => f.Contains(pedaco, StringComparison.Ordinal)) ?? "";
			string NomeEn357(string path) => ingles357.Traduzir(_skills?.Get(path)?.Nome ?? path);
			(string Pt, string En)[] falas357 =
			[
				(reset357.Nome, "Reset skills"),
				(linha357.Desc, "You forget every skill you bought with Milestones and get all of those Milestones back, to buy them again. "
								+ "Taught, inherited, given and rank skills stay."),
				(linha357.Motivo, "You have no skill bought with Milestones to reset."),
				(EscutaDosDesejos!.FindLast(t => t.Contains("recomeço", StringComparison.Ordinal)) ?? "",
				 $"{resetado.Name} asks {fraco.NomeDoDragao} for a fresh start for their skills!"),
				(Fala357(doReset, "Marco(s) de volta"), $"you forget 1 skill(s) and get 1 Milestone(s) back -- {livresAntesDoReset + 1} free now."),
				(Fala357(semNada, "Nenhum pedido foi gasto"), "you have no skill bought with Milestones to reset. No wish was spent."),
				(Fala357(esqueceComprada, "não devolve marco"), $"you forget {NomeEn357("/datum/skill/training")}. It refunds no milestones: "
																+ "a skill's Milestones only come back through the wish to reset skills, at the Dragon Balls."),
				(Fala357(esqueceDada, "não devolve marco"), $"you forget {NomeEn357("/datum/skill/drills")}. It refunds no milestones: you didn't buy it."),
			];
			Checa("(357) AS FALAS NOVAS TEM INGLES (o `lingua-en.json`): o desejo, a linha apagada, o anuncio, o reset, a recusa e o verbo de esquecer",
				  falas357.All(f => f.Pt.Length > 0 && ingles357.Traduzir(f.Pt) == f.En),
				  string.Join(" | ", falas357.Select(f => $"'{ingles357.Traduzir(f.Pt)}'")));

			// o nome: o set desta bancada foi erguido na Terra
			Checa("**O DRAGAO DA TERRA SE CHAMA SHENLONG** (*\"shenlong e so o dragao da terra\"*): o set erguido aqui nasce com esse nome",
				  set.NomeDoDragao == Esferas.NomeDoShenlong && Esferas.NomeDoShenlong == "SHENLONG", set.NomeDoDragao);

			// =====================================================================
			// (2026-10-21) O NAMEKUSEIJIN QUE JA LIBEROU O POTENCIAL PEDE DE NOVO -- regra do dono
			// =====================================================================
			// *"namek q ja teve potencial liberado, pode pedir pro shenlong liberar o potencial, mas ele n vai ganhar o potential unlocked, ele
			// so vai ganhar o mistico/potential unleashed se ele n tiver e a forma orange"*. O poder do ki divino continua sendo o portao do
			// Namekuseijin (a regra da v0.3.0): este tem o dobro dele.
			ServerPlayer doGuru = Forjar("bancada: o namek do Guru", pl.Pos, terra, "bancada_desejo_g");
			forjados.Add(doGuru);
			doGuru.Race = "Namekian"; doGuru.Ficha.Race = "Namekian";
			doGuru.Ficha.unlockPotential = 1;                    // o Guru ja o despertou
			doGuru.Ficha.hiddenpotential = 0;                    // (2026-10-26) e o banco esta vazio: o desejo da so as formas
			doGuru.Ficha.BP = Math.Max(doGuru.Ficha.BP, RequisitoDeGodKi(doGuru) * 2);
			doGuru.Ficha.Statify();
			double bpDoGuru = doGuru.Ficha.BP;
			bool podiaPedir = PorQueNaoLiberaOPotencial(doGuru) == null;
			bool liberou = DesejoDePotencial(doGuru, set);
			Checa("**O NAMEKUSEIJIN QUE JA LIBEROU O POTENCIAL PODE PEDIR DE NOVO** (*\"ele so vai ganhar o mistico ... e a forma orange\"*): ganha o "
				  + "Mistico e o Orange, e o potencial NAO desperta outra vez (o BP fica onde estava)",
				  podiaPedir && liberou && doGuru.Forma.Despertou(Jandirus.Core.Forms.Catalogo.IdMistico)
				  && doGuru.Forma.Despertou(Jandirus.Core.Forms.Catalogo.IdOrange) && doGuru.Ficha.unlockPotential == 1
				  && Math.Abs(doGuru.Ficha.BP - bpDoGuru) < 1e-6,
				  $"podia {podiaPedir}, liberou {liberou}, potencial {doGuru.Ficha.unlockPotential}, BP {bpDoGuru:N0} -> {doGuru.Ficha.BP:N0}");
			Checa("...e com os tres na mao o dragao nao tem mais o que dar: a linha apaga, e o pedido nao gasta",
				  PorQueNaoLiberaOPotencial(doGuru) != null && !DesejoDePotencial(doGuru, set));
			// (2026-10-26) O DESEJO SOLTA O BANCO 1,5x, quantas vezes houver banco (o dono, o pedido 95) -- sem a hora de recarga do Guru
			doGuru.Ficha.hiddenpotential = 1000;
			double bpComBanco = doGuru.Ficha.BP;
			bool podiaComBanco = PorQueNaoLiberaOPotencial(doGuru) == null;
			bool soltou = DesejoDePotencial(doGuru, set);
			Checa("**COM POTENCIAL GUARDADO O DESEJO SOLTA O BANCO 1,5x** (o dono: \"desejo libera 1.5x\"): mil guardados, +1.500 de BP base, o banco zera -- e a linha acende de novo pra quem ja tem tudo",
				  podiaComBanco && soltou && Math.Abs(doGuru.Ficha.BP - (bpComBanco + 1500)) < 1e-6 && doGuru.Ficha.hiddenpotential == 0,
				  $"podia {podiaComBanco}, soltou {soltou}, BP {bpComBanco:N0} -> {doGuru.Ficha.BP:N0}");

			// =====================================================================
			// (2026-10-29) O PODER VIROU A LIBERACAO DO POTENCIAL -- o pedido 156
			// =====================================================================
			// *"pedir poder deveria mesclar com o pedido de pedir pra liberar o potencial [...] e nao so poder bruto, de nenhuma esfera, esfera
			// do dragao normal daria 1,5x a pool do potencial, black star 2x e super esfera 3x sendo a melhor"*. Medido no funil de todo pedido
			// (`Conceder`), com o set de jogador, o das Black Star e o do Super Shenlong.
			ServerPlayer quemPedePoder = Forjar("bancada: o quemPedePoder do poder", pl.Pos, terra, "bancada_desejo_pp");
			forjados.Add(quemPedePoder);
			quemPedePoder.Ficha.unlockPotential = 1;   // o despertar de uma vez na vida (o marco) nao entra na conta
			SetDeEsferas DoJogador() => new() { Id = 991, Poder = 1e9, Desejos = 1, NomeDoDragao = "SHENRON" };
			SetDeEsferas Negras() => new() { Id = EsferasNegras.IdDoSet, Poder = 1e9, Desejos = 1, NomeDoDragao = "SHENRON NEGRO" };
			SetDeEsferas DoSuperShenlong() => new() { Id = Desejos.IdDoSetDoSuper, Poder = 1e9, Desejos = 1, NomeDoDragao = "SUPER SHENLONG" };
			double OPoderDa(SetDeEsferas s)
			{
				quemPedePoder.Ficha.hiddenpotential = 1000;
				double antes = quemPedePoder.Ficha.BP;
				return Conceder(quemPedePoder, s, DefDe("poder"), "") ? quemPedePoder.Ficha.BP - antes : -1;
			}
			double comum = OPoderDa(DoJogador()), negra = OPoderDa(Negras()), doSuperShenlong = OPoderDa(DoSuperShenlong());
			Checa("**(156) O PODER SOLTA O BANCO DO POTENCIAL PELO DRAGAO**: mil guardados dao +1.500 no Shenron, +2.000 nas Black Star e +3.000 no Super Shenlong",
				  Math.Abs(comum - 1500) < 1e-6 && Math.Abs(negra - 2000) < 1e-6 && Math.Abs(doSuperShenlong - 3000) < 1e-6 && quemPedePoder.Ficha.hiddenpotential == 0,
				  $"shenron {comum:N0}; black star {negra:N0}; super {doSuperShenlong:N0}");
			quemPedePoder.Ficha.hiddenpotential = 0;
			double semBanco = quemPedePoder.Ficha.BP;
			bool gastouSemBanco = Conceder(quemPedePoder, Negras(), DefDe("poder"), "") || Conceder(quemPedePoder, DoSuperShenlong(), DefDe("poder"), "");
			Checa("**(156) ...E PODER BRUTO, NENHUM**: sem potencial guardado o pedido de poder e recusado sem gastar, e o BP fica onde estava -- nem nas Black Star, nem no Super",
				  !gastouSemBanco && Math.Abs(quemPedePoder.Ficha.BP - semBanco) < 1e-6, $"gastou {gastouSemBanco}; BP {semBanco:N0} -> {quemPedePoder.Ficha.BP:N0}");
			// (2026-12-09, o pedido 359) o ultimo argumento sao os pedidos do set (1 nos tres daqui): o texto do Poder nao muda com eles
			Checa("**(156) ...e a janela diz o numero de cada dragao**: 1,5x no Shenron, 2x nas Black Star, 3x no Super",
				  Desejos.DescricaoNoDragao(DefDe("poder"), FatorDoDragao(DoJogador()), 2, true, 1).Contains("1,5x")
				  && Desejos.DescricaoNoDragao(DefDe("poder"), FatorDoDragao(Negras()), 10, false, 1).Contains(" 2x")
				  && Desejos.DescricaoNoDragao(DefDe("poder"), FatorDoDragao(DoSuperShenlong()), 15, false, 1).Contains(" 3x"),
				  Desejos.DescricaoNoDragao(DefDe("poder"), FatorDoDragao(Negras()), 10, false, 1));

			// =====================================================================
			// (2026-12-09) A RIQUEZA DAS ESFERAS COMUNS -- o pedido 359
			// =====================================================================
			// *"Acho q seria bom nerfar o desejo de dinheiro das esferas normais pra 3 milhoes no caso de 1 pedido ou 1 milhao por pedido se tiver 3
			// pedidos como porunga de namek, assim sendo 2 pedidos 1.5m cada (divide os 3 pelo numero de pedidos q o set tem)"*. Medido no desejo
			// de producao (`DesejoDeDinheiro`, o bolso) e na linha da janela (`EntradaDoDesejo`), com o divisor = os pedidos que o set TEM. O
			// contraste de dentro e o (359c): as Black Star ficam fora do nerf; os mutantes do ciclo sao os contra-exemplos de fora.
			double Riqueza359(SetDeEsferas s)
			{
				double antes = pl.Ficha.Zeni;
				DesejoDeDinheiro(pl, s);
				double ganho = pl.Ficha.Zeni - antes;
				pl.Ficha.Zeni = antes;
				return ganho;
			}
			string Janela359(SetDeEsferas s) => EntradaDoDesejo(pl, s, DefDe("dinheiro"), posso: true, juntas: false).Desc;
			SetDeEsferas DeJogador359(int pedidos) => new() { Id = 991, Poder = 1e9, Desejos = pedidos, NomeDoDragao = "SHENRON" };
			// (2026-12-09, o pedido 359) o Porunga de Namek (o set eterno do mundo da bancada) -- ou um igual a ele, se Namek nao subiu:
			// o `ErguerOSetEterno` o monta assim
			SetDeEsferas porunga359 = _sets.Find(s => s.Eterno) ?? new SetDeEsferas
			{
				Id = Esferas.IdDoSetEterno, Eterno = true, Poder = Esferas.PoderDoEterno, Desejos = Esferas.DesejosDoEterno, NomeDoDragao = "PORUNGA",
			};
			int pedidosFeitos359 = porunga359.Pedidos;
			var doPorunga359 = new List<double>();
			var janelasDoPorunga359 = new List<string>();
			try
			{
				// (2026-12-09, o pedido 359) o bolso e a janela A CADA PEDIDO: a janela que dividisse pelos pedidos que SOBRAM diria
				// 1.000.000 no primeiro e 3.000.000 no terceiro
				for (int feitos = 0; feitos < 3; feitos++)
				{
					porunga359.Pedidos = feitos;
					doPorunga359.Add(Riqueza359(porunga359));
					janelasDoPorunga359.Add(Janela359(porunga359));
				}
			}
			finally { porunga359.Pedidos = pedidosFeitos359; }
			Checa("**(359a) O PORUNGA DA 1.000.000 POR PEDIDO** (*\"1 milhao por pedido se tiver 3 pedidos como porunga de namek\"*): o primeiro, o "
				  + "segundo e o terceiro -- o divisor sao os 3 pedidos que ele TEM, e nao os que sobram --, e a janela diz \"1.000.000 de zeni no bolso.\"",
				  porunga359.Desejos == 3 && doPorunga359.Count == 3 && doPorunga359.All(r => Math.Abs(r - 1_000_000) < 1e-6)
				  && janelasDoPorunga359.Count == 3 && janelasDoPorunga359.All(janela359 => janela359 == "1.000.000 de zeni no bolso."),
				  $"PRECONDICAO o Porunga tem {porunga359.Desejos} pedidos (3); 1o, 2o e 3o pedido: "
				  + $"{string.Join(" / ", doPorunga359.Select(r => r.ToString("N0")))}; janelas '{string.Join("' / '", janelasDoPorunga359)}'");
			double[] deJogador359 = [Riqueza359(DeJogador359(1)), Riqueza359(DeJogador359(2)), Riqueza359(DeJogador359(3))];
			string[] janelasDeJogador359 = [Janela359(DeJogador359(1)), Janela359(DeJogador359(2)), Janela359(DeJogador359(3))];
			Checa("**(359b) O SET DE JOGADOR DIVIDE OS 3 MILHOES PELOS PEDIDOS DELE** (*\"divide os 3 pelo numero de pedidos q o set tem\"*): "
				  + "3.000.000 com 1 pedido, 1.500.000 cada com 2, 1.000.000 cada com 3 -- no bolso e na janela",
				  Math.Abs(deJogador359[0] - 3_000_000) < 1e-6 && Math.Abs(deJogador359[1] - 1_500_000) < 1e-6
				  && Math.Abs(deJogador359[2] - 1_000_000) < 1e-6
				  && janelasDeJogador359.SequenceEqual(["3.000.000 de zeni no bolso.", "1.500.000 de zeni no bolso.", "1.000.000 de zeni no bolso."]),
				  $"{string.Join(" / ", deJogador359.Select(r => r.ToString("N0")))} | {string.Join(" | ", janelasDeJogador359)}");
			double daNegra359 = Riqueza359(_setNegro);
			string janelaDaNegra359 = Janela359(_setNegro);
			Checa("**(359c) AS BLACK STAR NAO ENTRAM NO NERF** (o dono falou das esferas normais): o desejo unico delas continua 250.000.000 -- 5 x "
				  + "os 50 milhoes do DM --, no bolso e na janela",
				  Math.Abs(daNegra359 - 250_000_000) < 1e-6 && janelaDaNegra359 == "250.000.000 de zeni no bolso.",
				  $"{daNegra359:N0} | '{janelaDaNegra359}'");
			var ingles359 = Jandirus.Core.Lingua.Tradutor.DoJson(Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json"));
			string[] inglesDasJanelas359 = [.. janelasDeJogador359.Select(t => ingles359.Traduzir(t))];
			Checa("**(359d) ...E A JANELA DAS ESFERAS COMUNS TEM INGLES** (o `lingua-en.json`): \"3,000,000 zeni in your pocket.\", "
				  + "\"1,500,000 zeni in your pocket.\" e \"1,000,000 zeni in your pocket.\"",
				  inglesDasJanelas359.SequenceEqual(["3,000,000 zeni in your pocket.", "1,500,000 zeni in your pocket.", "1,000,000 zeni in your pocket."]),
				  string.Join(" | ", inglesDasJanelas359));

			// =====================================================================
			// (2026-10-22) O MENU DA ESTATUA -- regra do dono
			// =====================================================================
			// *"e ao criar um set de esferas crie um menu bem intuitivo e bem feito pro jogador q criou o set escolher os desejos, a quantidade, a
			// força etc"* -- e, perguntado: o nome escolhido fora da Terra e de Namek, a FORCA DIVIDIDA (1 pedido = 100%, 2 = 50% cada, 3 = 33%)
			// e a lista LIGA E DESLIGA. A janela (`Client/JanelaDaEstatua.cs`) so monta o texto do verbo; aqui e o verbo de producao, num
			// mundo que o testador domina (Vegeta, com a bandeira posta pela bancada).
			var vegeta = ZoneKey.Premade("Vegeta");
			_sets.RemoveAll(s => !s.Eterno && s.Zona.Hash == vegeta.Hash);
			_esferas.RemoveAll(e => !_sets.Any(s => s.Id == e.Set));
			MoveToZone(pl.Id, vegeta, PontoDeNascimento(vegeta));
			var dominioDaBancada = new Dominio { PreFeito = true, Planeta = "Vegeta", Assinatura = pl.Assinatura, Conta = pl.Conta, Nome = pl.Name };
			_dominios.Add(dominioDaBancada);
			try
			{
				SetDeEsferas? DeVegeta() => _sets.Find(s => !s.Eterno && s.Zona.Hash == vegeta.Hash);

				// ---- as recusas ANTES de erguer: nada sobe e nada se cobra
				pl.Ficha.Zeni = Desejos.PrecoDoSupremo - 1;
				var semBolso = new ConfigDaEstatua { Pedidos = 1, Supremo = ConfigDaEstatua.SupremoEmZeni };
				List<string> nomeRuim = Ouvir(() => ErguerEstatua(pl, new ConfigDaEstatua { Nome = "A", Pedidos = 1 }.Codificar()));
				var tudoDesligado = new ConfigDaEstatua { Pedidos = 1 };
				foreach (DesejoDef d in ConfigDaEstatua.Ajustaveis) tudoDesligado.Desligados.Add(d.Id);
				List<string> semDesejo = Ouvir(() => ErguerEstatua(pl, tudoDesligado.Codificar()));
				List<string> semDinheiro = Ouvir(() => ErguerEstatua(pl, semBolso.Codificar()));
				Checa("**O MENU DA ESTATUA RECUSA ANTES DE ERGUER**: o nome de uma letra so, o dragao sem desejo nenhum ligado e o supremo marcado sem "
					  + "dinheiro pra ele -- nada sobe, e nada se cobra",
					  DeVegeta() == null && Disse(nomeRuim, "pelo menos 2 letras") && Disse(semDesejo, "pelo menos um desejo")
					  && Disse(semDinheiro, "não subiu") && Math.Abs(pl.Ficha.Zeni - (Desejos.PrecoDoSupremo - 1)) < 1e-6,
					  $"{Ultimos(nomeRuim)} | {Ultimos(semDesejo)} | {Ultimos(semDinheiro)}");
				SupremoSemConferirOBolsoDeTeste = true;
				try { Ouvir(() => ErguerEstatua(pl, semBolso.Codificar())); }
				finally { SupremoSemConferirOBolsoDeTeste = false; }
				Checa("   CONTRA-EXEMPLO (defeito injetado: o menu nao confere o bolso do supremo) -- a estatua sobe SEM o desejo que ele marcou, e a "
					  + "regua de cima REPROVA", DeVegeta() is { TemSupremo: false }, $"{DeVegeta()?.TemSupremo}");
				_sets.RemoveAll(s => !s.Eterno && s.Zona.Hash == vegeta.Hash);
				_esferas.RemoveAll(e => !_sets.Any(s => s.Id == e.Set));

				// ---- erguer pelo menu: o nome, 2 pedidos, o Matar desligado, o supremo em zeni
				pl.Ficha.Zeni = 3 * Desejos.PrecoDoSupremo;
				var escolhida = new ConfigDaEstatua { Nome = "  mega   shenron ", Pedidos = 2, Supremo = ConfigDaEstatua.SupremoEmZeni };
				escolhida.Desligados.Add("matar");
				List<string> ergueu = Ouvir(() => ErguerEstatua(pl, escolhida.Codificar()));
				SetDeEsferas? doMenu = DeVegeta();
				Checa("**O MENU DA ESTATUA ERGUE O SET QUE O CRIADOR ESCOLHEU** (*\"o player q criar o set de esferas escolhe o nome\"*): MEGA SHENRON "
					  + "(o nome limpo, em maiusculas), 2 pedidos, o \"Matar alguém\" desligado e o supremo gravado -- e os 2.000.000 de zeni cobrados",
					  doMenu is { NomeDoDragao: "MEGA SHENRON", Desejos: 2, TemSupremo: true } && doMenu.Desligados.SequenceEqual(["matar"])
					  && Math.Abs(pl.Ficha.Zeni - 2 * Desejos.PrecoDoSupremo) < 1e-6 && _esferas.Count(e => e.Set == doMenu.Id) == Esferas.Total,
					  $"set {doMenu?.NomeDoDragao}/{doMenu?.Desejos}/{string.Join(",", doMenu?.Desligados ?? [])}/{doMenu?.TemSupremo}; zeni {pl.Ficha.Zeni:N0}; "
					  + Ultimos(ergueu));
				if (doMenu == null) throw new InvalidOperationException("sem o set do menu: o resto da familia nao roda");

				// ---- a forca dividida: o fator, a riqueza, os marcos, o potencial e a frase da janela
				double zeniAntesDaRiqueza = pl.Ficha.Zeni;
				DesejoDeDinheiro(pl, doMenu);
				double riquezaDividida = pl.Ficha.Zeni - zeniAntesDaRiqueza;
				SetDeEsferas? eterno = _sets.Find(s => s.Eterno);
				bool eternoInteiro = eterno == null || Math.Abs(FatorDoDragao(eterno) - 1) < 1e-9;
				// (2026-12-09, o pedido 359) a riqueza do set de 2 pedidos sao os 3 milhoes das esferas comuns divididos por 2: 1.500.000
				Checa("**A FORCA DIVIDIDA** (*\"1 pedido = 100%, 2 = 50% cada, 3 = 33% cada\"*, a escolha do dono): no set de 2 pedidos o fator e 1/2 e "
					  + "a riqueza 1.500.000 (os 3 milhoes divididos pelos 2 pedidos, o pedido 359) -- e o Porunga ancestral, que nao e de jogador, "
					  + "continua com a forca inteira",
					  Math.Abs(FatorDoDragao(doMenu) - 0.5) < 1e-9 && Math.Abs(riquezaDividida - 1_500_000) < 1 && eternoInteiro,
					  $"fator {FatorDoDragao(doMenu)}; riqueza {riquezaDividida:N0}; eterno {(eterno == null ? "-" : FatorDoDragao(eterno).ToString())}");
				// (2026-12-09, o pedido 359) a riqueza nao segue mais a forca (sao os 3 milhoes divididos pelos pedidos do set): o defeito injetado
				// se mede no fator, que a regua de cima pede em 1/2
				double fatorInteiro;
				ForcaInteiraDeTeste = true;
				try { fatorInteiro = FatorDoDragao(doMenu); }
				finally { ForcaInteiraDeTeste = false; }
				Checa("   CONTRA-EXEMPLO (defeito injetado: a forca inteira em cada pedido, o jogo de antes) -- o fator volta a 1, e a regua de cima REPROVA",
					  Math.Abs(fatorInteiro - 1) < 1e-9, $"fator {fatorInteiro}");
				Checa("...e o potencial usa a forca de UM pedido (a do set pela metade), e a janela diz os numeros divididos: 1.500.000 (o pedido 359), "
					  + "1 Marco -- e o Poder solta 1,5x do banco (2026-10-29: ele nao se divide)",
					  Math.Abs(PoderDeCadaPedido(doMenu) - doMenu.Poder / 2) < 1e-6 && MarcosNoDragao(doMenu) == 1
					  && EntradaDoDesejo(pl, doMenu, DefDe("dinheiro"), posso: true, juntas: false).Desc == "1.500.000 de zeni no bolso."
					  && Desejos.DescricaoNoDragao(DefDe("poder"), FatorDoDragao(doMenu), MarcosNoDragao(doMenu), true, doMenu.Desejos).Contains("1,5x"),
					  $"poder de um pedido {PoderDeCadaPedido(doMenu):N0} de {doMenu.Poder:N0}; marcos {MarcosNoDragao(doMenu)}; janela "
					  + $"'{EntradaDoDesejo(pl, doMenu, DefDe("dinheiro"), posso: true, juntas: false).Desc}'");

				// ---- o desligado: fora do menu, e o pedido por verbo recusado sem gastar
				doMenu.AtivoEm = TempoDoMundo - 1;
				PorODragaoDePe(pl, doMenu);
				int pedidosAntesDoMatar = doMenu.Pedidos;
				ServerPlayer vitima = Forjar("bancada: a vitima do desligado", pl.Pos, vegeta, "bancada_desejo_v");
				forjados.Add(vitima);
				PedirDesejo(pl, "matar " + vitima.Name);
				Checa("**O DESEJO DESLIGADO NAO ESTA NO DRAGAO**: o \"Matar alguém\" fora do menu dele -- e pedido por verbo, recusado sem gastar pedido",
					  _invocacoes.ContainsKey(doMenu.Id) && !MenuDaqui(pl, doMenu).Any(d => d.Id == "matar") && MenuDaqui(pl, doMenu).Any(d => d.Id == "dinheiro")
					  && doMenu.Pedidos == pedidosAntesDoMatar && !vitima.Ficha.dead,
					  $"dragao de pe {_invocacoes.ContainsKey(doMenu.Id)}; pedidos {pedidosAntesDoMatar} -> {doMenu.Pedidos}; vitima morta {vitima.Ficha.dead}");
				bool matarNoMenu;
				DesligadosIgnoradosDeTeste = true;
				try { matarNoMenu = MenuDaqui(pl, doMenu).Any(d => d.Id == "matar"); }
				finally { DesligadosIgnoradosDeTeste = false; }
				Checa("   CONTRA-EXEMPLO (defeito injetado: o dragao ignora o desligado) -- o Matar volta ao menu, e a regua de cima REPROVA", matarNoMenu);
				FecharAInvocacao(doMenu.Id, "");

				// ---- refazer pelo menu: outro nome, 1 pedido, o Matar de volta -- e o supremo fica (ele nao se compra nem se perde aqui)
				var refeita = new ConfigDaEstatua { Nome = "Shenron Dourado", Pedidos = 1, Supremo = ConfigDaEstatua.SupremoEmZeni };
				double zeniAntesDoRefazer = pl.Ficha.Zeni;
				List<string> refez = Ouvir(() => RefazerOSet(pl, refeita.Codificar()));
				Checa("**REFAZER PELO MENU** (o \"Configurar o dragão\"): SHENRON DOURADO, 1 pedido, nenhum desligado -- o supremo continua gravado e "
					  + "nao se cobra de novo (ele so se compra ao erguer)",
					  doMenu is { NomeDoDragao: "SHENRON DOURADO", Desejos: 1, TemSupremo: true } && doMenu.Desligados.Count == 0
					  && Math.Abs(pl.Ficha.Zeni - zeniAntesDoRefazer) < 1e-6,
					  $"{doMenu.NomeDoDragao}/{doMenu.Desejos}/{string.Join(",", doMenu.Desligados)}/{doMenu.TemSupremo}; zeni {zeniAntesDoRefazer:N0} -> "
					  + $"{pl.Ficha.Zeni:N0}; {Ultimos(refez)}");

				// ---- o disco: o nome e os desligados atravessam o arquivo
				var paraODisco = new ConfigDaEstatua { Nome = "Shenron Dourado", Pedidos = 3 };
				paraODisco.Desligados.Add("tecnologia");
				Ouvir(() => RefazerOSet(pl, paraODisco.Codificar()));
				SalvarEsferas();
				LivroDasEsferas? lido = System.Text.Json.JsonSerializer.Deserialize<LivroDasEsferas>(System.IO.File.ReadAllText(CaminhoDasEsferas),
					new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
				SetDeEsferas? doDisco = lido?.Sets.Find(s => s.Id == doMenu.Id);
				Checa("...e O DISCO GUARDA A CONFIGURACAO: o nome, os 3 pedidos e o desejo desligado voltam do esferas.json",
					  doDisco is { NomeDoDragao: "SHENRON DOURADO", Desejos: 3 } && doDisco.Desligados.SequenceEqual(["tecnologia"]),
					  $"{doDisco?.NomeDoDragao}/{doDisco?.Desejos}/{string.Join(",", doDisco?.Desligados ?? [])}");

				// ---- (2026-12-07, o pedido 307) O CORPO DE SAIYAJIN SAIU DO MENU DA ESTATUA -- o dono: *"nem os sets feitos por jogadores
				// poderiam ter essa opcao"*. O set gravado ANTES com ele desligado volta do disco SEM ele, pela mesma leitura da carga do mundo
				// (`LerOLivroDasEsferas`): senao a linha "desligados por quem ergueu" o citaria pra sempre (a copia por jogador nao se refaz).
				doMenu.Desligados = ["corpo_saiyajin", "tecnologia"];   // o set como o disco o guardou antes do pedido 307
				SalvarEsferas();
				bool discoComOCorpo = System.IO.File.ReadAllText(CaminhoDasEsferas).Contains("\"corpo_saiyajin\"", StringComparison.Ordinal);
				SetDeEsferas? daCarga = LerOLivroDasEsferas()?.Sets.Find(s => s.Id == doMenu.Id);
				Checa("(307) O SET DO DISCO COM O CORPO DE SAIYAJIN DESLIGADO CARREGA SEM ELE -- o nome, os pedidos e o outro desligado ficam",
					  discoComOCorpo && daCarga is { NomeDoDragao: "SHENRON DOURADO", Desejos: 3 } && daCarga.Desligados.SequenceEqual(["tecnologia"]),
					  $"no disco {discoComOCorpo}; {daCarga?.NomeDoDragao}/{daCarga?.Desejos}/{string.Join(",", daCarga?.Desligados ?? [])}");

				// Os ajustaveis nao o trazem; o texto de configuracao que ainda o cita (o `db_refazer` de uma janela aberta antes do pedido 307)
				// refaz o set e regrava sem ele; e um desejo que nunca existiu continua recusado.
				string[] ajustaveis307 = [.. ConfigDaEstatua.Ajustaveis.Select(d => d.Id)];
				Checa("(307) O MENU DA ESTATUA NAO OFERECE O CORPO DE SAIYAJIN pra ligar ou desligar -- e oferece o resto (a Riqueza, os Marcos)",
					  !ajustaveis307.Contains("corpo_saiyajin") && ajustaveis307.Contains("dinheiro") && ajustaveis307.Contains("marcos"),
					  string.Join(",", ajustaveis307));
				doMenu.Desligados = ["corpo_saiyajin", "tecnologia"];   // a configuracao que a janela de antes do pedido 307 mostrava
				ConfigDaEstatua velha307 = ConfigDoSet(doMenu);
				velha307.Pedidos = 2;
				string daJanela307 = velha307.Codificar();
				List<string> refezVelha = Ouvir(() => RefazerOSet(pl, daJanela307));
				Checa("(307) O SET GRAVADO COM O CORPO DE SAIYAJIN DESLIGADO SE REFAZ PELO MENU e regrava sem ele -- o resto da configuracao vale",
					  daJanela307.Contains("corpo_saiyajin", StringComparison.Ordinal) && doMenu.Desejos == 2 && doMenu.NomeDoDragao == "SHENRON DOURADO"
					  && doMenu.Desligados.SequenceEqual(["tecnologia"]) && !Disse(refezVelha, "para desligar"),
					  $"{daJanela307} -> {doMenu.Desejos}/{doMenu.NomeDoDragao}/{string.Join(",", doMenu.Desligados)} | {Ultimos(refezVelha)}");
				int pedidosAntesDoInventado = doMenu.Desejos;
				string desligadosAntesDoInventado = string.Join(",", doMenu.Desligados);
				List<string> refezInventado = Ouvir(() => RefazerOSet(pl, "cfg|nome=Shenron Dourado|pedidos=1|sem=desejo_inventado"));
				Checa("(307) ...E UM DESEJO QUE NUNCA EXISTIU CONTINUA RECUSADO no menu da estatua -- o set fica como estava",
					  Disse(refezInventado, "desejo_inventado") && Disse(refezInventado, "para desligar") && pedidosAntesDoInventado != 1
					  && doMenu.Desejos == pedidosAntesDoInventado && string.Join(",", doMenu.Desligados) == desligadosAntesDoInventado,
					  $"{pedidosAntesDoInventado} -> {doMenu.Desejos}; {desligadosAntesDoInventado} -> {string.Join(",", doMenu.Desligados)} | "
					  + Ultimos(refezInventado));

				// ---- (2026-12-09, o pedido 357) O SUPER SAIYAJIN SAIU DA TABELA -- o dono: *"tira os pedidos da esferas de poder liberar super
				// saiyajins"*. O set gravado antes com ele desligado carrega e se refaz sem ele, como o corpo de Saiyajin do pedido 307; e o
				// reset das skills e um desejo da tabela como os outros: o menu da estatua o oferece pra ligar ou desligar.
				doMenu.Desligados = ["super_saiyajin", "tecnologia"];   // o set como o disco o guardou antes do pedido 357
				SalvarEsferas();
				bool discoComOSsj = System.IO.File.ReadAllText(CaminhoDasEsferas).Contains("\"super_saiyajin\"", StringComparison.Ordinal);
				SetDeEsferas? daCarga357 = LerOLivroDasEsferas()?.Sets.Find(s => s.Id == doMenu.Id);
				Checa("(357) O SET DO DISCO COM O SUPER SAIYAJIN DESLIGADO CARREGA SEM ELE -- o nome, os pedidos e o outro desligado ficam",
					  discoComOSsj && daCarga357 is { NomeDoDragao: "SHENRON DOURADO" } && daCarga357.Desejos == doMenu.Desejos
					  && daCarga357.Desligados.SequenceEqual(["tecnologia"]),
					  $"no disco {discoComOSsj}; {daCarga357?.NomeDoDragao}/{daCarga357?.Desejos}/{string.Join(",", daCarga357?.Desligados ?? [])}");
				string[] ajustaveis357 = [.. ConfigDaEstatua.Ajustaveis.Select(d => d.Id)];
				Checa("(357) O MENU DA ESTATUA NAO OFERECE O SUPER SAIYAJIN pra ligar ou desligar -- e oferece o 'Resetar as skills'",
					  !ajustaveis357.Contains("super_saiyajin") && ajustaveis357.Contains(Desejos.IdDeResetarAsSkills),
					  string.Join(",", ajustaveis357));
				doMenu.Desligados = ["super_saiyajin", "tecnologia"];   // a configuracao que a janela de antes do pedido 357 mostrava
				ConfigDaEstatua velha357 = ConfigDoSet(doMenu);
				velha357.Pedidos = 3;
				string daJanela357 = velha357.Codificar();
				List<string> refez357 = Ouvir(() => RefazerOSet(pl, daJanela357));
				Checa("(357) O SET GRAVADO COM O SUPER SAIYAJIN DESLIGADO SE REFAZ PELO MENU e regrava sem ele -- o resto da configuracao vale",
					  daJanela357.Contains("super_saiyajin", StringComparison.Ordinal) && doMenu.Desejos == 3 && doMenu.NomeDoDragao == "SHENRON DOURADO"
					  && doMenu.Desligados.SequenceEqual(["tecnologia"]) && !Disse(refez357, "para desligar"),
					  $"{daJanela357} -> {doMenu.Desejos}/{doMenu.NomeDoDragao}/{string.Join(",", doMenu.Desligados)} | {Ultimos(refez357)}");

				Checa("...e o nome so e livre fora da Terra e de Namek: o Shenlong e o Porunga nao mudam pelo menu",
					  ConfigDaEstatua.NomeNoPlaneta("Earth", "Outro") == Esferas.NomeDoShenlong && ConfigDaEstatua.NomeNoPlaneta("Namek", "Outro") == "PORUNGA");
			}
			finally
			{
				_dominios.Remove(dominioDaBancada);
				SupremoSemConferirOBolsoDeTeste = ForcaInteiraDeTeste = DesligadosIgnoradosDeTeste = false;
			}

			// =====================================================================
			// (2026-10-31, os pedidos 196 e 197) A CHAVE DA SALA E AS SALAS QUE OS DRAGOES REVELAM
			// =====================================================================
			GD.Print("[desejo] -- (os pedidos 196 e 197) a Chave da Sala do Tempo e as salas que os dragoes revelam --");
			string chave = Jandirus.Core.Items.CatalogoDeItens.ChaveDaSala;
			DesejoDef DaTabela(string id) => Desejos.Todos.Concat(Desejos.DoSuper).Concat(Desejos.DaBlackStar).First(d => d.Id == id);
			var shenronDaChave = new SetDeEsferas { Id = 991, Poder = 1e6, Desejos = 1, NomeDoDragao = "SHENRON" };
			List<string>? avisosDeFora = EscutaDeAvisos;
			EscutaDeAvisos = [];
			try
			{
				// D1. a chave em todo dragao
				bool emTodos = Desejos.Menu(Esferas.PoderDoEterno, 1, false, 0).Any(d => d.Id == Desejos.IdDaChaveDaSala)
							   && MenuDaqui(pl, _setNegro).Any(d => d.Id == Desejos.IdDaChaveDaSala)
							   && Desejos.MenuDoSuper(false, false, 0).Any(d => d.Id == Desejos.IdDaChaveDaSala);
				Checa("(o pedido 196) D1. **A CHAVE DA SALA DO TEMPO E UM DESEJO DE TODO DRAGAO**: o Shenron, as Black Star e o Super Shenlong a oferecem", emTodos);

				// D2. o desejo da a chave, direto pra mochila -- uma, de qualquer dragao
				pl.Mochila.Tirar(chave, 99);
				bool doShenron = Conceder(pl, shenronDaChave, DaTabela(Desejos.IdDaChaveDaSala), "");
				Checa("(o pedido 196) D2. **O DESEJO DA A CHAVE DIRETO PRA MOCHILA** de quem pede",
					  doShenron && pl.Mochila.Quantos(chave) == 1, $"concedeu {doShenron}; {pl.Mochila.Quantos(chave)} chave(s)");
				bool deuOSuper = ConcederDoSuper(pl, pl, DaTabela(Desejos.IdDaChaveDaSala), "");
				Checa("(o pedido 196) D2b. ...e o Super Shenlong tambem da UMA (e um item, e nao um numero que o fator 20 multiplique)",
					  deuOSuper && pl.Mochila.Quantos(chave) == 2, $"concedeu {deuOSuper}; {pl.Mochila.Quantos(chave)} chave(s)");
				pl.Mochila.Tirar(chave, 99);

				// D3. as Black Star: a sala mais perto, de qualquer dilatacao -- so nelas
				Checa("(o pedido 197) D3. o pedido da sala mais proxima e SO DAS BLACK STAR: o Shenron nao o oferece",
					  MenuDaqui(pl, _setNegro).Any(d => d.Id == Desejos.IdDaSalaMaisProxima) && !MenuDaqui(pl, shenronDaChave).Any(d => d.Id == Desejos.IdDaSalaMaisProxima));
				SalaNoUniverso? maisPerto = SalaMaisPertoDe(pl, null);
				Vec2 daqui = DeOndePedeASala(pl);
				SistemaId celula = SistemaId.De(daqui);
				SalaNoUniverso? pelaVarredura = SalaDePlaneta.NaRegiao(SeedDoUniverso, celula.Sx, celula.Sy, 48)
					.Where(s => !ZonaMorta(Espaco.ZonaDe(s.Corpo))).OrderBy(s => (s.Corpo.Pos - daqui).Length).Cast<SalaNoUniverso?>().FirstOrDefault();
				EscutaDeAvisos.Clear();
				bool disseASala = Conceder(pl, _setNegro, DaTabela(Desejos.IdDaSalaMaisProxima), "");
				string ouviu = string.Join(" | ", EscutaDeAvisos);
				Checa("(o pedido 197) D3b. **AS BLACK STAR DIZEM A SALA DO TEMPO MAIS PROXIMA**: o mundo sorteado (fora a Terra) com sala mais perto de quem pede -- o nome, o setor e o tempo la dentro",
					  maisPerto is { } mp && disseASala && !mp.Corpo.Premade && ouviu.Contains(NomeDoMundo(mp.Corpo)) && ouviu.Contains($"[{mp.Sx}:{mp.Sy}]")
					  && ouviu.Contains(SalaDePlaneta.TextoDaDilatacao(mp.Dilatacao)), $"{maisPerto?.Corpo.Nome}; {ouviu}");
				Checa("(o pedido 197) D3c. ...e ela e A MAIS PERTO de verdade: a mesma da varredura inteira de 48 celulas em volta",
					  maisPerto is { } a1 && pelaVarredura is { } b1 && a1.Corpo.Seed == b1.Corpo.Seed, $"{maisPerto?.Corpo.Nome} x {pelaVarredura?.Corpo.Nome}");

				// D4. o Super: a pergunta, e a sala da dilatacao escolhida
				// A LINHA PELO CAMINHO DE PRODUCAO do menu do Super (`EntradasDoSuper` -> `EntradaDoSuper`), e nao pelo `EntradaDoDesejo`: a r1 media a
				// funcao errada e passava, e o robo achou a janela sem a pergunta.
				EntradaDoDragao entrada = EntradasDoSuper(pl, "sdb_invocar", posso: true, registrando: false, ehKaioshin: false, haProcuracao: false)
					.First(x => x.Id == Desejos.IdDaSalaRevelada);
				Checa("(o pedido 197) D4. **O SUPER SHENLONG PERGUNTA QUAL SALA**: uma resposta por linha da tabela, de 3 meses a 5 anos por dia",
					  entrada.TemPergunta && entrada.Escolhas.Count == SalaDePlaneta.Tabela.Length
					  && entrada.Escolhas[0].Rotulo.StartsWith("3 meses") && entrada.Escolhas[^1].Rotulo.StartsWith("5 anos"),
					  string.Join(" | ", entrada.Escolhas.Select(c => $"{c.Rotulo} ({c.Pedido})")));
				// A ESCOLHIDA NAO E A DA MAIS PERTO: o contra-exemplo (a busca sem a escolha) so reprova se as duas forem diferentes
				double anos = maisPerto?.Dilatacao == 2 ? 1 : 2;
				SalaNoUniverso? escolhida = SalaMaisPertoDe(pl, anos);
				EscutaDeAvisos.Clear();
				bool revelou = ConcederDoSuper(pl, pl, DaTabela(Desejos.IdDaSalaRevelada), anos.ToString(System.Globalization.CultureInfo.InvariantCulture));
				string ouviuDoSuper = string.Join(" | ", EscutaDeAvisos);
				Checa($"(o pedido 197) D4b. **...E REVELA A SALA ESCOLHIDA**: a de {SalaDePlaneta.TextoDaDilatacao(anos)} por dia mais perto de quem pede -- o nome e o setor",
					  escolhida is { } es && Math.Abs(es.Dilatacao - anos) < 1e-9 && revelou && ouviuDoSuper.Contains(NomeDoMundo(es.Corpo))
					  && ouviuDoSuper.Contains($"[{es.Sx}:{es.Sy}]"), $"{escolhida?.Corpo.Nome} ({escolhida?.Dilatacao}); {ouviuDoSuper}");
				SalaNoUniverso? semEscolha;
				SalaReveladaSemEscolhaDeTeste = true;
				try { semEscolha = SalaMaisPertoDe(pl, anos); }
				finally { SalaReveladaSemEscolhaDeTeste = false; }
				Checa("   DEFEITO INJETADO (a busca ignora a escolha): devolve a sala mais perto de QUALQUER dilatacao -- a regua D4b reprovaria",
					  semEscolha is { } sem && Math.Abs(sem.Dilatacao - anos) > 1e-9, $"{semEscolha?.Corpo.Nome} ({semEscolha?.Dilatacao})");
				bool foraDaTabela = ConcederDoSuper(pl, pl, DaTabela(Desejos.IdDaSalaRevelada), "7");
				Checa("(o pedido 197) D4c. ...e uma escolha fora da tabela (7 anos) e recusada sem gastar o pedido", !foraDaTabela);
			}
			finally
			{
				SalaReveladaSemEscolhaDeTeste = false;
				pl.Mochila.Tirar(chave, 99);
				EscutaDeAvisos = avisosDeFora;
			}
		}
		catch (Exception ex)
		{
			// ============================ UMA EXCECAO E UMA FALHA, E NAO UM FIM ============================
			// Esta bancada roda dentro do tratador de pacote da rede, e **ele engole excecao num aviso**
			// (`GameServer.cs`, o `catch` do `Wire`). Sem este bloco a bancada parava no meio e imprimia
			// "N OK, 0 FALHA" -- um relatorio verde de um teste que nao terminou. Ja aconteceu nesta
			// sessao, com um `Livro` nulo num corpo forjado.
			// ==========================================================================================
			falhou++;
			GD.PrintErr($"  FALHA (EXCECAO -- a bancada parou aqui): {ex}");
		}
		finally
		{
			// ---- o mundo volta ----
			SuperShenronDeQualquerLugarDeTeste = false;   // o palco da secao 10
			foreach (ServerPlayer f in forjados)
			{
				_players.Remove(f.Id);
				ZoneList(f.Zone.Hash).Remove(f);
			}

			_sets.Clear();
			_sets.AddRange(setsGuardados);
			_esferas.Clear();
			_esferas.AddRange(esferasGuardadas);
			_invocacoes.Clear();

			foreach ((int n, string dono, string nome) in supersGuardadas)
				if (_supers.Find(s => s.Numero == n) is { } s) { s.Dono = dono; s.DonoNome = nome; }
			_cicloDasSupers = cicloGuardado;
			_supersDormemAte = dormemGuardado;   // (2026-12-10, o pedido 360)
			(_benefSig, _benefNome, _pedidoDoBenef, _alvoDoPedido) = benefGuardado;
			_disputasDeSuper.Clear();
			_ofertasDeGuarda.Clear();
			_precoPendente = default;

			_adiantoDoCeu = ceuGuardado;

			pl.Race = racaGuardada;
			pl.Class = classeGuardada;
			pl.Ficha.ParentRace = racaMaeGuardada;
			pl.Ficha.BP = bpGuardado;
			pl.Ficha.Zeni = zeniGuardado;
			pl.Idade = idadeGuardada;
			pl.Ficha.Idade = idadeGuardada;
			pl.Ficha.godtongue = linguaGuardada;
			pl.Ficha.wishedpoints = 0;
			pl.Ficha.Statify();
			MoveToZone(pl.Id, zonaGuardada, posGuardada);

			_tronos.Clear();
			foreach ((string k, string v) in tronosGuardados) _tronos[k] = v;

			SalvarEsferas();
			SalvarSupers();

			// A BANCADA CHAMA `Persistir` (o revive, o zeni, a idade): o disco levou os numeros de
			// mentira. Devolver so o campo em memoria deixaria o save com eles.
			Persistir(pl);

			EscutaDosDesejos = null;
			EscutaDasSupers = null;
			EscutaDeAvisos = escutaDeAvisosAntes;
		}

		GD.Print($"===== BANCADA DOS DESEJOS: {ok} OK, {falhou} FALHA =====\n");
	}

	// =====================================================================
	// AS FERRAMENTAS DA BANCADA
	// =====================================================================
	/// <summary>
	/// UM CORPO COM IDENTIDADE PROPRIA. Conta e slot nao sao enfeite: sem eles nao ha
	/// <see cref="ServerPlayer.Assinatura"/>, e a assinatura e o que a procuracao, o claim e o bloqueio
	/// do criador comparam -- a bancada mediria "vazio contra vazio" e chamaria isso de resultado.
	///
	/// `Peer` NULO: e por isso que os alvos de desejo perguntam <see cref="EhPessoa"/> e nao
	/// `EhJogador` -- ver o cabecalho de `Pessoas`. Um segundo caminho "so pra teste" mediria o
	/// caminho de teste.
	/// </summary>
	private ServerPlayer Forjar(string nome, Vec2 onde, ZoneKey zona, string conta)
	{
		var novo = new ServerPlayer
		{
			Id = _nextId++,
			Peer = null,
			Name = nome,
			Race = "Human",
			Genero = "Male",
			Idade = 25,
			Zone = zona,
			Pos = onde,
			Conta = conta,
			Slot = 0,

			// ============================ A FICHA NASCE PELA PORTA DE NASCIMENTO ============================
			// `new Fighter { BP = ... }` parece bastar e **nao basta**: o `UPMod` (o "Potential" da raca)
			// fica no default, o `relBPmax` cola no BP atual, e **o `CapCheck` devolve ZERO**. A bancada
			// pegou isso na cara: o desejo de "Poder" concedia e o BP nao mexia -- exatamente o bug do
			// `UPMod = 0` que a memoria deste projeto ja registra.
			//
			// `Birth.Nascer` e a porta unica de nascimento (servidor, NPCs e ferramentas usam so ela),
			// entao um corpo de bancada montado por ela responde `CapCheck`, `Statify` e envelhecimento
			// como qualquer personagem -- e a bancada mede o jogo, e nao uma ficha de mentira.
			// ==========================================================================================
			Ficha = _racas != null
				? Jandirus.Core.Races.Birth.Nascer(_racas, "Human", "", new Random(1234), nome)
				: new Jandirus.Core.Stats.Fighter { Race = "Human", BP = 100_000 },

			// ============================ O LIVRO NAO E ENFEITE ============================
			// `ServerPlayer.Livro` nasce `null!` e quem o preenche e o login. Sem ele, o `AplicarPoderes`
			// (que TODO desejo que mexe em stat chama) estoura num `pl.Livro.Aprendidas` -- e a excecao
			// sobe pelo tratador de pacote da rede, que a engole num aviso. **A bancada parava no meio e
			// dizia "N OK, 0 FALHA"**, que e o pior jeito de um teste falhar.
			// ==========================================================================
			Livro = new Jandirus.Core.Skills.SkillBook(),
		};
		novo.Ficha.Race = "Human";
		novo.Ficha.Class = "Normal";
		novo.Ficha.BP = 100_000;
		PorNoMundo(novo);
		novo.Ficha.Ki = novo.Ficha.MaxKi;
		return novo;
	}

	/// <summary>
	/// O DRAGAO DE PE PRA `quem`, do zero -- derruba o que estiver la, junta as sete na mao dele e
	/// invoca **pelo verbo de producao**.
	///
	/// ============================ ELA EXISTE PORQUE A BANCADA JA MENTIU SEM ELA ============================
	/// `InvocarODragao` recusa quando ja ha invocacao de pe (a trava por SET, que e o conserto do furo
	/// maior do original). Sem derrubar a anterior, a segunda metade da bancada pedia desejos **sem
	/// dragao nenhum**: `PedirDesejo` recusava calado, os campos nao mudavam, e tres checagens ficavam
	/// vermelhas por um motivo que nao tinha nada a ver com o que elas mediam -- e a familia do
	/// `aged_out` ficava **verde por vacuidade**, que e pior.
	/// ==================================================================================================
	/// </summary>
	private void PorODragaoDePe(ServerPlayer quem, SetDeEsferas s)
	{
		FecharAInvocacao(s.Id, "");
		s.Pedidos = 0;
		foreach (Esfera e in _esferas.Where(x => x.Set == s.Id))
		{
			e.PorZona(quem.Zone);
			e.Portador = quem.Id;
			e.X = quem.Pos.X;
			e.Y = quem.Pos.Y;
		}
		InvocarODragao(quem);
	}

	/// <summary>
	/// DESPERTA O KI DIVINO com maestria cheia. **A bancada precisa dele por causa do `LinhasAbertas`**:
	/// as tres escadas divinas (GodKi, Rose e Mistico) so existem pra quem despertou, e a CLASSE apenas
	/// escolhe qual das tres. Sem isto, "a Rose abriu" leria `LinhaFechada` antes e depois.
	/// </summary>
	private static void DespertarOKiDivino(ServerPlayer quem)
	{
		quem.Ficha.godki ??= new Jandirus.Core.Stats.GodKiState();
		quem.Ficha.godki.awakened = true;
		quem.Ficha.godki.mastery = 100;
	}

	/// <summary>
	/// PoE `quantas` Super Esferas na mao de alguem, e TIRA o resto dele. Sem a segunda metade, uma
	/// checagem que espera "3 de 7" leria as sete de um teste anterior.
	/// </summary>
	private void DarSupers(ServerPlayer quem, int quantas)
	{
		foreach (SuperEsfera s in _supers)
			if (string.Equals(s.Dono, quem.Assinatura, StringComparison.Ordinal))
			{ s.Dono = ""; s.DonoNome = ""; }

		foreach (SuperEsfera s in _supers.Take(quantas))
		{
			s.Dono = quem.Assinatura;
			s.DonoNome = quem.Name;
		}
		_supersDormemAte = 0;   // (2026-12-10, o pedido 360) dar as sete na bancada acorda o Super Shenlong (os desejos encadeados)
		SalvarSupers();
	}

	/// <summary>
	/// O `Mutacao` da `--provateste`, na mesma forma e pelo mesmo motivo: **uma checagem que nunca soube
	/// ficar vermelha e indistinguivel de checagem nenhuma**.
	///
	/// (E uma copia da `MutacaoDeEsfera` de proposito -- ela e do arquivo da Fase 1, e importar o
	/// delegate de la amarraria as duas bancadas pelo tipo do `Checa`. Sao quinze linhas.)
	/// </summary>
	private static void MutacaoDeDesejo(ChecagemDeDesejo Checa, string oQue, string oDefeito,
										Func<bool> criterio, Action estragar, Action consertar)
	{
		Checa(oQue, criterio(),
			  "o criterio ja reprova ANTES do defeito -- nao ha nada sendo injetado aqui");

		bool caiu;
		try
		{
			estragar();
			caiu = !criterio();
		}
		finally { consertar(); }

		Checa($"   DEFEITO INJETADO ({oDefeito}): o MESMO criterio REPROVA", caiu,
			  "a checagem de cima e decoracao -- ela nao sabe ficar vermelha");
		Checa("   ...e desfeito o defeito ele volta a passar (era a causa, e nao um estrago que ficou)",
			  criterio());
	}
}
