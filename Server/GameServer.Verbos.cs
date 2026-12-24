using Jandirus.Core.Verbos;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;

namespace Jandirus.Server;

/// <summary>
/// OS VERBS -- o canal de comandos soltos que nao merecem opcode proprio.
///
/// ============================ DE ONDE VEM ============================
/// No BYOND todo `mob/verb/X()` virava um botao no painel, agrupado por `set category`. Sao 91
/// verbs so em "Other" e ~90 em "Admin". A maioria e enfeite ou mexe em variavel de balanceamento;
/// o que vale a pena portar e o que o jogador USA -- e o que o dono pediu: "coloque os principais
/// e mais importantes, nao precisa colocar verb que muda variavel tipo o que muda ganhos de BP".
/// =====================================================================
///
/// ============================ A REGRA QUE ME GUIOU ============================
/// SO ENTRA VERB COM MECANICA PRONTA. Um botao que nao faz nada e pior que um botao que nao
/// existe: ele promete. Este projeto ja levou esse tombo varias vezes (o `canPower` extraido e
/// nunca lido, a API do sigilo orfa, os 35 atlas nunca importados), entao cada verb daqui embaixo
/// esta ligado a alguma coisa que ja roda.
/// ==============================================================================
///
/// ADMIN E CONFERIDO AQUI, e nao no cliente. O menu esconde a aba de quem nao e admin porque
/// mostrar seria confuso -- mas esconder botao nunca foi permissao.
/// </summary>
public sealed partial class GameServer
{
	/// <summary>
	/// SESSAO DE TREINO (`Modules/Stats/Training/Session.dm`). Guarda o BP de quando comecou e
	/// diz quanto subiu.
	///
	/// O RELATORIO RESPEITA O SIGILO, como no original: com scouter sai o numero absoluto; sem
	/// ele sai a PORCENTAGEM, que diz o quanto voce evoluiu sem entregar o seu proprio BP -- a
	/// mesma regra do painel de Stats. E (2026-10-20) diz ha quanto tempo a sessao corre e a
	/// MEDIA POR SEGUNDO, na mesma regua -- ver <see cref="MediaDaSessao"/>.
	/// </summary>
	private void VerboSessao(ServerPlayer pl, bool nova)
	{
		if (nova)
		{
			pl.BpDaSessao = pl.Ficha.BP;
			pl.SessaoDesdeMs = NowMs();
			pl.EmSessao = true;
			Avisar(pl, "sessao de treino iniciada.");
			return;
		}
		if (!pl.EmSessao) { Avisar(pl, "comece uma sessao primeiro."); return; }

		double ganho = pl.Ficha.BP - pl.BpDaSessao;
		double segundos = Math.Max((NowMs() - pl.SessaoDesdeMs) / 1000.0, 1);
		// (2026-10-18) o numero so dentro do teto do scouter, e nunca de ki divino -- ver `ScouterMostra`
		if (ScouterMostra(pl, pl, pl.BpDaSessao, pl.Ficha.BP))
			Avisar(pl, FraseDaSessaoComScouter(ganho, pl.BpDaSessao, pl.Ficha.BP, segundos));
		else if (pl.BpDaSessao > 0)
			Avisar(pl, FraseDaSessaoSemScouter(ganho, pl.BpDaSessao, segundos));
		else
			Avisar(pl, "voce sente que evoluiu nesta sessao, mas nao tem como medir o quanto.");
	}

	/// <summary>
	/// A MEDIA DA SESSAO, o pedaco do fim da frase -- o dono (2026-10-20): *"adicione com isso no training session ao clicar em view session
	/// a media de ganhos de bp por segundo"*. O ganho inteiro sobre o tempo inteiro desde o "Training Session" (treinando ou parado: a
	/// sessao e "esta jogatina"), na regua do resto da frase -- BP com o scouter, porcentagem do BP do comeco sem ele (o sigilo).
	/// </summary>
	internal static string MediaDaSessao(double porSegundo, string unidade, string conector, double segundos) =>
		SessaoSemMediaDeTeste ? "" : $"{conector} {TempoDaSessao(segundos)}: em media {NumeroDaMedia(porSegundo)}{unidade} por segundo";

	/// <summary>
	/// (2026-12-06, o pedido 303) AS DUAS FRASES DO "VIEW SESSION", montadas num lugar so. O dono: *"Tem varios textos q mesmo botando o jogo
	/// em ingles ainda fica em portugues, tipo ... e tb em view session"*: o dicionario tinha a frase e a media como dois moldes, e o "em"/"ha"
	/// que os cola saia cru pra quem joga em ingles. Agora cada frase INTEIRA (o tempo e a media dentro dela) tem o seu molde. O texto
	/// portugues e o de antes; a bancada `--traducaoteste` le as duas.
	/// </summary>
	internal static string FraseDaSessaoComScouter(double ganho, double bpAntes, double bpAgora, double segundos) =>
		$"nesta sessao voce ganhou {ganho:N0} de poder base ({bpAntes:N0} -> {bpAgora:N0})" + MediaDaSessao(ganho / segundos, "", " em", segundos) + ".";

	/// <summary>(2026-12-06, o pedido 303) A irma da <see cref="FraseDaSessaoComScouter"/> sem o scouter: a porcentagem (o sigilo).</summary>
	internal static string FraseDaSessaoSemScouter(double ganho, double bpAntes, double segundos) =>
		$"voce esta cerca de {ganho / bpAntes * 100:0.#}% mais forte do que quando comecou"
		+ MediaDaSessao(ganho / bpAntes * 100 / segundos, "%", ", ha", segundos) + ".";

	/// <summary>
	/// DEFEITO INJETADO (bancada `--ganhoteste`, familia 8): o "View Session" volta a dizer so o ganho, sem o tempo e a media -- o jogo de
	/// antes de 2026-10-20. Lido por <see cref="MediaDaSessao"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool SessaoSemMediaDeTeste;

	/// <summary>"45 s", "1 min 40 s", "2 h 05 min" -- quanto a sessao ja dura, pra baixo (o que passou, e nao o que falta).</summary>
	private static string TempoDaSessao(double segundos)
	{
		long s = (long)segundos;
		if (s < 60) return $"{s} s";
		if (s < 3600) return $"{s / 60} min {s % 60:00} s";
		return $"{s / 3600} h {s / 60 % 60:00} min";
	}

	/// <summary>
	/// A MEDIA ESCRITA: duas casas a partir de 1, e abaixo disso as casas que mostrem dois algarismos -- a porcentagem por segundo de quem
	/// ja e forte vive nos milesimos (0,00050%), e "0,00" nao diria nada.
	/// </summary>
	internal static string NumeroDaMedia(double v)
	{
		double a = Math.Abs(v);
		int casas = a >= 1 || a == 0 ? 2 : Math.Min((int)Math.Ceiling(-Math.Log10(a)) + 1, 10);
		return v.ToString("N" + casas);
	}

	/// <summary>
	/// Quem esta no mundo agora. E o `Who` do original.
	///
	/// SO GENTE: `_players` guarda tambem os corpos sem dono (o clone da mente, os NPCs). Listar o
	/// clone de alguem aqui nao seria so um numero errado -- seria contar a quem estiver lendo que
	/// aquela pessoa esta dentro da propria mente agora.
	/// (2026-12-24, o pedido 484) Cada um com o nome e a raca que MOSTRA, e o hospede do Neo Tuffle e o passageiro da fusao ficam de fora: estao dentro
	/// do corpo que ja esta na lista. O nome de verdade ao lado da raca do corpo e do lugar dele dizia quem estava la. O <paramref name="admin"/> le todos,
	/// como sao.
	/// </summary>
	private void VerboQuem(ServerPlayer pl, bool admin = false)
	{
		var gente = Jogadores.Where(o => admin || !HospedeEscondido(o) && FusaoDe(o.Id)?.Passageiro != o).ToList();
		Avisar(pl, $"-- {gente.Count} no mundo --");
		foreach (ServerPlayer o in gente)
		{
			string raca = Jandirus.Core.Races.NomeDaRaca.Bonito(admin ? o.Race : DisfarceDe(o)?.Raca ?? o.Race);
			Avisar(pl, LinhaDoQuem(admin ? o.Name : o.NomeVisto, raca, o.Zone.Name));
		}
	}

	/// <summary>
	/// (2026-12-06, o pedido 303) UMA LINHA DO WHO. O "  Goku (Saiyan) em Earth" de antes nao tinha palavra de 3 letras pro tradutor achar o
	/// molde (`Tradutor.PesoMinimo`) e saia em portugues pra quem joga em ingles; o "esta em" e a ancora. A bancada `--traducaoteste` le.
	/// </summary>
	internal static string LinhaDoQuem(string nome, string raca, string zona) => $"  {nome} ({raca}) está em {zona}";

	// (2026-12-20, o pedido 470) Mudar apenas a cor, na propria peca. Nem o caminho nem o inventario vem da tela.
	private void TrocarCoresRoupa470(ServerPlayer pl, string arg)
	{
		if (!EhJogador(pl) || !PodeMexerNaRoupa(pl, out _) || CorpoEmprestado417(pl) || DisfarceDe(pl) != null
			|| pl.LookDoMajin != null || EmCena(pl) || RecusaOComandoDeCorpo(pl))
		{
			Avisar(pl, "Só é possível pintar as peças que você veste no seu próprio corpo.");
			return;
		}
		var vestidas = pl.Visual.Roupa;
		if (Protocol.LerRoupa470(arg, vestidas, out int slot) is not { } nova)
		{
			Avisar(pl, "A peça ou as cores mudaram. Reabra o painel de roupas.");
			MandarMochila(pl, forcar: true);
			return;
		}
		if (vestidas[slot] != nova)
		{
			vestidas[slot] = nova;
			Persistir(pl);
			ReapresentarAparencia(pl);
		}
		Avisar(pl, "Cores da peça salvas.");
	}

	// (2026-12-20, o pedido 466) Pintar mantem a forma em uso. A lista da mensagem so confere os desenhos do proprio jogador.
	private void TrocarCoresFrost466(ServerPlayer pl, string arg)
	{
		if (!EhJogador(pl) || !Jandirus.Core.Races.FormasDeFrost.EhFrost(pl.Race) || !Jandirus.Core.Races.FormasDeFrost.EhFrost(pl.Ficha.Race)
			|| CorpoEmprestado417(pl) || pl.LookDeFusao != null || DisfarceDe(pl) != null || EmCena(pl) || RecusaOComandoDeCorpo(pl))
		{
			Avisar(pl, "As cores só podem ser alteradas no seu próprio corpo de Frost Demon.");
			return;
		}
		if (pl.Visual.FormasDeFrost.Count != Jandirus.Core.Races.FormasDeFrost.DegrausDe(pl.Ficha.Class).Length
			|| Protocol.LerPaletaFrost466(arg, pl.Visual) is not { } novas)
		{
			Avisar(pl, "Paleta de Frost Demon inválida. Reabra o painel de cores.");
			return;
		}
		if (Protocol.PaletaFrost466(pl.Visual) != arg)
		{
			pl.Visual.CopiarCoresFrost466(novas);
			pl.LookDoMajin?.CopiarCoresFrost466(novas);
			Persistir(pl);
			ReapresentarAparencia(pl);
		}
		Avisar(pl, "Cores do Frost Demon salvas.");
	}

	// (2026-12-22, o pedido 481) As familias do corpo novo, com os mesmos portoes do Frost. A folha conferida e a da ficha, e nao a que a tela diz.
	private void TrocarCoresDoCorpo481(ServerPlayer pl, string arg)
	{
		if (!EhJogador(pl) || _visual == null || CorpoEmprestado417(pl) || pl.LookDeFusao != null || DisfarceDe(pl) != null || EmCena(pl)
			|| RecusaOComandoDeCorpo(pl)
			|| Jandirus.Core.Appearance.PaletaCorpo481.Da(_visual.FolhaDeRepouso481(pl.Visual, pl.Race, pl.Genero)) is not { } folha)
		{
			Avisar(pl, "As cores só podem ser alteradas no seu próprio corpo.");
			return;
		}
		if (Protocol.LerCoresDoCorpo481(arg, folha) is not { } novas)
		{
			Avisar(pl, "O corpo mudou. Reabra o painel de cores.");
			return;
		}
		if (Protocol.CoresDoCorpo481(pl.Visual, folha) != arg)
		{
			for (int casa = 0; casa < novas.Length; casa++)
			{
				if (!folha.Pinta(casa)) continue;   // a familia que este corpo nao tem continua guardada pra forma que a tem
				pl.Visual.PintarCorpo481(casa, novas[casa]);
				pl.LookDoMajin?.PintarCorpo481(casa, novas[casa]);
			}
			Persistir(pl);
			ReapresentarAparencia(pl);
		}
		Avisar(pl, "Cores do corpo salvas.");
	}

	// (2026-12-18, o pedido 448) A mensagem nao escolhe corpo, identidade, forma ativa nem roupa. Aplica todas as cores ou nenhuma.
	private void TrocarCoresBio448(ServerPlayer pl, string arg)
	{
		if (!EhJogador(pl) || !Jandirus.Core.Races.BioAndroids.EhBio(pl.Race) || !Jandirus.Core.Races.SangueDoBio.EhBio(pl.Ficha)
			|| CorpoEmprestado417(pl) || pl.LookDeFusao != null || DisfarceDe(pl) != null || EmCena(pl) || RecusaOComandoDeCorpo(pl))
		{
			Avisar(pl, "As cores só podem ser alteradas no seu próprio corpo de Bio-Androide.");
			return;
		}
		if (Protocol.LerPaletaBio448(arg) is not { } novas)
		{
			Avisar(pl, "Paleta de Bio-Androide inválida.");
			return;
		}
		if (Protocol.PaletaBio448(pl.Visual) != arg)
		{
			pl.Visual.CopiarCoresBio448(novas);
			pl.LookDoMajin?.CopiarCoresBio448(novas);
			Persistir(pl);
			ReapresentarAparencia(pl);
		}
		Avisar(pl, "Cores do Bio-Androide salvas.");
	}

	/// <summary>
	/// O canal unico. Comando + argumento.
	/// </summary>
	private void Verbo(ServerPlayer pl, string cmd, string arg)
	{
		// (2026-12-17, o pedido 422) A plateia nao participa do duelo.
		if (Assiste422(pl) && cmd != Jandirus.Core.Tech.Interacoes.VerboDaSaida422) return;
		if (RecusarDeQuemSoAssiste(pl, cmd, arg)) return;   // (2026-12-24, o pedido 483) o hospede do Neo Tuffle -- ver `GameServer.NeoTuffle.cs`
		// (2026-10-19) AO LEME NAO SE USA PODER, e alguns poderes viajam por este canal (a tecla de uma forma, o gatilho da arma, o
		// Materializar, a Genkidama, as ordens das copias): a lista e o portao moram em `GameServer.Leme.cs`.
		if (NaLiga412(pl) && cmd != "mundo412" && (ContagemLiga412(pl) || Artes412(pl) || cmd != "forma")) return;
		if (VerboDePoder(cmd) && RecusarAoLeme(pl)) return;

		// O BANCO ANTES DO RESTO. Sao tres comandos com prefixo proprio e uma guarda so (estar
		// perto de um caixa), entao eles moram num arquivo separado -- ver GameServer.Banco.cs.
		if (cmd == "mundo412") { Mundo412(pl, arg); return; }
		if (cmd == "rota417") { RumoDaCarta417(pl, arg); return; }
		if (cmd == "lab_cores") { CoresDoLaboratorio467(pl, arg); return; }
		if (cmd == "bio_cores") { TrocarCoresBio448(pl, arg); return; }
		if (cmd == "frost_cores") { TrocarCoresFrost466(pl, arg); return; }
		if (cmd == "corpo_cores") { TrocarCoresDoCorpo481(pl, arg); return; }
		if (cmd == "roupa_cores") { TrocarCoresRoupa470(pl, arg); return; }
		if (ComandoDeBanco(pl, cmd, arg)) return;
		// (2026-11-26, o pedido 257) O COMANDO DE ADMIN QUE MORA FORA DO FUNIL (os `trn_*` de admin, o `sdb_reset`) deixa o rastro dos
		// outros -- o `admin.log` e o aviso que so os outros admins leem --, DEPOIS de rodar, como no funil. Quais sao, diz a tabela
		// (`ComandosDeAdmin.ForaDoFunil`); ate aqui eles nao deixavam rastro nenhum. A agenda dos torneios sem argumento so consulta, e
		// fica de fora como as consultas do funil.
		bool deAdminDeFora = ComandosDeAdmin.ForaDoFunil(cmd) && EhAdmin(pl) && !(cmd == "trn_agenda" && arg.Trim().Length == 0);
		if (ComandoDeTorneio(pl, cmd, arg))
		{
			if (deAdminDeFora) RastroDeAdmin(pl, cmd, arg);
			return;
		}

		// OS QUATRO VERBOS DE FIXTURE DA BANCADA DO EMBARQUE, e so com a flag: sem ela este `if` e
		// falso antes de olhar o `cmd`, e um cliente mexido que os mande num servidor de verdade cai
		// em "comando desconhecido" como qualquer outra palavra inventada. Ver
		// GameServer.EmbarqueTeste.cs.
		if (_embarqueDeTeste && ComandoDaBancadaDeEmbarque(pl, cmd, arg)) return;

		if (ComandoDeInteracao(pl, cmd, arg)) return;
		if (ComandoDeItem(pl, cmd, arg)) return;
		if (ComandoDeArma(pl, cmd)) return;         // (v0.2.1) o gatilho de tecla das armas de fogo -- ver GameServer.Armas.cs
		if (ComandoDeRadio(pl, cmd, arg)) return;   // a frequencia do radio do scouter -- ver GameServer.Radio.cs

		// O CONVIVIO: conhecidos, amizade, rivais e relacoes. Arquivo proprio pelo mesmo motivo do
		// banco -- e um sistema inteiro com regras proprias, e nao meia duzia de `case`.
		if (ComandoDeConvivio(pl, cmd, arg)) return;
		if (ComandoDeAlunos(pl, cmd, arg)) return;   // a aba Alunos/Mestre: o pedido do painel e os dois gestos do cartao de um aluno -- ver GameServer.Alunos.cs
		if (ComandoDeAliados(pl, cmd, arg)) return;   // (2026-10-21) a amizade com os habitantes (tecla E) e as ordens da aba Allies -- ver GameServer.Amizade.cs

		// A CRIACAO DE TECNICAS DE KI. Arquivo proprio, e prefixo `ca_` proprio, pela mesma razao do
		// banco: sao dez comandos com um estado compartilhado (a mesa aberta) -- ver
		// `GameServer.Customizadas.cs`.
		if (ComandoDeTecnicaCustomizada(pl, cmd, arg)) return;
		if (ComandoDeMoedaDeObra(pl, cmd, arg)) return;   // com o que se paga a obra de base -- ver GameServer.CustoDeObra.cs

		// A CONQUISTA DE PLANETAS: prefixo `conq_`, dois arquivos proprios (o livro dos dominios e a
		// invasao). Mesma razao do banco e das tecnicas -- e um sistema com estado compartilhado
		// (dominios vivos, invasoes em andamento, canais de arranque) e nao meia duzia de `case`.
		if (ComandoDeConquista(pl, cmd, arg)) return;

		// O BATISMO DE PLANETAS: prefixo `planeta_`. Logo depois da conquista porque le o livro dela (quem
		// domina e quem da o nome) -- ver `GameServer.Batismo.cs`.
		if (ComandoDeBatismo(pl, cmd, arg)) return;
		if (ComandoDeSaque(pl, cmd, arg)) return;
		if (ComandoDoChao(pl, cmd, arg)) return;   // largar a carteira e pegar do chao -- ver GameServer.Chao.cs
		if (ComandoDeMaterializar(pl, cmd, arg)) return;   // a escolha da tela do Materializar -- ver GameServer.Tecnicas.G15.cs

		// O REFUGIO: para onde vai quem ficou sem planeta natal, e a escolha entre o dominio
		// conquistado e a vizinhanca de casa. Vem LOGO DEPOIS da conquista porque escreve no mesmo
		// campo que ela (`Dominio.EhOSpawn`) -- ver `GameServer.Refugio.cs`.
		if (ComandoDeRefugio(pl, cmd, arg)) return;

		// AS ESFERAS DO DRAGAO: prefixo `db_`, e as SUPER com prefixo `sdb_`. Dois arquivos proprios
		// pela mesma razao do banco e da conquista -- sao dois sistemas com estado compartilhado
		// (sets, esferas espalhadas, invocacoes de um lado; claims e canais de disputa do outro) e
		// nao meia duzia de `case`. Sao DOIS e nao um porque no original tambem sao: a esfera comum
		// se carrega na mao, a Super tem o tamanho de um planetoide e se reivindica parado.
		if (ComandoDeEsferas(pl, cmd, arg)) return;
		if (ComandoDeSuperEsferas(pl, cmd, arg))
		{
			if (deAdminDeFora) RastroDeAdmin(pl, cmd, arg);
			return;
		}

		// AS PORTAS DOS CARGOS: prefixo `cargo_`, arquivo proprio (`GameServer.CargoPortas.cs` e
		// `GameServer.CargoDuelo.cs`) pela mesma razao do banco -- nomeacao, sucessao e duelo formal
		// sao um sistema com estado compartilhado (tronos, convites, linha de sucessao, o relogio do
		// titulo) e nao meia duzia de `case`.
		if (ComandoDeCargo(pl, cmd, arg)) return;
		if (ComandoDosServicosDoAlem(pl, cmd, arg)) return;   // (2026-10-19) os servicos do Outro Mundo: pedir, entregar, desistir -- ver GameServer.ServicosDoAlem.cs
		if (ComandoDaPatrulha(pl, cmd, arg)) return;   // (2026-10-31, o pedido 198) denunciar, entregar o procurado, a ficha e o jornal -- ver GameServer.PatrulhaGalactica.cs
		// AS ORDENS DAS COPIAS DO SPLIT FORM E A RESPOSTA A GENKIDAMA (lote G12).
		if (ComandoG12(pl, cmd, arg)) return;
		if (ComandoDeTreinoFocado(pl, cmd, arg)) return;   // o treino focado e a meditacao focada -- ver GameServer.TreinoFocado.cs

		switch (cmd)
		{
			// ---------------------------------------------------------- todos
			case "sessao_nova": VerboSessao(pl, nova: true); break;
			case "sessao_ver": VerboSessao(pl, nova: false); break;
			case "quem": VerboQuem(pl); break;
			case "morrer": MorrerDeProposito(pl); break;   // (2026-10-27) o pedido 124d: o botao Morrer do menu P > Other -- ver GameServer.SnakeWay.cs

			// ACORDAR DA MEDITACAO PROFUNDA -- o botao do HUD e a tecla de meditar dentro da mente. Por AQUI
			// e nao pelo canal de habilidades: aquele e barrado pro corpo possuido e pra espera do torneio,
			// e esta saida tem que funcionar sempre. Ver `SairDoTranse`.
			case "mente_sair": SairDoTranse(pl); break;
			// (2026-10-21) a forma escolhida na lista da mente. Ver GameServer.MenteChefe.cs.
			case Jandirus.Core.Npc.EtapasDaMente.Verbo: EscolherEtapaDaLembranca(pl, arg); break;

			// O PROGRESSO DAS SKILLS -- o `Check_Skill_Stats` do original. Ver `VerProgressoDasSkills`.
			case "skills_progresso": VerProgressoDasSkills(pl); break;

			// LIMPAR BUFFS -- o `Clear_Buffs` do original. Existe porque buff preso e um estado que
			// o jogador nao tem como desfazer sozinho, e o motor de buffs ja sabe derrubar tudo.
			case "limpar_buffs":
				DerrubarBuffs(pl);
				Avisar(pl, "voce sacode os efeitos de cima.");
				break;

			// OS CARGOS. O canal `C2S.Cargo` ja fazia as duas coisas (lista com chave vazia,
			// reivindicacao com chave) -- o que faltava era um BOTAO. Sem ele o sistema inteiro de
			// ranks so era alcancavel por quem soubesse que existia.
			case "cargos": MandarCargos(pl); break;

			// A FICHA MORAL. Ela nasce junto com o karma ter finalmente PRODUTORES (ver
			// `GameServer.Karma.cs`): um eixo que decide nove cargos, que nao aparece em barra
			// nenhuma e que so se mexe em combate precisa de um lugar onde a pessoa possa olha-lo.
			// No original nao ha este verb -- o numero so aparece nas falas do Enma e do Sr. Kaioh,
			// e quem nunca morreu joga o jogo inteiro sem saber que o eixo existe.
			case "karma": VerboVerKarma(pl); break;

			// A ESCOLHA UNICA DE UMA SKILL -- `skill_escolha <typepath> <casa>`.
			//
			// ============================ POR QUE ISTO E UM VERBO E NAO UM OPCODE ============================
			// O DM pergunta com um `input()` NA HORA de aprender (`meta.dm:105`) e guarda a resposta
			// no datum. Aqui a pergunta nao pode viajar no `C2S.Aprender`: ele carrega um typepath e
			// mais nada, e o jogador tem que poder responder DEPOIS -- inclusive num relog em que a
			// skill ja esta no livro e a escolha ainda nao foi feita.
			//
			// O `C2S.Verbo` ja existe pra exatamente isto: comando + argumento, "verb novo e uma
			// linha no switch e o contrato de rede nao muda". Uma skill no jogo inteiro usa este
			// canal; abrir um opcode pra ela seria caro e nao ficaria mais claro.
			// ==============================================================================================
			case "skill_escolha": VerboEscolhaDeSkill(pl, arg); break;

			// ESQUECER UMA SKILL, com o encolhimento da arvore -- o modo FORGET da janela do DM (`attemptforget`
			// -> `refund` -> `treeshrink`), SEM o reembolso desde 2026-12-09 (o pedido 357: os Marcos so voltam
			// pelo desejo de resetar as skills). Mesmo canal e mesmo argumento da escolha unica, pelo mesmo
			// motivo. Ver `VerboEsquecerSkill`.
			case "skill_esquecer": VerboEsquecerSkill(pl, arg); break;

			// ============================ A TECLA DE UMA FORMA -- `forma <id>` ============================
			// O jogador ligou uma tecla a uma transformacao (ver `Client/TelaDeTeclas.cs`). Ate aqui
			// nao havia como PEDIR uma forma: o duplo toque no C manda uma direcao (`C2S.Transformar`
			// carrega um bool) e o servidor escolhe o degrau mais forte que couber.
			//
			// **NAO ABRIU OPCODE**, e isso e a metade da decisao. `C2S.Verbo` ja e comando + argumento
			// e ja atravessa o jogo inteiro; um opcode novo pra carregar um id de texto seria contrato
			// de rede novo pra nao ganhar nada. A outra metade e onde ele cai: `TransformarPara` passa
			// pelo `EstadoDeForma.Avaliar` como qualquer subida, com as recusas valendo e a frase que a
			// tecla C diria -- ver o cabecalho dela.
			//
			// FORA DO PREFIXO `admin_` de proposito: e comando de JOGADOR. O `admin_forma` existe e faz
			// outra coisa -- ele ignora os requisitos, porque serve pra testar as formas trancadas
			// (`GameServer.Admin.cs`). Uma tecla que caisse nele seria um atalho que pula o portao.
			// ==========================================================================================
			// (o possuido nao passa: `RecusarFormaSemAsRedeas`, `GameServer.Validacoes.cs`)
			// (2026-11-29, o pedido 267) E NO MEIO DA CENA DE TRANSFORMACAO A TECLA DE FORMA NAO FAZ NADA, seja qual for a forma pedida -- outra,
			// a mesma, a base --, e sem frase nenhuma: o dono, perguntado o que o C duplo e a tecla de forma deviam fazer ali, *"Ignorar,
			// como o X"*. (Quem perdeu as redeas continua ouvindo a recusa de cima, como antes.) Ver `NoMeioDaTransformacao`.
			// MEDIDO ANTES (2026-11-29, a sonda do pedido 266, duas corridas de cada): na cena curta do Super Saiyajin, a tecla do Super
			// Saiyajin 2 com 50% de maestria ou mais (que entra sem cena) ZERAVA a tranca da cena em curso -- o corpo solto no servidor aos
			// 1,5 s e o boneco preso na tela ate os 10 s, pra terminar com o cabelo do Super Saiyajin e o servidor no Super Saiyajin 2; e
			// na cena curta do Super Saiyajin 2 a tecla do Super Saiyajin (com ele em 50% de maestria ou mais) DESCIA a forma sem passar
			// pela tecla X -- o servidor no Super Saiyajin e o boneco com o cabelo e as faiscas do Super Saiyajin 2.
			// E NAS REGUAS NOVAS, no jogo de antes: (2026-11-29, as rodadas `va1` e `va2`, duas corridas de cada, iguais) -- na bancada,
			// aos 2 s da cena curta do Super Saiyajin a tecla do Super Saiyajin 2 entrava nele e a tranca ia dos 8 s que restavam a zero, a da
			// mesma forma respondia "voce ja esta em Super Saiyajin." e o `forma base` voltava ao normal; aos 2 s da cena curta do Super
			// Saiyajin 2 a tecla do Super Saiyajin descia pra ele, e a tranca ia de 4 s a zero. No robo, um segundo e meio depois da tecla o
			// servidor estava na outra forma e fora de cena, com a cena ainda correndo no boneco.
			// (2026-11-29, o pedido 268) "sem frase nenhuma" deixou de valer: o primeiro gesto de forma ignorado de cada cena -- esta tecla,
			// o C duplo ou o X -- avisa (o dono: *"Mostrar a frase"*); ver `IgnoradoPelaTransformacao`. A ORDEM DO `&&` PASSOU A IMPORTAR:
			// as redeas primeiro -- quem nao manda no corpo ouve a recusa de sempre e nao gasta o aviso da cena.
			case "forma": if (!RecusarFormaSemAsRedeas(pl) && !IgnoradoPelaTransformacao(pl)) TransformarPara(pl, arg); break;

			// OS GRAUS DO SSJ NO CAMINHO DA TECLA C -- liga, desliga e conta em que pe ficou. Mora
			// junto do `knockback` la embaixo por parentesco: os dois sao preferencia de JOGADOR
			// sobre uma mecanica que ja existe, e nenhum dos dois muda o que e permitido. A
			// diferenca e que este PERSISTE (ver `VerboGrades`) -- o knockback nasce ligado a cada
			// sessao porque atrapalhar o treino do parceiro e temporario; por onde a sua escada
			// sobe, nao.
			case "graus": VerboGrades(pl); break;
			// (2026-10-23) a familia do C duplo -- as formas divinas primeiro, ou as mortais; o irmao do `graus`. Ver `VerboFamiliaDoC`.
			case "divinas_c": VerboFamiliaDoC(pl); break;
			// (2026-10-29, o pedido 153) e o Potential Unleashed dentro ou fora do C duplo. Ver `VerboMisticoNoC`.
			case "mistico_c": VerboMisticoNoC(pl); break;

			// (2026-10-19) OS CORPOS DAS FORMAS DO FROST DEMON, RE-ESCOLHIDOS EM JOGO -- o `Icer_Form_Settings` do DM. Ver
			// `GameServer.Frost.ComandoDasFormasDoFrost`: quem confere a raca e a lista e ele.
			case "formas_frost": ComandoDasFormasDoFrost(pl, arg); break;

			// A ASSINATURA DO UNIVERSO PELA PONTA DO SERVIDOR -- ver GameServer.Universo.cs.
			//
			// FORA DA FAIXA DE ADMIN de proposito: ela nao revela nada que o cliente ja nao tenha
			// (a seed chega no login, e o universo e funcao pura dela). O que ela faz e deixar o
			// cliente COMPARAR a enumeracao dele com a do servidor -- que e a regra 0.2 virando
			// checagem em vez de promessa. O teto do tamanho da regiao mora la.
			case "universo_assinatura": VerboAssinaturaDoUniverso(pl, arg); break;

			// KNOCKBACK LIGADO/DESLIGADO -- o `knockbackon` do original, que existe justamente pra
			// treinar com alguem sem arremessar o parceiro pra longe a cada golpe.
			case "knockback":
				pl.Knockback = !pl.Knockback;
				Avisar(pl, pl.Knockback ? "seus golpes voltam a arremessar." : "seus golpes param de arremessar.");
				break;

			// ============================ O `Goto Spawn` SAIU DAQUI -- DECISAO DO DONO ============================
			// Ele era `case "spawn"` e mandava QUALQUER jogador pro proprio berco (`MandarProBerco`).
			// O dono mandou tira-lo das maos do jogador e deixa-lo so pra admin, e o motivo e a Sala
			// do Tempo: a regra 13.6c diz que a sala **prende** quem passa dos 50 minutos, e a porta
			// e a passagem ja recusavam o preso -- mas este verb teleportava sem perguntar nada a
			// ninguem. Enquanto ele existisse pro jogador, a tranca era decorativa: bastava apertar
			// um botao do menu "Other" pra sair andando de dentro da prisao.
			//
			// **NAO HA `case "spawn"` NENHUM MAIS.** Ele nasceu de novo como `admin_spawn`
			// (`GameServer.Admin.cs`), que cai no funil de admin logo abaixo -- e o funil e o unico
			// lugar do jogo que confere `EhAdmin`. Um cliente mexido que mande "spawn" cai no
			// `default`, nao comeca com `admin_`, e nao acontece nada.
			//
			// A SAIDA DE EMERGENCIA DO JOGADOR (o motivo de o `Goto_Spawn` existir no DM -- ficar
			// preso em geometria quebrada) passou a ser pedir a um admin. E o preco de a prisao da
			// Sala ser de verdade; ver `GameServer.SalaDoTempo.cs`.
			// ==================================================================================================

			// ---------------------------------------------------------- so admin
			// A CONFERENCIA E AQUI, e num lugar so. O cliente esconde a aba de quem nao e admin,
			// mas esconder botao nao e permissao -- um cliente modificado manda o pacote do mesmo
			// jeito. Os comandos moram em `GameServer.Admin.cs`; o que este arquivo garante e que
			// NENHUM deles seja alcancado sem a conferencia acima.
			default:
				if (!cmd.StartsWith("admin_", StringComparison.Ordinal)) break;
				if (!EhAdmin(pl)) { Avisar(pl, "isso e coisa de administrador."); break; }
				if (!VerboDeAdmin(pl, cmd, arg)) Avisar(pl, "esse comando de administrador nao existe.");
				break;
		}
	}
}
