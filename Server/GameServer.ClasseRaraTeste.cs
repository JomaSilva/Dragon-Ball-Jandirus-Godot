using Godot;
using Jandirus.Core.Races;
using Jandirus.Core.Stats;

namespace Jandirus.Server;

/// <summary>
/// ============================ A CLASSE MAIS RARA GARANTIDA PELO ADMIN (`--classerarateste`, 2026-10-16) ============================
/// O dono: *"adicione um verb pra adm q faz com q eu possa escolher uma conta ja feita no server, e o proximo personagem criado por
/// essa conta vai garantidamente ser da classe mais rara dessa raça, no modo aleatorio a raça vem aleatoria mas sempre da classe mais
/// rara, e no modo q escolhe a raça a classe tb vem a mais rara"*.
///
/// SERVIDOR PURO, NO BOOT. Tudo pelas funcoes de producao que o `CreateChar` e o verb chamam: `Birth.ClasseMaisRara`, o
/// `GastarAClasseGarantida` + `Nascer` (a mesma dupla, na mesma ordem, da criacao), o `PrepararVagas` do modo aleatorio e o
/// `AdminClasseRara` sobre uma conta GRAVADA (o verb acha a conta pelo `_store`, como acha pra promover).
///
/// AS FAMILIAS: 1. a tabela (a mais rara de cada raca, o empate, as que nao tem) · 2. o nascimento com a garantia (a classe, a
/// linhagem que E a classe, o gasto, e a raca sem classe rara que GUARDA) · 3. o sorteio de raca no modo aleatorio (so racas com
/// classe rara -- e o controle sem a garantia) · 4. o verb (alterna, grava, refaz os sorteios das vagas vazias) · 5. o CONTROLE
/// `ClasseRaraIgnoradaDeTeste`: com ele, a classe volta ao sorteio e a garantia nao se gasta.
///
/// (2026-12-11, o pedido 372) 6. A VAGA UNICA DO SERVIDOR: numa pasta de contas temporaria e com os dados da classe na mao
/// (`DadosDaClasseDeTeste`), pelas funcoes da criacao (`Nascer`, `NascerDoBebe`, `GastarAClasseGarantida` + `MarcarAClasseDoAdmin`) e pela
/// ida e volta do disco (`ParaJogador`/`DeJogador`): sem dono o Lendario nasce; com um natural gravado o sorteio sai de novo (ate o teto),
/// e a vaga volta quando ele sai da conta; o do admin passa por cima, sai marcado e nao ocupa; o Corrupted Majin tem a vaga dele; a
/// linhagem Primal divide a do LSSJ; o filho do Lendario so nasce Lendario sem dono; e o portao do processo, nas duas pontas (numa
/// bancada sem a chave a vaga nao existe).
/// ===================================================================================================================================
/// </summary>
public partial class GameServer
{
	private void RodarBancadaDaClasseRara()
	{
		GD.Print("\n[classerara] ================ A CLASSE MAIS RARA GARANTIDA PELO ADMIN (dono, 2026-10-16) ================");
		int ok = 0, falhou = 0;
		void Checa(string nome, bool cond, string detalhe = "")
		{
			if (cond) { ok++; GD.Print($"[classerara]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
			else { falhou++; GD.PrintErr($"[classerara]   FALHA {nome}   [{detalhe}]"); }
		}
		if (_racas == null || _store == null) { Checa("o catalogo de racas e o armazem de contas existem", false); return; }

		var rng = new Random(7);
		Jandirus.Core.Races.ModoDeRacas modoAntes = ModoDeRacas;
		const string Conta = "bancada_classerara";

		try
		{
			// ------------------------------------------------------------------ 1. a tabela
			(string Raca, string Linhagem, string[] Esperadas)[] casos =
			[
				("Human", "", ["Ancient Hermit"]), ("Frost Demon", "", ["Mutant Frost Demon"]), ("Kai", "", ["Golden Apple"]),
				("Majin", "", ["Corrupted Majin"]), ("Gray", "", ["Hermano"]), ("Heran", "", ["Omega"]), ("BioAndroid", "", ["Majin-Type"]),
				("Saiyan", "Saiyan", ["Legendary"]), ("Saiyan", "Primal Saiyan", ["Legendary Primal Saiyan"]),
				("Namekian", "Warrior clan", ["Warrior clan"]), ("Namekian", "Dragon clan", ["Warrior clan", "Demon clan"]),
				("Demigod", "", []), ("Alien", "", []), ("Halfbreed", "", []), ("Android", "", []),
			];
			foreach ((string raca, string linhagem, string[] esperadas) in casos)
			{
				string rara = Birth.ClasseMaisRara(_racas, raca, linhagem, rng);
				Checa($"1. a mais rara de {raca}{(linhagem.Length > 0 ? $"/{linhagem}" : "")}: "
					+ (esperadas.Length == 0 ? "NENHUMA (sem sorteio, uma classe so, ou todas iguais)" : string.Join(" ou ", esperadas)),
					esperadas.Length == 0 ? rara.Length == 0 : esperadas.Contains(rara), $"'{rara}'");
			}

			// ------------------------------------------------------------------ 2. o nascimento com a garantia
			foreach ((string raca, string linhagem, string[] esperadas) in casos.Where(c => c.Esperadas.Length > 0))
			{
				var acc = new AccountSave { Conta = Conta, ProximaClasseRara = true };
				var ficha = new CharacterDraft { Name = "Rara", Race = raca, ChosenClass = linhagem, Age = 20 };
				string classe = GastarAClasseGarantida(acc, ficha);
				Fighter f = Nascer(ficha, "Rara", classe);
				Checa($"2. {raca}{(linhagem.Length > 0 ? $"/{linhagem}" : "")} com a garantia NASCE {string.Join(" ou ", esperadas)} -- e a garantia se gasta",
					esperadas.Contains(f.Class) && f.Class == classe && !acc.ProximaClasseRara, $"classe '{f.Class}', garantia {acc.ProximaClasseRara}");
				if (raca == "Namekian")
					Checa("...e o Namekuseijin leva a linhagem IGUAL a classe (o cla escolhido E a classe)", ficha.ChosenClass == f.Class, ficha.ChosenClass);
			}
			{
				var acc = new AccountSave { Conta = Conta, ProximaClasseRara = true };
				var ficha = new CharacterDraft { Name = "Rara", Race = "Alien", Age = 20 };
				string classe = GastarAClasseGarantida(acc, ficha);
				Checa("...e uma raca SEM classe rara (o Alien) nasce normal e GUARDA a garantia pro proximo", classe.Length == 0 && acc.ProximaClasseRara, $"'{classe}'");
			}

			// ------------------------------------------------------------------ 3. o sorteio de raca no modo aleatorio
			ModoDeRacas = Jandirus.Core.Races.ModoDeRacas.Aleatorio;
			List<string> Sortear(bool garantia)
			{
				var acc = new AccountSave { Conta = Conta + (garantia ? "_g" : "_c"), ProximaClasseRara = garantia };
				var racas = new List<string>();
				for (int volta = 0; volta < 120; volta++)
				{
					for (int i = 0; i < AccountStore.Slots; i++) acc.Sorteios[i] = null;
					PrepararVagas(acc);
					foreach (RacaSorteada? s in acc.Sorteios) if (s != null) racas.Add(s.Raca);
				}
				return racas;
			}
			List<string> comGarantia = Sortear(true), semGarantia = Sortear(false);
			Checa("3. modo ALEATORIO com a garantia: a raca sorteada sai SO entre as que tem classe rara",
				comGarantia.Count > 300 && comGarantia.All(r => Birth.TemClasseRara(_racas, r)),
				$"{comGarantia.Count} sorteios, {comGarantia.Distinct().Count()} racas: {string.Join(", ", comGarantia.Distinct())}");
			Checa("...e o CONTROLE sem a garantia sorteia tambem as que nao tem (Alien, Android...)",
				semGarantia.Any(r => !Birth.TemClasseRara(_racas, r)), $"{semGarantia.Count(r => !Birth.TemClasseRara(_racas, r))} sem classe rara");

			// ------------------------------------------------------------------ 4. o verb, sobre uma conta gravada
			var gravada = new AccountSave { Conta = Conta };
			gravada.Sorteios[0] = new RacaSorteada { Raca = "Alien" };
			_store.Gravar(gravada);
			var adm = new ServerPlayer { Id = 0x7160_0000, Name = "bancada: o admin", Conta = "bancada_classerara_adm" };
			AdminClasseRara(adm, Conta);
			AccountSave? lida = _store.Achar(Conta);
			Checa("4. o verb CONCEDE e grava na conta -- e refaz o sorteio pendente da vaga vazia",
				lida is { ProximaClasseRara: true } && lida.Sorteios[0] is null, $"garantia {lida?.ProximaClasseRara}, vaga 1 {lida?.Sorteios[0]?.Raca ?? "sem sorteio"}");
			AdminClasseRara(adm, Conta);
			lida = _store.Achar(Conta);
			Checa("...e o mesmo verb CANCELA (alterna)", lida is { ProximaClasseRara: false }, $"garantia {lida?.ProximaClasseRara}");

			// ------------------------------------------------------------------ 5. o controle
			ClasseRaraIgnoradaDeTeste = true;
			try
			{
				var acc = new AccountSave { Conta = Conta, ProximaClasseRara = true };
				var classes = new List<string>();
				for (int i = 0; i < 40; i++)
				{
					var ficha = new CharacterDraft { Name = "Rara", Race = "Human", Age = 20 };
					classes.Add(Nascer(ficha, "Rara", GastarAClasseGarantida(acc, ficha)).Class);
				}
				Checa("5. CONTROLE (`ClasseRaraIgnoradaDeTeste`): sem a garantia aplicada, 40 Humanos saem do SORTEIO (nao todos Ancient Hermit) e ela nao se gasta",
					classes.Any(c => c != "Ancient Hermit") && acc.ProximaClasseRara, string.Join(", ", classes.Distinct()));
			}
			finally { ClasseRaraIgnoradaDeTeste = false; }

			// ------------------------------------------------------------------ 6. (2026-12-11, o pedido 372) a vaga unica do servidor
			// O dono: "so possa ter 1 lssj no server ... o mesmo pra corrupted majin, o resto das classes podem ter a vontade". NUMA PASTA DE
			// CONTAS TEMPORARIA (o `_store` trocado e devolvido, como na `--frostteste`): um Lendario de verdade na pasta da maquina
			// decidiria a regua. E COM OS DADOS DA CLASSE NA MAO (`DadosDaClasseDeTeste`): cada sorteio da vaga tira o proximo, e a regua
			// sabe o que saiu e quantos dados sobraram -- sem acaso. Os personagens da pasta nascem pelo `Nascer` com a classe cravada.
			string caixaDaVaga = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
				"jandirus-classeunica-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
			AccountStore lojaDeVerdade = _store;
			try
			{
				System.IO.Directory.CreateDirectory(caixaDaVaga);
				_store = new AccountStore(caixaDaVaga);
				ClasseUnicaNaBancadaDeTeste = true;
				Checa("(montagem 6) a pasta de contas da familia comeca vazia, e a vaga unica vale nela (a chave da familia ligada)",
					_store.Todas().Count == 0 && ClasseUnicaValeNesteProcesso(ProcessoDeBancada.Value), caixaDaVaga);

				// a ficha da tela de criacao; um personagem NATURAL (a classe cravada no `Nascer`, sem sorteio e sem a marca do admin)
				CharacterDraft FichaDaVaga(string racaDaVaga, string linhagemDaVaga) =>
					new() { Name = "Unico", Race = racaDaVaga, ChosenClass = linhagemDaVaga, Age = 20 };
				CharacterSave Natural(string nomeNatural, string racaNatural, string linhagemNatural, string classeNatural) => new()
				{
					Nome = nomeNatural, Raca = racaNatural, Linhagem = linhagemNatural,
					Ficha = Nascer(FichaDaVaga(racaNatural, linhagemNatural), nomeNatural, classeNatural),
				};
				// a pasta SO com estas contas, cada uma com o personagem na vaga 1 (nulo: a vaga vazia), gravadas inteiras como o
				// `CreateChar` e o `DeleteChar` gravam
				void SoNaPasta(params (string NaConta, CharacterSave? Quem)[] gravados)
				{
					foreach (string arquivoDaPasta in System.IO.Directory.GetFiles(caixaDaVaga)) System.IO.File.Delete(arquivoDaPasta);
					foreach ((string contaGravada, CharacterSave? quemGravado) in gravados)
					{
						var contaNaPasta = new AccountSave { Conta = contaGravada };
						contaNaPasta.Slots[0] = quemGravado;
						_store.Gravar(contaNaPasta);
					}
				}
				// o nascimento com os dados na mao: a classe que saiu, e quantos dados sobraram
				(string Classe, int Sobra) ComOsDados(Func<string> nascimento, params string[] dadosDaMao)
				{
					DadosDaClasseDeTeste.Clear();
					foreach (string dadoDaMao in dadosDaMao) DadosDaClasseDeTeste.Enqueue(dadoDaMao);
					string saiuDoNascimento = nascimento();
					int dadosQueSobraram = DadosDaClasseDeTeste.Count;
					DadosDaClasseDeTeste.Clear();
					return (saiuDoNascimento, dadosQueSobraram);
				}
				string Nasce(string racaQueNasce, string linhagemQueNasce) => Nascer(FichaDaVaga(racaQueNasce, linhagemQueNasce), "Unico").Class;
				static string Saiu((string Classe, int Sobra) resultadoDaVaga) => $"{resultadoDaVaga.Classe}, sobraram {resultadoDaVaga.Sobra} dado(s)";

				// 6a. sem dono
				SoNaPasta(("bancada_unica_a", Natural("Elitao", "Saiyan", "Saiyan", "Elite")), ("bancada_unica_b", Natural("Gordinho", "Majin", "", "Majin")));
				var semDono = ComOsDados(() => Nasce("Saiyan", "Saiyan"), "Legendary", "Low-Class");
				Checa("6a. SEM DONO O LENDARIO NASCE: com so um Elite e um Majin comum gravados, o Saiyajin que sorteia o Lendario nasce Lendario",
					semDono == ("Legendary", 1), Saiu(semDono));

				// 6b a 6d. um Lendario natural gravado -- e depois a conta dele com a vaga vazia
				CharacterSave kakarotto = Natural("Kakarotto", "Saiyan", "Saiyan", "Legendary");
				SoNaPasta(("bancada_unica_a", kakarotto));
				var comDono = ComOsDados(() => Nasce("Saiyan", "Saiyan"), "Legendary", "Elite", "Normal");
				Checa("6b. COM UM LENDARIO NATURAL GRAVADO A VAGA ESTA OCUPADA: o Saiyajin que sorteia o Lendario sorteia de novo, e nasce Elite",
					comDono == ("Elite", 1), Saiu(comDono));
				var duasVezes = ComOsDados(() => Nasce("Saiyan", "Saiyan"), "Legendary", "Legendary", "Low-Class", "Normal");
				Checa("6c. ...e o sorteio de novo vai ate sair outra classe: dois Lendarios seguidos nos dados, e nasce Low-Class",
					duasVezes == ("Low-Class", 1), Saiu(duasVezes));
				SoNaPasta(("bancada_unica_a", null));
				var donoSaiu = ComOsDados(() => Nasce("Saiyan", "Saiyan"), "Legendary", "Elite");
				Checa("6d. A VAGA VOLTA QUANDO O DONO SAI: com a conta dele gravada de vaga vazia (o que apagar e reencarnar gravam), o Saiyajin "
					+ "que sorteia o Lendario nasce Lendario", donoSaiu == ("Legendary", 1), Saiu(donoSaiu));

				// 6e. a garantia do admin, com a vaga ocupada -- a dupla do `CreateChar` (a garantia gasta e o nascimento), na mesma ordem
				SoNaPasta(("bancada_unica_a", kakarotto));
				var contaDoPresente = new AccountSave { Conta = "bancada_unica_adm", ProximaClasseRara = true };
				CharacterDraft fichaDoPresente = FichaDaVaga("Saiyan", "Saiyan");
				string classeDoPresente = "";
				Fighter? corpoDoPresente = null;
				var doPresente = ComOsDados(() =>
				{
					classeDoPresente = GastarAClasseGarantida(contaDoPresente, fichaDoPresente);
					corpoDoPresente = Nascer(fichaDoPresente, "Presente", classeDoPresente);
					return corpoDoPresente.Class;
				}, "Normal");
				// ...e o save montado como o `CreateChar` o monta, marcado pelo mesmo metodo (e o de quem nasce sem a garantia)
				var presente = new CharacterSave { Nome = "Presente", Raca = "Saiyan", Linhagem = "Saiyan", Ficha = corpoDoPresente!, CriadoEm = NowMs() };
				MarcarAClasseDoAdmin(presente, classeDoPresente);
				var semPresente = new CharacterSave { Nome = "Comum", Raca = "Saiyan", Linhagem = "Saiyan", Ficha = corpoDoPresente!, CriadoEm = NowMs() };
				MarcarAClasseDoAdmin(semPresente, "");
				Checa("6e. A GARANTIA DO ADMIN PASSA POR CIMA DA VAGA OCUPADA: o Saiyajin dela nasce Lendario sem sortear, e o save sai MARCADO "
					+ "(o de quem nasce sem a garantia, nao)",
					doPresente == ("Legendary", 1) && classeDoPresente == "Legendary" && !contaDoPresente.ProximaClasseRara
					&& presente.ClasseRaraDoAdmin && !semPresente.ClasseRaraDoAdmin,
					$"{Saiu(doPresente)}; garantia {contaDoPresente.ProximaClasseRara}; marca {presente.ClasseRaraDoAdmin}, sem a garantia "
					+ $"{semPresente.ClasseRaraDoAdmin}");

				// 6f e 6g. so o Lendario do admin gravado
				SoNaPasta(("bancada_unica_adm", presente));
				var soOPresente = ComOsDados(() => Nasce("Saiyan", "Saiyan"), "Legendary", "Elite");
				Checa("6f. O LENDARIO DO ADMIN NAO OCUPA A VAGA: com so ele gravado, o Saiyajin que sorteia o Lendario nasce Lendario",
					soOPresente == ("Legendary", 1), Saiu(soOPresente));
				CharacterSave? presenteLido = _store.Carregar("bancada_unica_adm")?.Slots[0];
				var corpoDoPresenteLogado = new ServerPlayer { Id = 0x7372_0000, Peer = null, Conta = "bancada_unica_adm", Slot = 0 };
				if (presenteLido != null) AccountStore.ParaJogador(presenteLido, corpoDoPresenteLogado);
				CharacterSave autosaveDoPresente = AccountStore.DeJogador(corpoDoPresenteLogado, NowMs());
				Checa("6g. ...e A MARCA ATRAVESSA O LOGIN E O AUTOSAVE: lida do arquivo da conta, vai pro corpo (`ParaJogador`) e volta pro save "
					+ "(`DeJogador`)",
					presenteLido is { ClasseRaraDoAdmin: true } && corpoDoPresenteLogado.ClasseRaraDoAdmin && autosaveDoPresente.ClasseRaraDoAdmin,
					$"no arquivo {presenteLido?.ClasseRaraDoAdmin}, no corpo {corpoDoPresenteLogado.ClasseRaraDoAdmin}, no autosave "
					+ $"{autosaveDoPresente.ClasseRaraDoAdmin}");

				// 6h e 6i. o Corrupted Majin
				CharacterSave corrompido = Natural("Corrompido", "Majin", "", "Corrupted Majin");
				SoNaPasta(("bancada_unica_c", corrompido));
				var majinComDono = ComOsDados(() => Nasce("Majin", ""), "Corrupted Majin", "Majin", "Majin");
				Checa("6h. O CORRUPTED MAJIN TEM A VAGA DELE: com um natural gravado, o Majin que sorteia o Corrupted sorteia de novo, e nasce Majin",
					majinComDono == ("Majin", 1), Saiu(majinComDono));
				var lendarioComCorrompido = ComOsDados(() => Nasce("Saiyan", "Saiyan"), "Legendary", "Elite");
				Checa("6i. ...e AS DUAS VAGAS SAO SEPARADAS: o Corrupted Majin gravado nao veda o Lendario",
					lendarioComCorrompido == ("Legendary", 1), Saiu(lendarioComCorrompido));

				// 6j e 6k. a linhagem Primal divide a vaga do LSSJ
				SoNaPasta(("bancada_unica_a", kakarotto));
				var primalComDono = ComOsDados(() => Nasce("Saiyan", "Primal Saiyan"),
					"Legendary Primal Saiyan", "Normal Primal Saiyan", "Normal Primal Saiyan");
				Checa("6j. A LINHAGEM PRIMAL DIVIDE A VAGA DO LSSJ: com o Lendario comum gravado, o Primal que sorteia o Legendary Primal Saiyan "
					+ "nasce Normal Primal Saiyan",
					primalComDono == ("Normal Primal Saiyan", 1), Saiu(primalComDono));
				SoNaPasta(("bancada_unica_p", Natural("Primitivo", "Saiyan", "Primal Saiyan", "Legendary Primal Saiyan")));
				var comumComPrimal = ComOsDados(() => Nasce("Saiyan", "Saiyan"), "Legendary", "Elite", "Normal");
				Checa("6k. ...e o Legendary Primal Saiyan gravado veda o Lendario comum", comumComPrimal == ("Elite", 1), Saiu(comumComPrimal));

				// 6l e 6m. o filho do Lendario, pelo parto de producao (`NascerDoBebe`, o do `CreateChar` de quem aceitou nascer do bebe)
				BebeACaminho FilhoDoLendario() => new()
				{
					Id = 0x7372, Pai = "Kakarotto", Mae = "Chichi", RacaDoPai = "Saiyan", RacaDaMae = "Saiyan", ClasseDoPai = "Legendary",
					ClasseDaMae = "Normal", LinhagemDoPai = "Saiyan", LinhagemDaMae = "Saiyan", Raca = "Saiyan", Linhagens = ["Saiyan"],
				};
				string NasceOFilho() => NascerDoBebe(FichaDaVaga("Saiyan", "Saiyan"), "Filho", FilhoDoLendario()).Class;
				SoNaPasta(("bancada_unica_a", kakarotto));
				var filhoComDono = ComOsDados(NasceOFilho, "Elite", "Normal");
				Checa("6l. O FILHO DO LENDARIO, COM A VAGA OCUPADA, NAO NASCE LENDARIO: a classe herdada passa pela vaga e sai do sorteio da "
					+ "linhagem dele (Elite)",
					filhoComDono == ("Elite", 1), Saiu(filhoComDono));
				SoNaPasta();
				var filhoSemDono = ComOsDados(NasceOFilho, "Elite", "Normal");
				Checa("6m. ...e SEM DONO o filho do Lendario nasce Lendario, sem sortear (a regra de 2026-10-17 fica)",
					filhoSemDono == ("Legendary", 2), Saiu(filhoSemDono));

				// 6n. o teto do sorteio de novo
				SoNaPasta(("bancada_unica_c", corrompido));
				string[] dadosDoTeto = [.. Enumerable.Repeat(SagaDoMajin.Classe, VoltasDaClasseUnica + 1), "Majin"];
				var noTeto = ComOsDados(() => Nasce("Majin", ""), dadosDoTeto);
				Checa("6n. O TETO DO SORTEIO DE NOVO: com a vaga ocupada e um Corrupted Majin a mais que as voltas do teto nos dados, o sorteio "
					+ "para no teto e o Majin nasce com o que saiu (o servidor nao trava)",
					noTeto == (SagaDoMajin.Classe, 1), $"{Saiu(noTeto)}; teto de {VoltasDaClasseUnica} voltas");

				// 6o e 6p. o portao do processo, nas duas pontas, e a guarda das vizinhas (a chave desligada daqui pra baixo)
				bool jogoComAChave = ClasseUnicaValeNesteProcesso(processoDeBancada: false);
				ClasseUnicaNaBancadaDeTeste = false;
				bool jogoSemAChave = ClasseUnicaValeNesteProcesso(processoDeBancada: false);
				bool bancadaSemAChave = ClasseUnicaValeNesteProcesso(processoDeBancada: true);
				Checa("6o. NO JOGO DE VERDADE A VAGA VALE SEM CHAVE NENHUMA (o servidor da VPS, o DBJ.exe, o Hospedar partida); num processo de "
					+ "bancada ou de robo, so com a chave da familia",
					ProcessoDeBancada.Value && jogoComAChave && jogoSemAChave && !bancadaSemAChave,
					$"processo de bancada {ProcessoDeBancada.Value}; jogo com a chave {jogoComAChave}, sem {jogoSemAChave}; bancada sem {bancadaSemAChave}");
				SoNaPasta(("bancada_unica_a", kakarotto));
				var semAChave = ComOsDados(() => ClasseQueCabe(FichaDaVaga("Saiyan", "Saiyan"), "Legendary"), "Elite", "Normal");
				var nascidoSemAChave = ComOsDados(() => Nasce("Saiyan", "Saiyan"), "Elite", "Normal");
				Checa("6p. (a guarda das vizinhas) NUMA BANCADA SEM A CHAVE A VAGA NAO EXISTE: com o Lendario natural gravado, o Lendario passa "
					+ "e o nascimento nao tira dado nenhum",
					semAChave == ("Legendary", 2) && nascidoSemAChave.Sobra == 2, $"{Saiu(semAChave)}; o nascimento: {Saiu(nascidoSemAChave)}");
			}
			catch (Exception quebrou) { Checa("6. (a familia da vaga unica rodou inteira)", false, $"{quebrou.GetType().Name}: {quebrou.Message}"); }
			finally
			{
				_store = lojaDeVerdade;
				ClasseUnicaNaBancadaDeTeste = false;
				DadosDaClasseDeTeste.Clear();
				try { System.IO.Directory.Delete(caixaDaVaga, recursive: true); } catch { /* temporario */ }
			}
		}
		finally
		{
			ModoDeRacas = modoAntes;
			ClasseRaraIgnoradaDeTeste = false;
			GD.Print($"[classerara] ================ {ok} OK, {falhou} FALHA(S) ================");
		}
	}
}
