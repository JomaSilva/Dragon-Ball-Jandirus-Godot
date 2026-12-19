using Godot;
using Jandirus.Core.Lingua;
using Jandirus.Core.Ranks;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// BANCADA `--traducaoteste` -- O INGLES DAS FRASES DO SERVIDOR (2026-12-06, o pedido 303). O dono: *"Tem varios textos q mesmo
/// botando o jogo em ingles ainda fica em portugues, tipo quando um boss aparece q o jogo fala "vegeta em earth" e tb em view session,
/// cor de pele na criacao do personagem entre outros"*.
///
/// Cada frase consertada e uma regua T. O portugues sai da PRODUCAO -- o catalogo (`npcs.json`, `visual.json`, `skills.json`), a
/// constante, a funcao do Core, ou o trecho do `res://Server/...cs` que o escreve -- e o dicionario do disco (`lingua-en.json`) tem
/// que devolver o ingles esperado, sem cara de portugues. As frases MONTADAS (o aviso do vilao do Inferno, o "view session", o Who, a
/// recusa de quem nao e o dono, o scanner medico, o servico do Outro Mundo, a agenda e a situacao do torneio) chamam a funcao de
/// producao com valores fixos: o portugues tem que ser o de antes (ou o novo, onde ele mudou) e o ingles sai inteiro. As reguas de
/// "PASSA PELA FUNCAO NOVA" leem a linha que chama a funcao. A contraprova: uma frase inventada, sem linha, fica em portugues.
///
/// Sem porta e sem cliente: corpos forjados (`ServerPlayer` sem `Peer`), e o que foi mexido no servidor (a prova do cargo, a agenda
/// e o torneio) volta como estava no `finally`.
///
///     Godot --headless --server --port 10880 --traducaoteste
/// </summary>
public sealed partial class GameServer
{
	/// <summary>O id dos corpos forjados -- longe dos ids que o mundo da.</summary>
	private const int IdDoCorpoDaTraducao = 963_303;

	private bool _trRodou;
	private int _trOk, _trFalhou;

	private void AfirmarTr(string nome, bool cond, string detalhe)
	{
		if (cond) { _trOk++; GD.Print($"[traducao]   OK    {nome}   [{detalhe}]"); }
		else { _trFalhou++; GD.PrintErr($"[traducao]   FALHA {nome}   [{detalhe}]"); }
	}

	/// <summary>O fonte do servidor como o jogo o carrega (`res://Server/...`), ou "" sem ele.</summary>
	private static string TrFonte(string arquivo)
	{
		string caminho = $"res://Server/{arquivo}";
		return Godot.FileAccess.FileExists(caminho) ? Godot.FileAccess.GetFileAsString(caminho) : "";
	}

	/// <summary>O fonte ainda escreve estes trechos? (A frase portuguesa que a regua le e a mesma que o jogador recebe.)</summary>
	private static bool TrTem(string arquivo, params string[] trechos)
	{
		string fonte = TrFonte(arquivo);
		return fonte.Length > 0 && trechos.All(x => fonte.Contains(x, StringComparison.Ordinal));
	}

	/// <summary>
	/// UMA FRASE INTEIRA: o portugues achado na producao (`achou`) vira o ingles esperado, e o ingles nao parece portugues.
	/// </summary>
	private void TrIngles(Tradutor t, string rotulo, string oQue, bool achou, string pt, string esperado)
	{
		string en = t.Traduzir(pt);
		bool igual = en == esperado, cru = t.ParecePortugues(en);
		AfirmarTr($"{rotulo}: {oQue}", achou && igual && !cru,
				  !achou ? $"a producao nao escreve mais '{pt}'"
				  : $"'{pt}' -> '{en}'" + (igual ? "" : $" (esperado '{esperado}')") + (cru ? " (parece portugues)" : ""));
	}

	/// <summary>
	/// UMA FRASE MONTADA: a funcao de producao escreveu o portugues esperado (`ptEsperado`), ele vira o ingles esperado, e o ingles
	/// nao parece portugues.
	/// </summary>
	private void TrMontada(Tradutor t, string rotulo, string oQue, string pt, string ptEsperado, string esperado)
	{
		string en = t.Traduzir(pt);
		bool mesmo = pt == ptEsperado, igual = en == esperado, cru = t.ParecePortugues(en);
		AfirmarTr($"{rotulo}: {oQue}", mesmo && igual && !cru,
				  (mesmo ? $"'{pt}'" : $"o portugues mudou: '{pt}' (esperado '{ptEsperado}')") + $" -> '{en}'"
				  + (igual ? "" : $" (esperado '{esperado}')") + (cru ? " (parece portugues)" : ""));
	}

	/// <summary>A PRODUCAO PASSA PELA FUNCAO NOVA: cada linha (sem o recuo) esta no fonte.</summary>
	private void TrChamada(string rotulo, string oQue, string arquivo, params string[] linhas)
	{
		string fonte = TrFonte(arquivo);
		var lidas = new HashSet<string>(fonte.Split('\n').Select(l => l.Trim()), StringComparer.Ordinal);
		string? falta = linhas.FirstOrDefault(l => !lidas.Contains(l));
		AfirmarTr($"{rotulo}: {oQue}", fonte.Length > 0 && falta == null,
				  fonte.Length == 0 ? $"'{arquivo}' nao foi lido" : falta == null ? $"{linhas.Length} linha(s) em {arquivo}" : $"falta: {falta}");
	}

	public void RodarBancadaDaTraducao()
	{
		if (_trRodou) return;
		_trRodou = true;
		_trOk = _trFalhou = 0;
		GD.Print("[traducao] ================ O INGLES DAS FRASES DO SERVIDOR (dono, 2026-12-06, o pedido 303) ================");
		try
		{
			string json = Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json");
			Tradutor t = Tradutor.DoJson(json);
			AfirmarTr("(montagem) o dicionario do disco e os catalogos do servidor carregaram",
					  t.Exatas > 1000 && t.Moldes > 100 && _moldes != null && _visual != null && _skills != null,
					  $"{t.Exatas} exatas, {t.Moldes} moldes; moldes {_moldes != null}, visual {_visual != null}, skills {_skills != null}");
			TrNomes(t);
			TrTons(t);
			TrProvaDoCargo(t);
			TrOutrasFrases(t);
			TrFrasesMontadas(t);
			TrQuests(t);
			TrContraprova(t);
			TrGuia(t); // (2026-12-14, o pedido 376)
			// (2026-12-18, o pedido 433) Os termos das grades e os dois avisos de busca vazia.
			string criacao = Godot.FileAccess.GetFileAsString("res://Client/CreationScreen.cs");
			(string Pt, string En)[] termos =
			[
				("Todos os estilos", "All styles"), ("Curtos", "Short"), ("Médios", "Medium"), ("Longos", "Long"),
				("Espetados", "Spiky"), ("Presos", "Tied back"), ("Sem cabelo", "Bald"), ("Todas as peças", "All clothing"),
				("Conjuntos", "Outfits"), ("Armaduras", "Armor"), ("Tronco", "Torso"), ("Pernas", "Legs"), ("Capas", "Capes"),
				("Mãos", "Hands"), ("Pés", "Feet"), ("Cabeça", "Head"), ("Acessórios", "Accessories"),
				("Buscar cabelo", "Search hair"), ("Buscar roupa", "Search clothing"),
				("Nenhum cabelo encontrado.", "No hairstyles found."), ("Nenhuma roupa encontrada.", "No clothing found.")
			];
			foreach (var (pt, en) in termos)
				TrIngles(t, "TR433", pt, criacao.Contains('"' + pt + '"', StringComparison.Ordinal), pt, en);
		}
		catch (Exception e)
		{
			AfirmarTr("a bancada correu ate o fim sem excecao", false, $"{e.GetType().Name}: {e.Message}");
			GD.PrintErr(e.ToString());
		}
		finally
		{
			GD.Print($"[traducao] ================ {_trOk} OK, {_trFalhou} FALHA(S) ================");
		}
	}

	// =====================================================================
	// os nomes dos catalogos e a patente do invasor
	// =====================================================================
	private void TrNomes(Tradutor t)
	{
		GD.Print("[traducao] -- os nomes do `npcs.json` e a patente do soldado invasor --");
		string? ginyu = _moldes?.Get("ginyu")?.Nome;
		TrIngles(t, "T1. **O CAPITAO GINYU TEM INGLES**", "o nome do molde `ginyu`", ginyu == "Capitão Ginyu", "Capitão Ginyu", "Captain Ginyu");
		string[] yardrat = _moldes?.Get("mestre_yardrat")?.Nomes ?? [];
		TrIngles(t, "T2. **O MESTRE DO YARDRAT TEM INGLES**", "o nome do molde `mestre_yardrat`", yardrat.Contains("Mestre Pybara"),
				 "Mestre Pybara", "Master Pybara");
		string[] kaioshins = _moldes?.Get("supremo_kaioh")?.Nomes ?? [];
		TrIngles(t, "T3. **O KAIOSHIN DO NORTE TEM INGLES**", "um nome do molde `supremo_kaioh`", kaioshins.Contains("Kaioshin do Norte"),
				 "Kaioshin do Norte", "North Kaioshin");
		TrIngles(t, "T4. **O KAIOSHIN DO SUL TEM INGLES**", "um nome do molde `supremo_kaioh`", kaioshins.Contains("Kaioshin do Sul"),
				 "Kaioshin do Sul", "South Kaioshin");
		TrIngles(t, "T5. **O KAIOSHIN DO OESTE TEM INGLES**", "um nome do molde `supremo_kaioh`", kaioshins.Contains("Kaioshin do Oeste"),
				 "Kaioshin do Oeste", "West Kaioshin");
		TrIngles(t, "T6. **O GRANDE KAIOSHIN TEM INGLES**", "um nome do molde `supremo_kaioh`", kaioshins.Contains("Grande Kaioshin"),
				 "Grande Kaioshin", "Grand Kaioshin");
		TrIngles(t, "T7. **O SOLDADO INVASOR TEM INGLES**", "a patente que a invasao poe no nome (o nome fica como veio)",
				 TrTem("GameServer.Invasao.cs", "d.Name = (lider ? \"General \" : \"Soldado \") + d.Name;"), "Soldado Kiwi", "Soldier Kiwi");
	}

	// =====================================================================
	// os tons de pele da criacao do personagem
	// =====================================================================
	private void TrTons(Tradutor t)
	{
		GD.Print("[traducao] -- os tons de pele da criacao (`visual.json` e a raca de planeta) --");
		List<string> humano = _visual?.CorposDe("Human").Tons ?? [];
		List<string> namek = _visual?.CorposDe("Namekian").Tons ?? [];
		TrIngles(t, "T8. **A PELE CLARA TEM INGLES**", "um tom do Humano", humano.Contains("Pele clara"), "Pele clara", "Light skin");
		TrIngles(t, "T9. **A PELE MORENA TEM INGLES**", "um tom do Humano", humano.Contains("Pele morena"), "Pele morena", "Tan skin");
		TrIngles(t, "T10. **A PELE NEGRA TEM INGLES**", "um tom do Humano", humano.Contains("Pele negra"), "Pele negra", "Dark skin");
		TrIngles(t, "T11. **O VERDE CLARO DO NAMEKUSEIJIN TEM INGLES**", "um tom do Namekuseijin", namek.Contains("Verde claro"), "Verde claro",
				 "Light green");
		TrIngles(t, "T12. **O VERDE DO NAMEKUSEIJIN TEM INGLES**", "um tom do Namekuseijin", namek.Contains("Verde"), "Verde", "Green");
		TrIngles(t, "T13. **O VERDE ESCURO DO NAMEKUSEIJIN TEM INGLES**", "um tom do Namekuseijin", namek.Contains("Verde escuro"),
				 "Verde escuro", "Dark green");
		string[] proc = Jandirus.Core.Races.RacaProcedural.Tons;
		TrIngles(t, "T14. **O TOM MUITO CLARO DA RACA DE PLANETA TEM INGLES**", "um tom de `RacaProcedural.Tons`", proc.Contains("Muito claro"),
				 "Muito claro", "Very light");
		TrIngles(t, "T15. **O TOM CLARO DA RACA DE PLANETA TEM INGLES**", "um tom de `RacaProcedural.Tons`", proc.Contains("Claro"), "Claro",
				 "Light");
		TrIngles(t, "T16. **O TOM MEDIO DA RACA DE PLANETA TEM INGLES**", "um tom de `RacaProcedural.Tons`", proc.Contains("Medio"), "Medio",
				 "Medium");
		TrIngles(t, "T17. **O TOM ESCURO DA RACA DE PLANETA TEM INGLES**", "um tom de `RacaProcedural.Tons`", proc.Contains("Escuro"), "Escuro",
				 "Dark");
		TrIngles(t, "T18. **O TOM MUITO ESCURO DA RACA DE PLANETA TEM INGLES**", "um tom de `RacaProcedural.Tons`",
				 proc.Contains("Muito escuro"), "Muito escuro", "Very dark");
	}

	// =====================================================================
	// a Prova do Cargo
	// =====================================================================
	private void TrProvaDoCargo(Tradutor t)
	{
		GD.Print("[traducao] -- a Prova do Cargo (o servidor, `ProvaDoCargo` do Core e o teto de lotacao) --");
		const string Prova = "GameServer.ProvaDoCargo.cs";
		RankDef r = Cargos.Get("kaioshin") ?? throw new InvalidOperationException("o cargo 'kaioshin' sumiu do `Cargos`");
		string nome = r.Nome, nomeEn = t.Traduzir(r.Nome);

		TrIngles(t, "T19. **QUEM JA ESTA NUMA PROVA LE INGLES**", "a recusa de quem pede outra prova",
				 TrTem(Prova, "Avisar(pl, \"você já está no meio de uma prova.\")"), "você já está no meio de uma prova.",
				 "you're already in the middle of a trial.");
		long agora = NowMs(), minutos = ProvaDoCargo.MinutosAte(agora + 12 * 60_000, agora);
		TrIngles(t, "T20. **A VERGONHA DA PROVA TEM INGLES**", "a recusa de quem perdeu ha pouco",
				 TrTem(Prova, "o espírito do cargo ainda zomba da sua última derrota ({ProvaDoCargo.MinutosAte(ate, agora)} min)."),
				 $"o espírito do cargo ainda zomba da sua última derrota ({minutos} min).",
				 $"the rank's spirit still mocks your last defeat ({minutos} min).");
		TrIngles(t, "T21. **A TRAVA DA PROVA TEM INGLES**", "a recusa de quem chega com o espirito de pe",
				 TrTem(Prova, "Avisar(pl, \"outra alma já enfrenta o espírito deste cargo AGORA.\")"),
				 "outra alma já enfrenta o espírito deste cargo AGORA.", "another soul is facing this rank's spirit RIGHT NOW.");

		// o motivo de lotacao vem do `CabeMaisUmCorpo` de producao, com os tetos apertados (0 no planeta; depois 0 no servidor)
		var terra = ZoneKey.Premade("Earth");
		CabeMaisUmCorpo(terra, 0, int.MaxValue, out string lotado);
		CabeMaisUmCorpo(terra, int.MaxValue, 0, out string noTeto);
		bool fora = TrTem(Prova, "Avisar(pl, $\"o espírito do cargo não tem onde se erguer aqui ({porque}).\");");
		string semLugar = $"o espírito do cargo não tem onde se erguer aqui ({lotado}).";
		string semLugarEn = t.Traduzir(semLugar), dentroEn = t.Traduzir(lotado);
		AfirmarTr("T22. **O ESPIRITO SEM LUGAR TEM INGLES**: a recusa por lotacao, com o motivo de producao dentro",
				  fora && semLugarEn == $"the rank's spirit has nowhere to rise here ({dentroEn}).",
				  fora ? $"'{semLugar}' -> '{semLugarEn}'" : "a producao nao escreve mais a recusa");
		var ml = System.Text.RegularExpressions.Regex.Match(lotado,
			@"^'(.+)' esta no teto de lotacao \((\d+) corpos sem dono; (\d+) no mundo \+ (\d+) na fila\)$");
		TrIngles(t, "T23. **O TETO DE LOTACAO DO PLANETA TEM INGLES**", "o motivo do `CabeMaisUmCorpo` com o planeta cheio", ml.Success,
				 lotado, $"'{t.Traduzir(ml.Groups[1].Value)}' is at its population cap ({ml.Groups[2].Value} ownerless bodies; "
						 + $"{ml.Groups[3].Value} in the world + {ml.Groups[4].Value} queued)");
		var ms = System.Text.RegularExpressions.Regex.Match(noTeto, @"^teto do servidor atingido \((\d+) corpos sem dono; (\d+) contados\)$");
		TrIngles(t, "T24. **O TETO DO SERVIDOR TEM INGLES**", "o motivo do `CabeMaisUmCorpo` com o servidor cheio", ms.Success, noTeto,
				 $"server cap reached ({ms.Groups[1].Value} ownerless bodies; {ms.Groups[2].Value} counted)");

		TrIngles(t, "T25. **O ESPIRITO QUE SE ERGUE TEM INGLES**", "o aviso de quem esta perto quando a prova comeca",
				 TrTem(Prova, "O ESPÍRITO DE {r.Nome.ToUpperInvariant()} se materializa diante de {pl.Name}! ", "Prove que merece o manto."),
				 $"O ESPÍRITO DE {nome.ToUpperInvariant()} se materializa diante de Goku! \"Prove que merece o manto.\"",
				 $"THE SPIRIT OF {t.Traduzir(nome.ToUpperInvariant())} materializes before Goku! \"Prove you deserve the mantle.\"");
		TrIngles(t, "T26. **O ESPIRITO QUE CAI TEM INGLES**", "a vitoria de quem derruba o espirito",
				 TrTem(Prova, "Avisar(quem, $\"o Espírito de {nome} cai.\");"), $"o Espírito de {nome} cai.", $"the Spirit of {nomeEn} falls.");

		// a aba Cargos com uma prova em curso: a de producao (`ProvaQueOcupa`) sobre uma prova forjada, devolvida no `finally`
		var quem = new ServerPlayer { Id = IdDoCorpoDaTraducao, Name = "Goku" };
		var outro = new ServerPlayer { Id = IdDoCorpoDaTraducao + 1, Name = "Kiwi" };
		bool havia = _provasDoCargo.TryGetValue(r.Chave, out ProvaEmCurso? antes);
		_provasDoCargo[r.Chave] = new ProvaEmCurso
		{
			Cargo = r.Chave, Desafiante = quem.Id, Assinatura = "", Espirito = -1, AcabaEm = 0, ExpressoDoEspirito = 0,
		};
		string? doDesafiante, doOutro;
		try
		{
			doDesafiante = ProvaQueOcupa(r, quem);
			doOutro = ProvaQueOcupa(r, outro);
		}
		finally
		{
			if (havia && antes != null) _provasDoCargo[r.Chave] = antes; else _provasDoCargo.Remove(r.Chave);
		}
		TrIngles(t, "T27. **A ABA CARGOS DE QUEM ESTA NA PROVA TEM INGLES**", "o `ProvaQueOcupa` pra quem enfrenta o espirito",
				 doDesafiante == "você está na prova deste cargo agora", "você está na prova deste cargo agora",
				 "you're in this rank's trial right now");
		TrIngles(t, "T28. **A ABA CARGOS DE QUEM VE A PROVA DE OUTRO TEM INGLES**", "o `ProvaQueOcupa` pra quem olha de fora",
				 doOutro == "outra alma enfrenta o Espírito deste cargo agora", "outra alma enfrenta o Espírito deste cargo agora",
				 "another soul is facing this rank's Spirit right now");

		TrIngles(t, "T29. **O NOME DO ESPIRITO TEM INGLES**", "o `ProvaDoCargo.NomeDoEspirito`", true, ProvaDoCargo.NomeDoEspirito,
				 "Rank Spirit");
		TrIngles(t, "T30. **O AVISO DO BOTAO REIVINDICAR TEM INGLES**", "o `ProvaDoCargo.FraseDoBotao`", true, ProvaDoCargo.FraseDoBotao,
				 "the trial summons the Rank Spirit, ~15% above your expressed power: take it down within 5 min and the rank is yours. "
				 + "Fall, flee or let the time run out and you wait 30 min.");
		TrIngles(t, "T31. **A PROVA DO INTRUSO TEM INGLES**", "o `FraseDoFim(Intruso)`", true,
				 ProvaDoCargo.FraseDoFim(ProvaDoCargo.FimDaProva.Intruso, nome),
				 $"someone else took down the Spirit of {nomeEn} for you -- the trial doesn't count. You can try again whenever you want.");
		TrIngles(t, "T32. **O ESPIRITO QUE SE DISSIPA TEM INGLES**", "o `FraseDoFim(Sumiu)`", true,
				 ProvaDoCargo.FraseDoFim(ProvaDoCargo.FimDaProva.Sumiu, nome),
				 $"the Spirit of {nomeEn} faded away -- the trial doesn't count. You can try again whenever you want.");
		long vergonha = ProvaDoCargo.MsDaVergonha / 60_000;
		TrIngles(t, "T33. **A DERROTA NA PROVA TEM INGLES**", "o `FraseDoFim(Caiu)`", true,
				 ProvaDoCargo.FraseDoFim(ProvaDoCargo.FimDaProva.Caiu, nome),
				 $"{t.Traduzir("você caiu")}: the spirit dissolves into laughter... you were NOT worthy of the rank of {nomeEn}. "
				 + $"(again in {vergonha} min)");

		// os motivos: o que vem antes do ": o espirito" na frase de producao
		(string rotulo, ProvaDoCargo.FimDaProva fim, string pt, string en)[] motivos =
		[
			("T34. **O MOTIVO MORREU TEM INGLES**", ProvaDoCargo.FimDaProva.Morreu, "você morreu", "you died"),
			("T35. **O MOTIVO SAIU DO LUGAR TEM INGLES**", ProvaDoCargo.FimDaProva.SaiuDoLugar, "você saiu do lugar da prova",
			 "you left the trial grounds"),
			("T36. **O MOTIVO FUGIU TEM INGLES**", ProvaDoCargo.FimDaProva.Fugiu, "você fugiu da prova", "you fled the trial"),
			("T37. **O MOTIVO DO TEMPO TEM INGLES**", ProvaDoCargo.FimDaProva.Tempo, "o tempo da prova acabou", "the trial's time ran out"),
			("T38. **O MOTIVO SAIU DO JOGO TEM INGLES**", ProvaDoCargo.FimDaProva.SaiuDoJogo, "você saiu do jogo", "you left the game"),
		];
		foreach ((string rotulo, ProvaDoCargo.FimDaProva fim, string pt, string en) in motivos)
		{
			string frase = ProvaDoCargo.FraseDoFim(fim, nome);
			int corte = frase.IndexOf(": o espírito", StringComparison.Ordinal);
			TrIngles(t, rotulo, $"o motivo do `FraseDoFim({fim})`", corte > 0 && frase[..corte] == pt, pt, en);
		}
	}

	// =====================================================================
	// as outras frases inteiras
	// =====================================================================
	private void TrOutrasFrases(Tradutor t)
	{
		GD.Print("[traducao] -- as outras frases inteiras (absorcao Namek, SSJ4, cargo, Mafuba, saga, gosma, admin, fichas de skill) --");
		const string Namek = "GameServer.Namekuseijin.cs";
		string cresceu = $"BP {1_000d:N0} -> {1_500d:N0}";
		TrIngles(t, "T39. **A ABSORCAO NAMEK QUE SOLTA O POTENCIAL TEM INGLES**", "o Namekuseijin que absorve um NPC com potencial guardado",
				 TrTem(Namek, "voce absorveu {nomeDele}, e a fusao soltou parte do potencial que voce guardava ({cresceu}). Fundir com os seus ",
					   "+ \"e outra coisa.\""),
				 $"voce absorveu Kiwi, e a fusao soltou parte do potencial que voce guardava ({cresceu}). Fundir com os seus e outra coisa.",
				 $"you absorbed Kiwi, and the fusion released part of the potential you had stored ({t.Traduzir(cresceu)}). "
				 + "Fusing with your own kind is something else.");
		TrIngles(t, "T40. **A ABSORCAO NAMEK SEM POTENCIAL TEM INGLES**", "o Namekuseijin que absorve um NPC sem potencial guardado",
				 TrTem(Namek, "voce absorveu {nomeDele}, mas nao havia potencial guardado pra soltar -- ele se acumula treinando, meditando e lutando."),
				 "voce absorveu Kiwi, mas nao havia potencial guardado pra soltar -- ele se acumula treinando, meditando e lutando.",
				 "you absorbed Kiwi, but there was no stored potential to release -- it builds up by training, meditating and fighting.");
		string porta = $"{5_000_000_000d:N0}";
		TrIngles(t, "T41. **A PORTA DO SSJ4 NA SAIDA DO MACACO TEM INGLES**", "o macaco que volta sem o BP do SSJ4",
				 TrTem("GameServer.Oozaru.cs", "voce volta ao normal: o Super Saiyajin 4 pede {pl.Forma.PortaDeBp(ssj4):N0} de BP base."),
				 $"voce volta ao normal: o Super Saiyajin 4 pede {porta} de BP base.", $"you return to normal: Super Saiyan 4 needs {porta} base BP.");
		string cargo = Cargos.Get("kaioshin")?.Nome ?? "Kaioshin";
		TrIngles(t, "T42. **O CARGO QUE NAO SE REPETE NA CONTA TEM INGLES**", "a recusa do segundo cargo igual na mesma conta",
				 TrTem("GameServer.Ranks.cs", "outro personagem da sua conta ja e {r.Nome} -- um cargo nao se repete na mesma conta."),
				 $"outro personagem da sua conta ja e {cargo} -- um cargo nao se repete na mesma conta.",
				 $"another character on your account is already {t.Traduzir(cargo)} -- a rank can't be held twice on the same account.");
		TrIngles(t, "T43. **O TRONO DO PERSONAGEM APAGADO TEM INGLES**", "o motivo da destituicao de quem saiu do mundo",
				 TrTem("GameServer.Ranks.cs", "\"o personagem que o carregava saiu do mundo\""), "o personagem que o carregava saiu do mundo",
				 "the character who held it left the world");
		TrIngles(t, "T44. **A FITA DO MAFUBA NO NPC DE SAGA TEM INGLES**", "o Mafuba que nao leva o NPC de saga",
				 TrTem("GameServer.Selo.cs", "a fita do Mafuba se desfaz em {alvo.Name}: ele não sai do planeta da saga."),
				 "a fita do Mafuba se desfaz em Kiwi: ele não sai do planeta da saga.",
				 "the Mafuba ribbon comes undone on Kiwi: they can't leave the saga's planet.");
		TrIngles(t, "T45. **O NPC DE SAGA QUE NAO SAI DO PLANETA TEM INGLES**", "a recusa de levar o NPC de saga",
				 TrTem("GameServer.Validacoes.cs", "return $\"{pl.Name} não sai do planeta da saga.\";"), "Kiwi não sai do planeta da saga.",
				 "Kiwi can't leave the saga's planet.");
		bool agoraNao = TrTem("GameServer.SonoDoMajin.cs", "agora não: você está {CorpoOcupado.Nome(o)}.");
		TrIngles(t, "T46. **A GOSMA DO MAJIN TEM INGLES**", "o `CorpoOcupado.Nome(Gosma)`",
				 agoraNao && CorpoOcupado.Nome(Ocupacao.Gosma) == "a gosma de um Majin", "a gosma de um Majin", "a Majin's goo");
		TrIngles(t, "T47. **O ENGOLIDO PELA GOSMA TEM INGLES**", "o `CorpoOcupado.Nome(NaGosma)`",
				 agoraNao && CorpoOcupado.Nome(Ocupacao.NaGosma) == "engolido por uma gosma, a caminho do Majin",
				 "engolido por uma gosma, a caminho do Majin", "swallowed by goo, on the way to the Majin");
		bool admin = TrTem("GameServer.Admin.cs", "Avisar(adm, $\"{s.Nome} {(dar ? \"dada a\" : \"tirada de\")} {p.Name}.\");");
		TrIngles(t, "T48. **A SKILL TIRADA PELO ADMIN TEM INGLES**", "o admin que tira uma skill", admin, "Kaioken tirada de Goku.",
				 $"{t.Traduzir("Kaioken")} removed from Goku.");
		TrIngles(t, "T49. **A SKILL DADA PELO ADMIN TEM INGLES**", "o admin que da uma skill", admin, "Kaioken dada a Goku.",
				 $"{t.Traduzir("Kaioken")} given to Goku.");
		const string Aprendiz = "O recorte do saber divino que um Kaioshin confia a um discipulo.";
		TrIngles(t, "T50. **A FICHA DO APRENDIZ DE KAIOSHIN TEM INGLES**", "a `desc` de `/datum/skill/tree/Rank/KaioshinApprentice`",
				 _skills?.Get("/datum/skill/tree/Rank/KaioshinApprentice")?.Desc == Aprendiz, Aprendiz,
				 "The slice of divine knowledge a Kaioshin entrusts to a disciple.");
		const string Formas = "O Super Saiyajin base agora e dominado automaticamente. Aqui voce desbloqueia as formas superiores (SSJ2, SSJ3 e "
							  + "suas maestrias).";
		TrIngles(t, "T51. **A FICHA DAS FORMAS SUPER SAIYAJIN TEM INGLES**", "a `desc` de `/datum/skill/tree/SuperSaiyanMastery`",
				 _skills?.Get("/datum/skill/tree/SuperSaiyanMastery")?.Desc == Formas, Formas,
				 "Base Super Saiyan is now mastered automatically. Here you unlock the higher forms (SSJ2, SSJ3 and their masteries).");
	}

	// =====================================================================
	// as frases montadas: a funcao de producao com valores fixos
	// =====================================================================
	// (2026-12-14, o pedido 377) Cada frase sai da funcao que monta o painel.
	private void TrQuests(Tradutor t)
	{
		void Ver(string rotulo, string pt, string antigo, string en) => TrMontada(t, rotulo, "painel", pt, antigo, en);
		Ver("T377a. servico", QuestsNaTela.SeloDe(1), "SERVIÇO DO OUTRO MUNDO", "OTHER WORLD JOB");
		Ver("T377b. alem", QuestsNaTela.SeloDe(2), "OUTRO MUNDO", "OTHER WORLD");
		Ver("T377c. cargo", QuestsNaTela.SeloDe(3), "DEVER DO CARGO", "RANK DUTY");
		Ver("T377d. deus", QuestsNaTela.SeloDe(4), "DEUS DA DESTRUIÇÃO", "GOD OF DESTRUCTION");
		Ver("T377e. patrulha", QuestsNaTela.SeloDe(5), "PATRULHA GALÁCTICA", "GALACTIC PATROL");
		Ver("T377f. inferno", QuestsNaTela.SeloDe(6), "VILÃO DO INFERNO", "HELL VILLAIN");
		Ver("T377g. torneio", QuestsNaTela.SeloDe(7), "TORNEIO DO OUTRO MUNDO", "OTHER WORLD TOURNAMENT");
		Ver("T377h. palacio", QuestsNaTela.TextoDoLugar(LugarDoServico.PalacioDaPrincesa),
			"estar no palácio da Princesa Serpente", "be inside Princess Snake's palace");
		Ver("T377i. planeta", QuestsNaTela.TextoDoLugar(LugarDoServico.PlanetaDoKaioh), "estar no planeta do Sr. Kaioh", "be on King Kai's planet");
		Ver("T377j. prazo", QuestsNaTela.RodapeDePrazo(15), "prazo: 15 min", "deadline: 15 min");
		Ver("T377k. prazo e falhas", QuestsNaTela.RodapeDeDever("20 min", 1, 3), "prazo: 20 min | falhas: 1/3", "deadline: 20 min | failures: 1/3");
		var f = new FichaDeMissao { Tarefa = TipoDeTarefa.Servico, Progresso = 3, Meta = 15 };
		Ver("T377l. pontos", QuestsNaTela.TarefaDoDever(f, false).Texto, "ensinar quem treina: 3/15 pontos", "teach those who train: 3/15 points");
		Ver("T377m. corrida", QuestsNaTela.TarefaDaSnakeWay, "correr a pé até a cabeça da serpente", "run on foot to the serpent's head");
		Ver("T377n. voo", QuestsNaTela.RodapeDaSnakeWay, "voar antes do fim cancela a corrida", "flying before the end cancels the run");
		Ver("T377o. foragido", QuestsNaTela.TituloForagido, "Foragido", "Fugitive");
		Ver("T377p. procurado", QuestsNaTela.TituloProcurado, "Procurado", "Wanted");
		var patrulha = QuestsNaTela.TarefasDaPatrulha("Terra", false, "", false);
		Ver("T377q. caminho", patrulha[0].Texto, "seguir para Terra", "go to Earth");
		Ver("T377r. cacada", patrulha[1].Texto, "derrotar o foragido", "defeat the fugitive");
		Ver("T377s. entrega", QuestsNaTela.TarefasDaPatrulha("Terra", false, "Alex", true)[1].Texto,
			"derrotar Alex e entregá-lo à Patrulha", "defeat Alex and hand them over to the Patrol");
		var inferno = QuestsNaTela.TarefasDoInferno("Vilão", false);
		Ver("T377t. ida", inferno[0].Texto, "ir ao Inferno", "go to Hell");
		Ver("T377u. nome do vilao", inferno[1].Texto, "derrotar o alvo Vilão", "defeat Villain");
		Ver("T377. destino composto", QuestsNaTela.TarefasDaPatrulha("Zeta Prime", false, "", false)[0].Texto,
			"seguir para Zeta Prime", "go to Zeta Prime");
		Ver("T377. nome composto", QuestsNaTela.TarefasDoInferno("Pui Pui", false)[1].Texto,
			"derrotar o alvo Pui Pui", "defeat Pui Pui");
		var torneio = QuestsNaTela.TarefasDoTorneio("");
		Ver("T377v. inscricao", torneio[0].Texto, "inscrever-se no torneio", "sign up for the tournament");
		Ver("T377w. espera", torneio[1].Texto, "esperar a sua luta", "wait for your fight");
		Ver("T377x. vitoria", torneio[2].Texto, "vencer o torneio", "win the tournament");
		Ver("T377y. luta", QuestsNaTela.TarefasDoTorneio("Alex")[1].Texto, "vencer a luta contra Alex", "win the fight against Alex");
		Ver("T377z. alvo", QuestsNaTela.TarefaDoDeus("Alex", ""), "eliminar Alex", "eliminate Alex");

		// O detector de sobras reprova o acento de um nome proprio. Aqui vale a igualdade da frase inteira, inclusive o nome.
		string alvo = t.Traduzir(QuestsNaTela.TarefaDoDeus("Vilão", ""));
		AfirmarTr("T377.18. nome cru do alvo", alvo == "eliminate Vilão", alvo);
		string rival = t.Traduzir(QuestsNaTela.TarefasDoTorneio("Vilão")[1].Texto);
		AfirmarTr("T377. jogador da chave", rival == "win the fight against Vilão", rival);
		string procurado = t.Traduzir(QuestsNaTela.TarefasDaPatrulha("Terra", false, "Vilão", true)[1].Texto);
		AfirmarTr("T377. jogador procurado", procurado == "defeat Vilão and hand them over to the Patrol", procurado);
	}

	private void TrFrasesMontadas(Tradutor t)
	{
		GD.Print("[traducao] -- as frases montadas (vilao do Inferno, view session, Who, dono, scanner, Outro Mundo, torneio) --");
		TrVilaoDoInferno(t);
		TrSessaoEQuem(t);
		TrDonoEScanner(t);
		TrOutroMundo(t);
		TrTorneio(t);
		TrFaseNosAvisos(t);
		TrListaDoAdmin(t);
		TrAquecido(t);   // (2026-12-10, o pedido 364)
		TrPesoNoMultiplicador(t);   // (2026-12-11, o pedido 361)
	}

	private void TrVilaoDoInferno(Tradutor t)
	{
		const string Arquivo = "GameServer.ViloesDoInferno.cs";
		int karma = Jandirus.Core.Social.Karma.PorDerrotarChefe;
		string rumo = RumoDe(new Vec2(0, 0), new Vec2(10 * ZoneCollision.TileSize, 0));
		(string rotulo, string nome, bool ela, bool retomado, string onde)[] casos =
		[
			("T52. **O VILAO DO INFERNO QUE ESCAPA SAI INTEIRO EM INGLES**", "Freeza", false, false, "no Inferno"),
			("T53. **A VILA DO INFERNO QUE ESCAPA SAI INTEIRA EM INGLES**", "Zangya", true, false, rumo),
			("T54. **O VILAO DO INFERNO RETOMADO SAI INTEIRO EM INGLES**", "Freeza", false, true, rumo),
			("T55. **A VILA DO INFERNO RETOMADA SAI INTEIRA EM INGLES**", "Zangya", true, true, "no Inferno"),
		];
		foreach ((string rotulo, string nome, bool ela, bool retomado, string onde) in casos)
		{
			string grande = nome.ToUpperInvariant(), grandeEn = t.Traduzir(grande);
			string pt = AvisoDoVilaoDoInferno(FraseDoVilaoDoInferno(nome, retomado), ela, onde, 5_000, karma, 15);
			// o portugues de antes do pedido 303, escrito aqui a mao (a montagem velha do `ViloesDoInferno`)
			string grito = retomado ? $"{grande} CONTINUA NO INFERNO -- a ameaça não passou." : $"{grande} ESCAPOU DAS PROFUNDEZAS DO INFERNO!";
			string velho = $"{grito} {(ela ? "Ela" : "Ele")} está {onde}, à procura de briga. Quem {(ela ? "a" : "o")} derrotar ganha "
						   + $"{5_000d:N0} zeni e karma (+{karma}). Em {15d:0} minutos {(ela ? "ela" : "ele")} afunda de volta.";
			string gritoEn = retomado ? $"{grandeEn} IS STILL IN HELL -- the threat isn't over." : $"{grandeEn} HAS ESCAPED FROM THE DEPTHS OF HELL!";
			string en = $"{gritoEn} {(ela ? "She" : "He")} is {t.Traduzir(onde)}, looking for a fight. Whoever beats {(ela ? "her" : "him")} wins "
						+ $"{5_000d:N0} zeni and karma (+{karma}). In {15d:0} min, {(ela ? "she" : "he")} sinks back into the depths.";
			TrMontada(t, rotulo, $"`AvisoDoVilaoDoInferno` ({(ela ? "ela" : "ele")}, {(retomado ? "retomado" : "escapou")}, '{onde}')", pt, velho, en);
		}
		TrChamada("T56. **O GRITO DO VILAO DO INFERNO PASSA PELA FUNCAO NOVA**", "a cena de chegada usa `FraseDoVilaoDoInferno`", Arquivo,
				  "string frase = FraseDoVilaoDoInferno(npc.Name, retomado != null);");
		TrChamada("T57. **O AVISO DO VILAO DO INFERNO PASSA PELA FUNCAO NOVA**", "quem esta no Outro Mundo le o `AvisoDoVilaoDoInferno`", Arquivo,
				  "Avisar(p, AvisoDoVilaoDoInferno(frase, ela, onde2, npc.Ficha.Zeni, Jandirus.Core.Social.Karma.PorDerrotarChefe,",
				  "Math.Max(1, Math.Round((_vilaoDoInferno.Ate - agora) / 60_000.0))));");
	}

	private void TrSessaoEQuem(Tradutor t)
	{
		const string Arquivo = "GameServer.Verbos.cs";
		bool semMedia = SessaoSemMediaDeTeste;
		SessaoSemMediaDeTeste = false;
		try
		{
			string pt = FraseDaSessaoComScouter(250, 500, 750, 100);
			string velho = $"nesta sessao voce ganhou {250d:N0} de poder base ({500d:N0} -> {750d:N0})"
						   + MediaDaSessao(250d / 100, "", " em", 100) + ".";
			TrMontada(t, "T60. **O VIEW SESSION COM SCOUTER SAI INTEIRO EM INGLES**", "`FraseDaSessaoComScouter(250, 500, 750, 100 s)`", pt, velho,
					  $"this session you gained {250d:N0} base power ({500d:N0} -> {750d:N0}) in {t.Traduzir(TempoDaSessao(100))}: on average "
					  + $"{t.Traduzir(NumeroDaMedia(250d / 100))} per second.");
			double pct = 250d / 500 * 100;
			pt = FraseDaSessaoSemScouter(250, 500, 45);
			velho = $"voce esta cerca de {pct:0.#}% mais forte do que quando comecou" + MediaDaSessao(pct / 45, "%", ", ha", 45) + ".";
			TrMontada(t, "T61. **O VIEW SESSION SEM SCOUTER SAI INTEIRO EM INGLES**", "`FraseDaSessaoSemScouter(250, 500, 45 s)`", pt, velho,
					  $"you're about {pct:0.#}% stronger than when you started, {t.Traduzir(TempoDaSessao(45))} ago: on average "
					  + $"{t.Traduzir(NumeroDaMedia(pct / 45))}% per second.");
		}
		finally { SessaoSemMediaDeTeste = semMedia; }
		TrChamada("T62. **O VIEW SESSION COM SCOUTER PASSA PELA FUNCAO NOVA**", "o verb usa `FraseDaSessaoComScouter`", Arquivo,
				  "Avisar(pl, FraseDaSessaoComScouter(ganho, pl.BpDaSessao, pl.Ficha.BP, segundos));");
		TrChamada("T63. **O VIEW SESSION SEM SCOUTER PASSA PELA FUNCAO NOVA**", "o verb usa `FraseDaSessaoSemScouter`", Arquivo,
				  "Avisar(pl, FraseDaSessaoSemScouter(ganho, pl.BpDaSessao, segundos));");

		// o Who: o portugues MUDOU ("em" -> "esta em"), e a regua le o novo
		// (2026-12-07, a revisao do pedido 303) a raca em portugues ("Namekuseijin"): o pedaco `{1}` do molde passa pelo tradutor. (O nome
		// bonito de producao, `NomeDaRaca.Bonito`, ja sai em ingles pra toda raca -- este valor e da bancada, pra o pedaco ter o que mudar.)
		TrMontada(t, "T64. **A LINHA DO WHO SAI EM INGLES**", "`LinhaDoQuem(Goku, Namekuseijin, Earth)`",
				  LinhaDoQuem("Goku", "Namekuseijin", "Earth"), "  Goku (Namekuseijin) está em Earth", "  Goku (Namekian) -- Earth");
		// o nome com ACENTO no buraco cru (`{0!}`): sai como veio, e a frase inteira sai do molde (sem o "parece portugues": o acento e
		// do nome, e e por ele que a regua de cima nao serve aqui)
		string joao = LinhaDoQuem("João", "Namekuseijin", "Earth"), joaoEn = t.Traduzir(joao);
		AfirmarTr("T101. **O NOME COM ACENTO PASSA CRU PELA LINHA DO WHO**: `LinhaDoQuem(João, Namekuseijin, Earth)`",
				  joao == "  João (Namekuseijin) está em Earth" && joaoEn == "  João (Namekian) -- Earth", $"'{joao}' -> '{joaoEn}'");
		TrChamada("T65. **O WHO PASSA PELA LINHA NOVA**", "o verb Who usa `LinhaDoQuem`", Arquivo,
				  "Avisar(pl, LinhaDoQuem(o.Name, Jandirus.Core.Races.NomeDaRaca.Bonito(o.Race), o.Zone.Name));");
	}

	private void TrDonoEScanner(Tradutor t)
	{
		// a recusa de quem nao e o dono: o portugues MUDOU (ganhou o " -- so o dono mexe"), e a regua le o novo
		TrMontada(t, "T66. **A RECUSA DE QUEM NAO E O DONO SAI EM INGLES**", "`FraseDoDonoAlheio(Personal Spacepod, Goku)`",
				  FraseDoDonoAlheio("Personal Spacepod", "Goku"), "Personal Spacepod é de Goku -- só o dono mexe.",
				  $"{t.Traduzir("Personal Spacepod")} belongs to Goku -- only the owner can touch it.");
		const string Recusa = "{ Avisar(pl, FraseDoDonoAlheio(NomeDaNave(n), n.DonoNome)); return; }   // (2026-12-06, o pedido 303) a recusa do ";
		TrChamada("T67. **O RECOLHER DA NAVE ALHEIA PASSA PELA RECUSA NOVA**", "o recolher da nave usa `FraseDoDonoAlheio`", "GameServer.Nave.cs",
				  Recusa + "recolher");
		TrChamada("T68. **O RECONDICIONAR DA NAVE ALHEIA PASSA PELA RECUSA NOVA**", "o recondicionar do foguete usa `FraseDoDonoAlheio`",
				  "GameServer.Nave.cs", Recusa + "recondicionar");
		TrChamada("T69. **O MELHORAR DA NAVE ALHEIA PASSA PELA RECUSA NOVA**", "o melhorar da nave usa `FraseDoDonoAlheio`", "GameServer.Nave.cs",
				  Recusa + "melhorar");
		TrChamada("T70. **O TANQUE DA NAVE ALHEIA PASSA PELA RECUSA NOVA**", "o tanque usa `FraseDoDonoAlheio`", "GameServer.Combustivel.cs",
				  "if (!MexeNaNaveComoDono(n, pl, semDonoEDeTodos: true)) { Avisar(pl, FraseDoDonoAlheio(NomeDaNave(n), n.DonoNome)); return; }");
		TrChamada("T71. **O RECOLHER DA OBRA ALHEIA PASSA PELA RECUSA NOVA**", "o recolher da obra usa `FraseDoDonoAlheio`", "GameServer.Tech.cs",
				  "{ Avisar(pl, FraseDoDonoAlheio(NomeDaObra(o), o.DonoNome)); return; }");

		// o scanner medico: o portugues MUDOU (ganhou o " de vida"), e a regua le o novo
		string braco = Jandirus.Core.Combat.Body.Novo().Partes.Find(p => p.Nome.StartsWith("Braco", StringComparison.Ordinal))?.Nome ?? "";
		TrMontada(t, "T72. **O MEMBRO NO SCANNER MEDICO SAI EM INGLES**", $"`LinhaDoMembroNoScanner({braco}, 80, 100)`",
				  LinhaDoMembroNoScanner(braco, 80, 100), $"  {braco}: {80d:0} de {100d:0} de vida",
				  $"  {t.Traduzir(braco)}: {80d:0} of {100d:0} health");
		TrChamada("T73. **O SCANNER MEDICO PASSA PELA LINHA NOVA**", "o scanner usa `LinhaDoMembroNoScanner`", "GameServer.TechDeBolso.cs",
				  "Avisar(pl, parte.Decepado ? $\"  {parte.Nome}: FALTANDO\" : LinhaDoMembroNoScanner(parte.Nome, parte.Vida, parte.VidaMax));");
	}

	private void TrOutroMundo(Tradutor t)
	{
		string cha = ServicosDoAlem.Andamento(new FichaDoAlem { Atual = "cha_princesa", Progresso = 30 });
		TrMontada(t, "T74. **O SERVICO DE MEDITAR DO OUTRO MUNDO SAI EM INGLES**", "`ServicosDoAlem.Andamento` do cha da Princesa (30 s)", cha,
				  "0:30 de 3:00 meditando", "0:30 of 3:00 meditating");
		string treino = ServicosDoAlem.Andamento(new FichaDoAlem { Atual = "treino_kaioh", Progresso = 80 });
		TrMontada(t, "T75. **O SERVICO DE TREINAR DO OUTRO MUNDO SAI EM INGLES**", "`ServicosDoAlem.Andamento` do treino do Sr. Kaioh (80 s)",
				  treino, "1:20 de 5:00 treinando", "1:20 of 5:00 training");
	}

	private void TrTorneio(Tradutor t)
	{
		// os prazos: o portugues MUDOU ("s" -> "seg", "h" -> "horas"), e a regua le o novo
		string seg = Daqui(NowMs() + 45_000);
		var mSeg = System.Text.RegularExpressions.Regex.Match(seg, @"^em (\d+) seg$");
		TrMontada(t, "T76. **OS SEGUNDOS DA AGENDA DO TORNEIO SAEM EM INGLES**", "`Daqui` a 45 s", seg, $"em {mSeg.Groups[1].Value} seg",
				  $"in {mSeg.Groups[1].Value} s");
		string horas = Daqui(NowMs() + 3 * 3_600_000 + 30_000);
		var mHoras = System.Text.RegularExpressions.Regex.Match(horas, @"^em (\S+) horas$");
		TrMontada(t, "T77. **AS HORAS DA AGENDA DO TORNEIO SAEM EM INGLES**", "`Daqui` a 3 h", horas, $"em {mHoras.Groups[1].Value} horas",
				  $"in {mHoras.Groups[1].Value} h");

		// (2026-12-07, a revisao do pedido 303) O ESPERADO E O LITERAL, nas duas linguas: os prazos sao escolhidos longe de toda virada de
		// arredondamento (20 min + 1 s, 36 h + 1 s, 12 min + 10 s), e o numero quebrado sai pela mesma formatacao da producao ("0.0").
		long terraAntes = _agenda.ProximoDaTerraMs, alemAntes = _agenda.ProximoDoAlemMs;
		TorneioVivo? torneioAntes = _torneio;
		bool diasReais = AgendaEmDiasReaisDeTeste;
		var adm = new ServerPlayer { Id = IdDoCorpoDaTraducao + 2, Name = "Goku" };
		try
		{
			AgendaEmDiasReaisDeTeste = false;
			_torneio = null;
			_agenda.ProximoDaTerraMs = NowMs() + 20 * 60_000 + 1_000;
			_agenda.ProximoDoAlemMs = NowMs() + 36 * 3_600_000L + 1_000;
			TrMontada(t, "T58. **A SITUACAO DO TORNEIO COM OS DOIS MARCADOS SAI INTEIRA EM INGLES**", "`SituacaoDoTorneio` (20 min; 36 h)",
					  SituacaoDoTorneio(), $"nenhum torneio agora. Terra em {20d:0.0} h do jogo (~20 min reais); Outro Mundo em {90d:0.0} dia(s) "
					  + "do jogo (~36 h reais).", $"no tournament right now. Earth in {20d:0.0} in-game hours (~20 min real time); Other World in "
					  + $"{90d:0.0} in-game days (~36 h real time).");
			_agenda.ProximoDoAlemMs = 0;
			TrMontada(t, "T59. **A SITUACAO DO TORNEIO SO COM A TERRA SAI INTEIRA EM INGLES**", "`SituacaoDoTorneio` (20 min; sem Outro Mundo)",
					  SituacaoDoTorneio(), $"nenhum torneio agora. Terra em {20d:0.0} h do jogo (~20 min reais).",
					  $"no tournament right now. Earth in {20d:0.0} in-game hours (~20 min real time).");

			// a agenda do admin (`trn_agenda` sem argumento): so o aviso, sem gravar nada
			_agenda.ProximoDaTerraMs = NowMs() + 12 * 60_000 + 10_000;
			TrMontada(t, "T78. **A AGENDA DO TORNEIO SEM TORNEIO RODANDO SAI INTEIRA EM INGLES**", "`AgendarTorneio` sem argumento",
					  Ouvir(() => AgendarTorneio(adm, "")).LastOrDefault() ?? "",
					  "agenda: Terra em 12 min; Outro Mundo sem data; nenhum torneio rolando.",
					  "schedule: Earth in 12 min; Other World no date set; no tournament running.");
			// (o complemento) a fase do torneio sai em ingles: a agenda do admin com o torneio em cada fase, e a situacao (`trn_status`, a de
			// todo jogador) nas tres fases que a escrevem pelo nome. Na AGENDA, "Contagem" e "Intervalo" ja tinham linha propria e saem pelo
			// molde generico (a T79 e o molde da agenda; a T84 so guarda); as outras tres tem o molde da frase inteira. Na SITUACAO as tres
			// fases tem o molde inteiro: na calibracao bu1 o generico perdeu pro corte "rotulo: valor" e a "Chave" saiu "Hold" (T86 e T87).
			(FaseDoTorneio fase, string pt, string en, string agenda, string? situacao)[] fases =
			[
				(FaseDoTorneio.Inscricao, "Inscricao", "Registration", "T81. **A AGENDA DO TORNEIO NAS INSCRICOES SAI INTEIRA EM INGLES**", null),
				(FaseDoTorneio.Preparando, "Preparando", "Preparing", "T82. **A AGENDA DO TORNEIO NA PREPARACAO SAI INTEIRA EM INGLES**",
				 "T85. **A SITUACAO DO TORNEIO NA PREPARACAO SAI INTEIRA EM INGLES**"),
				(FaseDoTorneio.Contagem, "Contagem", "Countdown", "T79. **A AGENDA DO TORNEIO COM TORNEIO RODANDO SAI INTEIRA EM INGLES**",
				 "T86. **A SITUACAO DO TORNEIO NA CONTAGEM SAI INTEIRA EM INGLES**"),
				(FaseDoTorneio.Luta, "Luta", "Fight", "T83. **A AGENDA DO TORNEIO NA LUTA SAI INTEIRA EM INGLES**", null),
				(FaseDoTorneio.Intervalo, "Intervalo", "Break", "T84. **A AGENDA DO TORNEIO NO INTERVALO SAI INTEIRA EM INGLES**",
				 "T87. **A SITUACAO DO TORNEIO NO INTERVALO SAI INTEIRA EM INGLES**"),
			];
			// a chave montada a mao (e nao pelo sorteio do `Chave.Montar`): o resumo dela e sempre "final: Goku x Kiwi"
			var chave = new Jandirus.Core.Torneio.Chave
			{
				Competidores = [new() { Chave = "a", Nome = "Goku" }, new() { Chave = "b", Nome = "Kiwi" }],
				Rodadas = [new() { Nome = Jandirus.Core.Torneio.Chave.NomeDaFinal, Lutas = [new() { A = "a", B = "b" }] }],
			};
			foreach ((FaseDoTorneio fase, string pt, string en, string agenda, string? situacao) in fases)
			{
				_torneio = new TorneioVivo { Rotulo = "TORNEIO", Fase = fase, Chave = chave };
				TrMontada(t, agenda, $"`AgendarTorneio` com um torneio em `{fase}`", Ouvir(() => AgendarTorneio(adm, "")).LastOrDefault() ?? "",
						  $"agenda: Terra em 12 min; Outro Mundo sem data; agora: TORNEIO em {pt}.",
						  $"schedule: Earth in 12 min; Other World no date set; now: TOURNAMENT, phase {en}.");
				if (situacao != null)
					TrMontada(t, situacao, $"`SituacaoDoTorneio` com um torneio em `{fase}`", SituacaoDoTorneio(),
							  $"TORNEIO: {pt}. Chave: final: Goku x Kiwi", $"TOURNAMENT: {en}. Bracket: final: Goku x Kiwi");
			}
		}
		finally
		{
			AgendaEmDiasReaisDeTeste = diasReais;
			_torneio = torneioAntes;
			_agenda.ProximoDaTerraMs = terraAntes;
			_agenda.ProximoDoAlemMs = alemAntes;
		}
	}

	/// <summary>
	/// (o complemento) A FASE NOS DOIS AVISOS DO ADMIN que a escrevem crua -- o torneio que ja esta de pe (`trn_iniciar`) e o adiantado
	/// (`trn_avancar`). O portugues e o do trecho de producao, com a fase escrita como ele a escreve (o nome do enum). As de "Contagem" e
	/// "Intervalo" (T90, T92, T95, T97) saem pelos moldes que ja havia e so guardam.
	/// </summary>
	private void TrFaseNosAvisos(Tradutor t)
	{
		const string Arquivo = "GameServer.Torneio.cs";
		bool andamento = TrTem(Arquivo, "Avisar(pl, $\"ja ha um torneio em andamento ({_torneio.Rotulo}, {_torneio.Fase}).\");");
		bool adiantado = TrTem(Arquivo, "Avisar(adm, $\"torneio adiantado: {t.Rotulo}, fase {t.Fase}.\");");
		string torneio = t.Traduzir("TORNEIO");
		(FaseDoTorneio fase, string en, string emAndamento, string adiantadoPara)[] fases =
		[
			(FaseDoTorneio.Inscricao, "Registration", "T88. **O TORNEIO EM ANDAMENTO NAS INSCRICOES SAI INTEIRO EM INGLES**",
			 "T93. **O TORNEIO ADIANTADO NAS INSCRICOES SAI INTEIRO EM INGLES**"),
			(FaseDoTorneio.Preparando, "Preparing", "T89. **O TORNEIO EM ANDAMENTO NA PREPARACAO SAI INTEIRO EM INGLES**",
			 "T94. **O TORNEIO ADIANTADO NA PREPARACAO SAI INTEIRO EM INGLES**"),
			(FaseDoTorneio.Contagem, "Countdown", "T90. **O TORNEIO EM ANDAMENTO NA CONTAGEM SAI INTEIRO EM INGLES**",
			 "T95. **O TORNEIO ADIANTADO NA CONTAGEM SAI INTEIRO EM INGLES**"),
			(FaseDoTorneio.Luta, "Fight", "T91. **O TORNEIO EM ANDAMENTO NA LUTA SAI INTEIRO EM INGLES**",
			 "T96. **O TORNEIO ADIANTADO NA LUTA SAI INTEIRO EM INGLES**"),
			(FaseDoTorneio.Intervalo, "Break", "T92. **O TORNEIO EM ANDAMENTO NO INTERVALO SAI INTEIRO EM INGLES**",
			 "T97. **O TORNEIO ADIANTADO NO INTERVALO SAI INTEIRO EM INGLES**"),
		];
		foreach ((FaseDoTorneio fase, string en, string emAndamento, string adiantadoPara) in fases)
		{
			TrIngles(t, emAndamento, $"a recusa do `trn_iniciar` com um torneio em `{fase}`", andamento,
					 $"ja ha um torneio em andamento (TORNEIO, {fase}).", $"a tournament is already underway ({torneio}, {en}).");
			TrIngles(t, adiantadoPara, $"o `trn_avancar` que deixa o torneio em `{fase}`", adiantado,
					 $"torneio adiantado: TORNEIO, fase {fase}.", $"tournament skipped ahead: {torneio}, phase {en}.");
		}
	}

	/// <summary>
	/// (o complemento) A LISTA DO ADMIN (`AdminFichaDeTodos`): o portugues MUDOU como o do Who ("em" -> "esta em"). A linha sem marca sai
	/// pelo molde do Who; a do morto tem a sua.
	/// </summary>
	private void TrListaDoAdmin(Tradutor t)
	{
		string bp = $"{1_234_567d,16:N0}";
		TrMontada(t, "T98. **A LINHA DA LISTA DO ADMIN SAI EM INGLES**", "`LinhaDaListaDoAdmin(1234567, Goku, Namekuseijin, Earth)`",
				  LinhaDaListaDoAdmin(1_234_567, "Goku", "Namekuseijin", "Earth", false, false), $"  {bp}  Goku (Namekuseijin) está em Earth",
				  $"  {bp}  Goku (Namekian) -- Earth");
		TrMontada(t, "T99. **A LINHA DO MORTO NA LISTA DO ADMIN SAI EM INGLES**", "`LinhaDaListaDoAdmin` de um morto",
				  LinhaDaListaDoAdmin(1_234_567, "Goku", "Namekuseijin", "Earth", true, false),
				  $"  {bp}  Goku (Namekuseijin) está em Earth [morto]", $"  {bp}  Goku (Namekian) -- Earth [dead]");
		TrChamada("T100. **A LISTA DO ADMIN PASSA PELA LINHA NOVA**", "o `AdminFichaDeTodos` usa `LinhaDaListaDoAdmin`", "GameServer.Admin.cs",
				  "Avisar(adm, LinhaDaListaDoAdmin(p.Ficha.expressedBP, p.Name, p.Race, p.Zone.Name, p.Ficha.dead, p.Ficha.KO));");
	}

	/// <summary>
	/// (2026-12-10, o pedido 364) O AVISO DO AQUECIDO (`AquecimentoDoTreino.Frase`, montado com os numeros do `GainKnobs`): os 25% e os 5
	/// minutos sao os do dono, e o ingles sai inteiro pelo molde do `lingua-en.json`.
	/// </summary>
	private void TrAquecido(Tradutor t)
	{
		TrMontada(t, "T364. **O AVISO DO AQUECIDO SAI INTEIRO EM INGLES**", "`AquecimentoDoTreino.Frase()` (25%, 5 minutos)",
				  Jandirus.Core.Stats.AquecimentoDoTreino.Frase(),
				  "você está aquecido! No próximo combate, os seus ganhos rendem 25% a mais por 5 minutos.",
				  "you're warmed up! In your next fight, your gains are 25% higher for 5 minutes.");
	}

	/// <summary>
	/// (2026-12-11, o pedido 361) AS FRASES DO GANHO AUTOMATICO DOS PESOS (`PesoDeTreino`, montadas com numeros fixos): ligado, a recusa com o
	/// maximo do peso, o desligado e o desligado pelo desmaio -- o ingles sai inteiro pelo `lingua-en.json`.
	/// </summary>
	private void TrPesoNoMultiplicador(Tradutor t)
	{
		TrMontada(t, "T361a. **O GANHO AUTOMATICO LIGADO SAI INTEIRO EM INGLES**", "`PesoDeTreino.FraseDoAutoLigado(4)`",
				  Jandirus.Core.Items.PesoDeTreino.FraseDoAutoLigado(4),
				  "o peso agora se ajusta sozinho pra manter 4x de ganho no treino.",
				  "the weight now adjusts itself to keep 4x training gains.");
		TrMontada(t, "T361b. **A RECUSA DO GANHO QUE O PESO NAO ALCANCA SAI INTEIRA EM INGLES**", "`PesoDeTreino.FraseDoAlvoAlemDoPeso(50)`",
				  Jandirus.Core.Items.PesoDeTreino.FraseDoAlvoAlemDoPeso(50),
				  "este peso chega no máximo a 5x de ganho nesta gravidade.",
				  "this weight reaches at most 5x gains in this gravity.");
		TrMontada(t, "T361c. **O GANHO AUTOMATICO DESLIGADO SAI EM INGLES**", "`PesoDeTreino.FraseDoAutoDesligado`",
				  Jandirus.Core.Items.PesoDeTreino.FraseDoAutoDesligado,
				  "o peso não se ajusta mais sozinho.",
				  "the weight no longer adjusts itself.");
		TrMontada(t, "T361d. **O DESMAIO QUE DESLIGA O GANHO AUTOMATICO SAI EM INGLES**", "`PesoDeTreino.FraseDoAutoDesligadoPeloDesmaio`",
				  Jandirus.Core.Items.PesoDeTreino.FraseDoAutoDesligadoPeloDesmaio,
				  "o desmaio desligou o ganho automático do peso: ele fica como está até você religar na mochila.",
				  "passing out turned off the weight's auto gain: it stays as it is until you turn it back on in the inventory.");
	}

	// =====================================================================
	// a contraprova
	// =====================================================================
	private void TrContraprova(Tradutor t)
	{
		const string Inventada = "o vento sopra torto sobre a bancada da traducao.";
		string en = t.Traduzir(Inventada);
		AfirmarTr("T80. **CONTRAPROVA -- A FRASE INVENTADA SEM LINHA FICA EM PORTUGUES**: a regua sabe ver uma frase sem traducao",
				  en == Inventada && t.ParecePortugues(en), $"'{Inventada}' -> '{en}'");
	}
}
