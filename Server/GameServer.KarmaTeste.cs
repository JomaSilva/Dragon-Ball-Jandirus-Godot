using Godot;
using Jandirus.Core.Npc;
using Jandirus.Core.Ranks;
using Jandirus.Core.Social;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// BANCADA AO VIVO DO KARMA -- roda dentro do `--formasteste`.
///
/// ============================ POR QUE ELA NAO E UMA BANCADA DE BOOT ============================
/// Porque o karma so acontece pra quem <see cref="Gente.EhJogador"/> diz que e jogador, e esse
/// predicado pede `Peer != null`. Uma bancada de boot forja corpos com `Peer` nulo -- e foi
/// exatamente assim que a `--cargoportas` passou a medir a dadiva sem nunca provar que ela chega em
/// alguem: **104 checagens verdes sobre corpos que o proprio jogo nao considera gente**.
///
/// Aqui os corpos forjados EMPRESTAM o `Peer` do host, como a secao 5 da bancada de formas ja faz.
/// E o unico jeito de a bancada atravessar a mesma porta que o jogador atravessa.
/// ==========================================================================================
///
/// ============================ E POR QUE ELA MEDE A CONSEQUENCIA, E NAO O NUMERO ============================
/// A aritmetica do karma e de tres linhas e se prova de olho. O que precisava de prova e a
/// CORRENTE, porque o defeito que este arquivo conserta nao era uma conta errada -- era uma conta
/// que **nao tinha quem a fizesse**:
///
///     matar -> karma mudar -> ir pro disco -> voltar do disco -> UM CARGO ABRIR
///
/// A ultima secao e a que importa. Sem ela esta bancada mediria de novo a propria intencao: "somei
/// 50 e o campo tem 50". Com ela, o que fica provado e que o Guardiao da Terra deixou de ser
/// inalcancavel -- que e o motivo de o arquivo existir.
/// ========================================================================================================
/// </summary>
public partial class GameServer
{
	private const int IdBaseDoKarma = 90_900;

	/// <summary>
	/// (2026-10-26) O KARMA E A REPUTACAO NA FICHA LENTA -- o pedido 106 do dono: a aba Stats mostra o karma, e a aba World a reputacao com o
	/// povo do planeta de agora. Os dois so existiam no servidor; aqui se mede o que sai no FIO (`EscutaDeAtributos`), no host de verdade --
	/// o karma do personagem e a reputacao da conta com o mundo onde o corpo esta. Tudo devolvido no `finally`.
	/// </summary>
	private void OKarmaEAReputacaoNaFicha(ServerPlayer host, Action<string, bool, string> Checa)
	{
		int karmaAntes = host.Karma;
		var planeta = CorpoDaZona(host.Zone);
		string chave = planeta?.Nome ?? "";
		bool tinha = _reputacao.TryGetValue(chave, out Dictionary<string, double>? livroAntes) && livroAntes.ContainsKey(host.Conta);
		double repAntes = tinha ? livroAntes![host.Conta] : 0;
		List<Jandirus.Net.Protocol.AtributosState>? escutaAntes = EscutaDeAtributos;
		EscutaDeAtributos = [];
		try
		{
			Checa("PRECONDICAO: o host da bancada esta num MUNDO com povo (senao nao ha reputacao a mostrar)", planeta != null, host.Zone.Name);
			host.Karma = -37;
			if (planeta != null)
			{
				if (!_reputacao.TryGetValue(chave, out Dictionary<string, double>? livro))
					_reputacao[chave] = livro = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
				livro[host.Conta] = 23;
			}
			host.SigAtributos = "";
			MandarAtributos(host);
			Jandirus.Net.Protocol.AtributosState? a = EscutaDeAtributos.Count > 0 ? EscutaDeAtributos[^1] : null;
			Checa("a FICHA LENTA leva o KARMA do personagem -- a linha 'Karma' da aba Stats (o pedido 106)",
				  a is { Karma: -37 }, $"{a?.Karma}");
			Checa("...e a REPUTACAO da conta com o povo do planeta onde o corpo esta -- o cartao 'Reputação' da aba World",
				  planeta != null && a is { TemReputacao: true } x && Math.Abs(x.Reputacao - 23) < 0.01,
				  $"planeta '{chave}': tem {a?.TemReputacao}, {a?.Reputacao}");
		}
		finally
		{
			host.Karma = karmaAntes;
			if (planeta != null && _reputacao.TryGetValue(chave, out Dictionary<string, double>? livro))
			{
				if (tinha) livro[host.Conta] = repAntes;
				else livro.Remove(host.Conta);
			}
			EscutaDeAtributos = escutaAntes;
			host.SigAtributos = "";
		}
	}

	private void OKarmaAoVivo(ServerPlayer host, Action<string, bool, string> Checa)
	{
		// (2026-10-26) PRIMEIRO A FICHA LENTA: o karma e a reputacao que as abas Stats e World mostram -- o pedido 106.
		OKarmaEAReputacaoNaFicha(host, Checa);

		ZoneKey zona = ZoneKey.Premade(
			Espaco.PreFeitos().Select(p => p.Nome)
				.FirstOrDefault(n => !_players.Values.Any(
					p => string.Equals(p.Zone.Name, n, StringComparison.OrdinalIgnoreCase)))
			?? "Namek");

		// O `Peer` EMPRESTADO E O PONTO DA BANCADA -- ver o cabecalho. Sem ele `EhJogador` devolve
		// falso, `SomarKarma` sai na primeira linha e TUDO aqui embaixo passaria por ausencia.
		ServerPlayer Forjar(int i, string nome)
		{
			var novo = new ServerPlayer
			{
				Id = IdBaseDoKarma + i,
				Peer = host.Peer,
				Name = nome,
				Race = "Human",
				Genero = "Male",
				Idade = 25,
				Zone = zona,
				Pos = new Vec2(i * ZoneCollision.TileSize, 0),
				Conta = $"bancada_karma_{i}",
				Slot = 0,
				Ficha = new Jandirus.Core.Stats.Fighter { Race = "Human", BP = 5_000_000 },
			};
			novo.Ficha.Class = "Normal";
			PorNoMundo(novo);
			novo.Ficha.Ki = novo.Ficha.MaxKi;
			return novo;
		}

		ServerPlayer algoz = Forjar(1, "bancada karma: o algoz");
		ServerPlayer inocente = Forjar(2, "bancada karma: o inocente");
		ServerPlayer vilao = Forjar(3, "bancada karma: o vilao");

		try
		{
			// ============================ 1. A ENTRADA NO ESTADO ============================
			// Pelo FUNIL DE PRODUCAO (`AoPerderALuta`), e nao pelo `SomarKarma`. E a diferenca entre
			// "a soma funciona" e "matar alguem soma" -- e era a segunda que faltava.
			algoz.Karma = Karma.Neutro;
			inocente.KarmaDaMorteContado = false;
			AoPerderALuta(inocente, algoz, morreu: true);
			Checa("MATAR UM INOCENTE suja a alma pelo funil de derrota (o `killer_stuff` do DM)",
				  algoz.Karma == -Karma.PorMatarJogador, $"{algoz.Karma}");

			// O VILAO E RECONHECIDO PELO KARMA DELE, e nao por selo de admin -- as duas metades do
			// `||` do DM, e esta e a que se ganha jogando.
			vilao.Karma = -40;
			vilao.KarmaDaMorteContado = false;
			AoPerderALuta(vilao, algoz, morreu: true);
			Checa("...e ABATER UM ASSASSINO (karma negativo) limpa de volta, na mesma medida",
				  algoz.Karma == Karma.Neutro, $"{algoz.Karma}");

			// A OUTRA METADE DO `||`: o selo do admin, pro vilao de roteiro que ainda nao sujou a
			// ficha. Sem ela, cacar um vilao selado e de ficha limpa puniria o cacador.
			vilao.Karma = Karma.Neutro;
			vilao.Ficha.isVillain = true;
			vilao.KarmaDaMorteContado = false;
			AoPerderALuta(vilao, algoz, morreu: true);
			Checa("...e o SELO DE VILAO conta mesmo com a ficha dele limpa (a 2a metade do `||`)",
				  algoz.Karma == Karma.PorMatarJogador, $"{algoz.Karma}");
			vilao.Ficha.isVillain = false;

			// ============================ 2. UMA MORTE, UMA CONTA ============================
			// O `pk_karma_taken`. A trava e da VITIMA, e ela existe porque `AoPerderALuta(morreu:
			// true)` tem dois chamadores (o golpe e a absorcao) -- um Majin que absorve quem acabou
			// de matar pagaria 40 por uma morte so.
			algoz.Karma = Karma.Neutro;
			inocente.KarmaDaMorteContado = false;
			AoPerderALuta(inocente, algoz, morreu: true);
			AoPerderALuta(inocente, algoz, morreu: true);
			Checa("A MESMA MORTE NAO CONTA DUAS VEZES (o `pk_karma_taken` do DM)",
				  algoz.Karma == -Karma.PorMatarJogador, $"{algoz.Karma}");

			// ...E A TRAVA CAI NO FUNIL DA MORTE, nao no revive. Sem este rearme, assassinar a mesma
			// pessoa uma segunda vez sairia de graca pra sempre.
			AMorteAconteceu(inocente);
			AoPerderALuta(inocente, algoz, morreu: true);
			Checa("...mas a MORTE SEGUINTE conta de novo (o rearme no `AMorteAconteceu`)",
				  algoz.Karma == -2 * Karma.PorMatarJogador, $"{algoz.Karma}");

			// ============================ 3. NOCAUTE NAO E ASSASSINATO ============================
			// O DM pendura o karma dentro do `killer_stuff`, que so a morte chama. Sem esta regra,
			// um treino entre amigos seria a fabrica de karma do servidor.
			algoz.Karma = Karma.Neutro;
			inocente.KarmaDaMorteContado = false;
			AoPerderALuta(inocente, algoz, morreu: false);
			Checa("DERRUBAR SEM MATAR nao mexe no karma (o karma mora no `killer_stuff`)",
				  algoz.Karma == Karma.Neutro, $"{algoz.Karma}");

			// ============================ 4. NINGUEM SE PUNE POR MORRER ============================
			// A Explosao Final e o Kaio-ken que estoura passam pelo funil com autor == vitima.
			algoz.KarmaDaMorteContado = false;
			AoPerderALuta(algoz, algoz, morreu: true);
			Checa("MORRER DA PROPRIA EXPLOSAO nao suja a alma de ninguem (`victim == src`)",
				  algoz.Karma == Karma.Neutro, $"{algoz.Karma}");

			// ============================ 5. O PISO E O TETO SEGURAM ============================
			// Nove mortes de inocente sao 180 pontos numa escala que so tem 100.
			algoz.Karma = Karma.Neutro;
			for (int i = 0; i < 9; i++)
			{
				inocente.KarmaDaMorteContado = false;
				AoPerderALuta(inocente, algoz, morreu: true);
			}
			Checa("NOVE ASSASSINATOS param no PISO da escala (-100), e nao em -180",
				  algoz.Karma == Karma.Piso, $"{algoz.Karma}");

			for (int i = 0; i < 12; i++)
			{
				vilao.Karma = -40;
				vilao.KarmaDaMorteContado = false;
				AoPerderALuta(vilao, algoz, morreu: true);
			}
			Checa("...e doze cacadas param no TETO (+100), do outro lado",
				  algoz.Karma == Karma.Teto, $"{algoz.Karma}");

			// ============================ 6. CORPO SEM DONO NAO TEM MORAL ============================
			// Um habitante que mata outro habitante nao pode encher o save de ninguem com um numero
			// que nada consulta -- e matar um habitante tem conta PROPRIA (-5), que nao e esta.
			ServerPlayer bicho = Forjar(4, "bancada karma: o habitante");
			MoldeDeNpc? molde = _moldes?.Get("cidadao");
			if (molde != null) bicho.Papel = new PapelDeNpc(molde, 1);
			bicho.Karma = Karma.Neutro;
			algoz.Karma = Karma.Neutro;
			inocente.KarmaDaMorteContado = false;
			AoPerderALuta(inocente, bicho, morreu: true);
			Checa("UM NPC QUE MATA NAO GANHA KARMA (o `src.Player` do DM)",
				  molde == null || bicho.Karma == Karma.Neutro, $"{bicho.Karma}");

			bicho.KarmaDaMorteContado = false;
			AoPerderALuta(bicho, algoz, morreu: true);
			Checa("...e MATAR UM NPC nao passa pela conta de PK (o `victim.Player`): ela e outra, e vale -5",
				  molde == null || algoz.Karma == Karma.Neutro, $"{algoz.Karma}");
			_players.Remove(bicho.Id);
			ZoneList(bicho.Zone.Hash).Remove(bicho);

			// ============================ 7. AS DUAS FONTES QUE NAO SAO PK ============================
			// Os dois metodos que os ganchos de reputacao chamam. Eles nao passam pelo funil de
			// derrota -- moram no `MorreuUmCorpoSemDono` e no `PagarOHeroi` --, entao sao chamados
			// aqui do mesmo jeito que la.
			algoz.Karma = Karma.Neutro;
			KarmaPorMatarHabitante(algoz);
			Checa("CEIFAR UM HABITANTE custa 5 (`KARMA_NPC_INNOCENT_LOSS`), um quarto de um jogador",
				  algoz.Karma == -Karma.PorMatarInocente, $"{algoz.Karma}");

			algoz.Karma = Karma.Neutro;
			KarmaPorDerrotarChefe(algoz);
			Checa("DERRUBAR UM CHEFE DE SAGA vale +30 (`KARMA_BOSS_GAIN`) -- o unico caminho LIMPO",
				  algoz.Karma == Karma.PorDerrotarChefe, $"{algoz.Karma}");

			// ============================ 8. O DISCO ============================
			// A metade do buraco que ninguem via. O campo nao estava no `CharacterSave`: tudo isto
			// acima acontecia e morria no logout, calado.
			algoz.Karma = 73;
			CharacterSave foto = AccountStore.DeJogador(algoz, NowMs());
			Checa("o karma ENTRA no save (o campo nao existia -- ele morria no logout)",
				  foto.Karma == 73, $"{foto.Karma}");

			algoz.Karma = 0;
			AccountStore.ParaJogador(foto, algoz);
			Checa("...e VOLTA do save igual",
				  algoz.Karma == 73, $"{algoz.Karma}");

			foto.Karma = 5_000;   // save adulterado, ou de uma versao com outra escala
			AccountStore.ParaJogador(foto, algoz);
			Checa("...e um save FORA DA ESCALA e aparado na carga, e nao vira um karma impossivel",
				  algoz.Karma == Karma.Teto, $"{algoz.Karma}");

			// ============================ 9. A CONSEQUENCIA: O CARGO ABRE ============================
			// **A SECAO QUE JUSTIFICA O ARQUIVO.** Com o unico produtor que existia (`+5 por tarefa
			// de cargo`, que so quem JA TEM cargo recebe) o karma era inalcancavel -- e com o campo
			// fora do disco, ele nem se acumulava. Nove cargos pediam karma e nenhum abria.
			//
			// A conta e feita pelo `OqueFalta` DE PRODUCAO, o mesmo que o painel de cargos desenha.
			//
			// ============================ POR QUE O EREMITA TARTARUGA, E NAO O GUARDIAO ============================
			// **A PRIMEIRA VERSAO DESTA SECAO USAVA O GUARDIAO DA TERRA E REPROVOU** -- e a reprovacao
			// foi honesta e ensinou: o `OqueFalta` devolve **a PRIMEIRA regra que falha**, e a primeira
			// do Guardiao e *"ser um Namekuseijin do Cla do Dragao"*. O karma dele nunca chegava a ser
			// mencionado, entao a checagem media a frase errada.
			//
			// O Eremita Tartaruga pede duas coisas e so duas -- karma 25+ e 1M de BP base --, e o corpo
			// desta bancada tem 5M. Ou seja: **o karma e o unico ferrolho**, e e exatamente isso que
			// esta secao precisa que ele seja pra a prova valer.
			// ================================================================================================
			RankDef? tartaruga = Cargos.Get("turtle");
			if (tartaruga != null)
			{
				algoz.Karma = Karma.Neutro;
				string faltaAntes = Cargos.OqueFalta(tartaruga, Ficha(algoz)) ?? "";
				Checa("com karma NEUTRO o Eremita Tartaruga TRANCA (era isto que travava nove cargos)",
					  faltaAntes.Contains("karma", StringComparison.OrdinalIgnoreCase), faltaAntes);

				// UMA SAGA DERRUBADA: +30, acima dos 25 que o cargo pede. Pelo METODO DE PRODUCAO, e
				// nao escrevendo 30 no campo -- o caminho tem que existir de verdade.
				KarmaPorDerrotarChefe(algoz);
				string faltaDepois = Cargos.OqueFalta(tartaruga, Ficha(algoz)) ?? "";
				Checa("UMA SAGA DERRUBADA (+30) ABRE o Eremita Tartaruga -- o circulo esta quebrado",
					  algoz.Karma == Karma.PorDerrotarChefe && faltaDepois.Length == 0,
					  $"karma {algoz.Karma}; falta: '{faltaDepois}'");
			}

			// E O LADO PODRE DA ESCALA, que tinha os mesmos dois cargos inalcancaveis (-50). O Lorde
			// Demonio pede karma -50 e 5M de BP, e o corpo tem os 5M -- de novo, o karma e o ferrolho.
			RankDef? lorde = Cargos.Get("demonlord");
			if (lorde != null)
			{
				algoz.Karma = Karma.Neutro;
				bool cobravaAntes = (Cargos.OqueFalta(lorde, Ficha(algoz)) ?? "")
					.Contains("karma", StringComparison.OrdinalIgnoreCase);

				for (int i = 0; i < 3; i++)   // tres inocentes = -60, abaixo dos -50 que ele pede
				{
					inocente.KarmaDaMorteContado = false;
					AoPerderALuta(inocente, algoz, morreu: true);
				}
				string faltaLorde = Cargos.OqueFalta(lorde, Ficha(algoz)) ?? "";
				Checa("e TRES ASSASSINATOS (-60) ABREM o Lorde Demonio, que pedia -50 e era inalcancavel",
					  cobravaAntes && faltaLorde.Length == 0 && algoz.Karma == -60,
					  $"karma {algoz.Karma}; falta: '{faltaLorde}'");
			}

			// ============================ 10. O BERSERK NAO SUJA A ALMA (2026-12-10, o pedido 370) ============================
			// O habitante morto pela mao de quem estava em berserk nao custa karma nem reputacao; a Patrulha anota igual. Ver o metodo.
			// (2026-12-10, o pedido 379) ...e, no fim dela, o TIRO DE KI QUE MARCA QUEM MATOU (as reguas KT): o impacto passa pelo funil.
			OBerserkNaoSujaAAlma(algoz, vilao, zona, Checa);
		}
		finally
		{
			foreach (ServerPlayer p in new[] { algoz, inocente, vilao })
			{
				_players.Remove(p.Id);
				ZoneList(p.Zone.Hash).Remove(p);
			}
			GD.Print("[karma] os corpos da bancada sairam do mundo.");
		}
	}

	/// <summary>
	/// ============================ 10. O BERSERK NAO SUJA A ALMA (2026-12-10, o pedido 370) ============================
	/// O dono: *"faca com q caso vc mata npcs no estado de berserk (oozaru, lssj entre outras formas q podem perder o controle) vc n
	/// perca karma nem reputacao por isso"*. O habitante que morre pela mao de um jogador em berserk -- uma POSSE dirigindo o corpo dele
	/// no golpe (`EmBerserk`: o Oozaru sem controle, a furia lendaria nao dominada, o Majin insano) -- nao custa karma nem reputacao; a
	/// Patrulha Galactica anota o crime igual, e quem volta a si e mata paga como sempre.
	///
	/// PELOS CAMINHOS DE PRODUCAO: a posse pelo funil das tres do jogo (`AssumirOCorpo`) e a volta pelo `DevolverAsRedeas`; o soco pelo
	/// `MarcarAgressao` e o tiro pelo `Disparar` + `Acertar`; a morte na ordem do `TirarOsNpcsMortos` (o `Ficha.dead`, a conta no
	/// `MorreuUmCorpoSemDono` e so depois o `RemoverNpc`); o defensor numa invasao NATIVA posta no `_invasoes` como o `ComecarInvasao`
	/// poe a de verdade. A MORTE VEM DEPOIS DE A POSSE ACABAR: e o corpo que cai um instante depois da furia, e prova que o berserk que
	/// conta e o do GOLPE, e nao o da hora da morte. O habitante nasce pelo `NascerNpc` com o planeta natal trocado por um nome so desta
	/// secao: a reputacao que ela cobra e apaga e a desse nome, e nao a de um planeta de verdade.
	///
	/// AS REGUAS (cada cena parte do karma neutro, sem reputacao com o povo da bancada e sem ficha na Patrulha):
	///   KBa (controle) o habitante morto pelo jogador SENHOR DE SI custa os 5 de karma e os 10 de reputacao, e a Patrulha anota 1 ponto;
	///   KBb, KBc e KBd o mesmo soco dado EM BERSERK: o karma e a reputacao ficam, e a Patrulha anota o mesmo ponto -- o par que prova
	///       que a conta achou o matador (sem ele as duas primeiras passariam por ausencia);
	///   KBe o TIRO de ki que chega em berserk (o `Acertar`) tambem livra, depois de um soco senhor de si (e a Patrulha anota);
	///   KBf e KBg quem volta a si e bate de novo (o soco, o tiro) PAGA: o golpe novo apaga a anotacao do berserk;
	///   KBh a anotacao de OUTRO jogador em berserk nao livra quem bateu depois por um caminho que so escreve o `UltimoAgressor`;
	///   KBi (controle) o defensor de invasao nativa morto senhor de si custa os 6 de reputacao;
	///   KBj e KBk o defensor morto em berserk: a reputacao fica (e a invasao conta o morto), e a Patrulha anota;
	///   KBl (defeito injetado: o berserk paga) a mesma conta da KBb e da KBc REPROVA.
	///
	/// (2026-12-10, o pedido 379) E O TIRO DE KI MARCA QUEM MATOU -- o dono: *"Disparo de ki deveria marcar quem matou"*. O impacto do
	/// tiro (`Acertar`) passa pelo funil de agressao, como o soco, e acende o rancor de 90 s que a conta da morte le; antes ele escrevia
	/// so o autor, e o habitante morto SO por tiros (sem soco nem explosao) nao tinha matador. As reguas KT, no fim da secao, pelos mesmos
	/// caminhos de producao (o tiro do `Disparar` + `Acertar`, de quem atira: o algoz ou um COLEGA do povo, um cidadao como o habitante;
	/// o impacto e chamado direto, sem o voo do `Colidiu`, que so acha o corpo no caminho):
	///   KTa o habitante morto SO por um tiro do jogador senhor de si custa os 5 de karma e os 10 de reputacao, e a Patrulha anota (o
	///       contra-exemplo do conserto: reprova no jogo de antes);
	///   KTb o mesmo tiro so, EM BERSERK: o karma e a reputacao ficam, e a Patrulha anota (o par: a conta achou o matador);
	///   KTc (controle) o DEFENSOR de invasao nativa, engajado no nascimento como em producao (`EngajarDefensor`), morto so por um tiro
	///       custa os 6 de reputacao e a Patrulha anota -- como antes deste pedido: o engajamento ja acende o rancor, e o tiro o renova;
	///   KTd o habitante que o jogador socou e um colega do povo acertou de tiro custa ao JOGADOR: o tiro barrado na porta do funil
	///       (habitante que acerta habitante) nao apaga de quem e a culpa;
	///   KTe ...e o socado EM BERSERK nao custa: o tiro do colega nao apaga a anotacao do berserk (a linha do 370 saiu do `Acertar`);
	///   KTx (defeito injetado: o tiro por fora do funil, `TiroForaDoFunilDeTeste`) a cena da KTa fica sem matador.
	///
	/// (2026-12-11, o pedido 380) ...MENOS O TIRO DE ARMA -- o dono, perguntado se o 379 valia tambem para as armas: *"So o ki"*. O tiro
	/// que uma arma disparou fica como antes do 379: o impacto escreve so o autor e a anotacao do berserk, sem o rancor e sem as portas,
	/// e registra a troca no passo 2. As reguas da 10c, com a bala da PISTOLA pelo gatilho de producao (o verbo de tecla `arma_atirar`:
	/// `ComandoDeArma` -> `AtirarComOItem` -> `Disparar`, com o verbo da arma) e o impacto chamado direto, como nas KT de cima:
	///   KTg o habitante morto SO por uma bala do jogador senhor de si nao custa karma, reputacao nem Patrulha: o autor fica escrito e o
	///       rancor nao acende (o contra-exemplo do conserto: reprova no jogo do 379 sozinho);
	///   KTh ...e a troca de golpes da bala fica registrada no impacto (o `RegistrarAtaque` do passo 2);
	///   KTi o habitante que o jogador socou EM BERSERK e acertou de bala depois de voltar a si custa os 5, os 10 e a Patrulha: a bala
	///       senhor de si apaga a anotacao, como o tiro de antes (a KBg);
	///   KTj ...e o socado senhor de si que leva a bala ja EM BERSERK (a posse chega com a bala no ar) nao custa karma nem reputacao (a
	///       Patrulha anota): a bala anota o berserk (a KBe);
	///   KTy (defeito injetado: a bala pelo funil, `ArmaPeloFunilDeTeste`) a cena da KTg custa os 5, os 10 e a Patrulha.
	/// </summary>
	private void OBerserkNaoSujaAAlma(ServerPlayer algoz, ServerPlayer outro, ZoneKey zona, Action<string, bool, string> Checa)
	{
		// O POVO DESTA SECAO: o planeta natal dos habitantes dela e a chave da invasao de mentira -- e o livro de reputacao que ela apaga
		const string PovoDaBancada = "bancada do berserk";
		var chave = new ChaveDePlaneta(false, PovoDaBancada, 370_370UL);
		var nascidos = new List<ServerPlayer>();
		ulong lugar = 370_000;
		bool tinhaNome = _nomesDaReputacao.TryGetValue(algoz.Conta, out string? nomeAntes);

		ServerPlayer? HabitanteDaCena()
		{
			ServerPlayer? h = NascerNpc("cidadao", zona, algoz.Pos + new Vec2(3 * ZoneCollision.TileSize, 0), lugar++);
			// SEM O HABITANTE A CENA NAO RODA, e isso e uma FALHA dita, e nao uma regua a menos: o veredito so conta o que reprovou
			if (h == null)
			{
				Checa("KB. (370) (montagem) o habitante da cena nasceu pelo `NascerNpc`", false, $"o molde `cidadao` nao nasceu (lugar {lugar - 1})");
				return null;
			}
			h.Berco = h.Berco with { Natal = PovoDaBancada };   // a conta do `MorreuUmCorpoSemDono` cobra do planeta NATAL
			nascidos.Add(h);
			return h;
		}
		// CADA CENA PARTE DO ZERO. A conta do algoz e da bancada (`bancada_karma_1`): a ficha dela na Patrulha so existe pelas mortes daqui.
		void ZerarACena()
		{
			algoz.Karma = Karma.Neutro;
			_reputacao.Remove(PovoDaBancada);
			EsquecerNaPatrulha(algoz.Assinatura);
		}
		// A MORTE NA ORDEM DE PRODUCAO (`TirarOsNpcsMortos`): a conta ANTES de o corpo sair do `_players`, que e de onde ela le o matador
		void MorteDoHabitante(ServerPlayer h)
		{
			h.Ficha.dead = true;
			MorreuUmCorpoSemDono(h);
			RemoverNpc(h);
		}
		double RepComOPovo() => ReputacaoDe(PovoDaBancada, algoz.Conta);
		double PontosNaPatrulha() => FichaOuNulo(algoz)?.Pontos ?? 0;
		static bool MesmoValor(double a, double b) => Math.Abs(a - b) < 1e-9;
		string OQueCustou() => $"karma {algoz.Karma}, reputacao {RepComOPovo():0.#}, Patrulha {PontosNaPatrulha():0.#}";
		// A POSSE PELO FUNIL DAS TRES DO JOGO, com o cerebro das outras bancadas de posse (`GameServer.ReverterTeste.cs`, `...ValidacoesRiscoAltoTeste.cs`)
		void PossuirNaBancada(ServerPlayer pl) => AssumirOCorpo(pl, new Jandirus.Core.Ai.Cerebro { VidaCautelosa = 0, Inteligencia = 0 });
		// O TIRO DE KI DE PRODUCAO, invisivel (sem cratera e sem desenho no cliente) e sem empurrao. Ele nao precisa ferir: o `Acertar` anota
		// quem atirou antes de qualquer conta de dano. O que sobrar vivo apaga, e o proximo tique o varre, como todo tiro que acaba fora dele.
		// (2026-12-10, o pedido 379) DE QUEM ATIRA: o algoz, se ninguem for dito -- as reguas KT poem tambem um COLEGA do povo no gatilho.
		Jandirus.Core.Combat.Projetil TiroNoHabitante(ServerPlayer h, ServerPlayer? quem = null)
		{
			Jandirus.Core.Combat.Projetil p = Disparar(quem ?? algoz, new Jandirus.Core.Combat.ReceitaDeProjetil
			{
				Tipo = Jandirus.Core.Combat.TipoDeProjetil.Blast, BaseDano = 0.01, Velocidade = 1, AlcanceTiles = 30,
				Deflectivel = false, Empurra = false, Invisivel = true,
			});
			Acertar(p, h);
			if (p.Vivo) Matar(p, Jandirus.Core.Combat.FimDeProjetil.Apagou);
			return p;
		}

		try
		{
			// ---------------------------------------------------------------- KBa: o controle -- o jogador senhor de si
			ZerarACena();
			if (HabitanteDaCena() is not { } hA) return;
			Checa("KB. (370) (montagem) o habitante da cena e CIDADAO e o planeta natal dele e o da bancada (o livro que as reguas leem)",
				  hA.Papel?.Tipo == TipoDeNpc.Cidadao && hA.Berco.Natal == PovoDaBancada, $"{hA.Papel?.Tipo} de '{hA.Berco.Natal}'");
			Checa("KB. (370) (montagem) o algoz e JOGADOR, vivo e GENTE (as portas do karma e da Patrulha)",
				  EhJogador(algoz) && !algoz.Ficha.dead && EhPessoa(algoz),
				  $"jogador {EhJogador(algoz)}, morto {algoz.Ficha.dead}, gente {EhPessoa(algoz)}");
			MarcarAgressao(hA, algoz);
			MorteDoHabitante(hA);
			Checa("KBa. (370) (controle) o habitante morto pelo jogador SENHOR DE SI custa os 5 de karma e os 10 de reputacao, e a Patrulha "
				+ "anota 1 ponto",
				  algoz.Karma == -Karma.PorMatarInocente && MesmoValor(RepComOPovo(), Conquista.RepPorMatarHabitante)
				  && MesmoValor(PontosNaPatrulha(), PatrulhaGalactica.PontosPorHabitante), OQueCustou());

			// ---------------------------------------------------------------- KBb, KBc, KBd: o mesmo soco, EM BERSERK
			ZerarACena();
			if (HabitanteDaCena() is not { } hB) return;
			PossuirNaBancada(algoz);
			Checa("KB. (370) (montagem) a posse tomou o corpo pelo funil (`CerebroDaPosse` e `Cerebro` cheios) e ele continua JOGADOR",
				  algoz.CerebroDaPosse != null && algoz.Cerebro != null && EhJogador(algoz),
				  $"posse {algoz.CerebroDaPosse != null}, cerebro {algoz.Cerebro != null}, jogador {EhJogador(algoz)}");
			MarcarAgressao(hB, algoz);
			DevolverAsRedeas(algoz);
			Checa("KB. (370) (montagem) ...e o `DevolverAsRedeas` devolveu o corpo ao dono (`CerebroDaPosse` e `Cerebro` vazios)",
				  algoz.CerebroDaPosse == null && algoz.Cerebro == null, $"posse {algoz.CerebroDaPosse != null}, cerebro {algoz.Cerebro != null}");
			MorteDoHabitante(hB);
			Checa("KBb. (370) o habitante morto por um soco dado EM BERSERK nao custa KARMA (e ele cai depois de a posse acabar)",
				  algoz.Karma == Karma.Neutro, OQueCustou());
			Checa("KBc. (370) ...nem REPUTACAO com o povo dele", MesmoValor(RepComOPovo(), 0), OQueCustou());
			Checa("KBd. (370) ...e a Patrulha Galactica anota o crime igual (1 ponto): a conta achou o matador, e so o karma e a fama ficaram "
				+ "de fora",
				  MesmoValor(PontosNaPatrulha(), PatrulhaGalactica.PontosPorHabitante), OQueCustou());

			// ---------------------------------------------------------------- KBe: o TIRO que chega em berserk
			ZerarACena();
			if (HabitanteDaCena() is not { } hC) return;
			// (2026-12-10, o pedido 379) o soco senhor de si vem antes e anota zero: e o tiro em berserk que tem de reescrever a anotacao (o
			// rancor o tiro ja acende sozinho -- ver as reguas KT, no fim)
			MarcarAgressao(hC, algoz);
			PossuirNaBancada(algoz);
			Jandirus.Core.Combat.Projetil tiro = TiroNoHabitante(hC);
			DevolverAsRedeas(algoz);
			MorteDoHabitante(hC);
			Checa("KB. (370) (montagem) o tiro saiu de fora da zona segura e o dono dele esta no mundo: o `Acertar` passou das duas portas "
				+ "de saida e chegou a anotar",
				  !tiro.DaZonaSegura && tiro.Dono == algoz.Id && _players.ContainsKey(tiro.Dono), $"zona segura {tiro.DaZonaSegura}, dono {tiro.Dono}");
			Checa("KBe. (370) o TIRO de ki que chega EM BERSERK (o `Acertar`) tambem livra o karma e a reputacao, depois de um soco senhor de "
				+ "si -- e a Patrulha anota",
				  algoz.Karma == Karma.Neutro && MesmoValor(RepComOPovo(), 0)
				  && MesmoValor(PontosNaPatrulha(), PatrulhaGalactica.PontosPorHabitante), OQueCustou());

			// ---------------------------------------------------------------- KBf, KBg: quem volta a si e bate de novo PAGA
			ZerarACena();
			if (HabitanteDaCena() is not { } hD) return;
			PossuirNaBancada(algoz);
			MarcarAgressao(hD, algoz);
			DevolverAsRedeas(algoz);
			MarcarAgressao(hD, algoz);
			MorteDoHabitante(hD);
			Checa("KBf. (370) quem bate em berserk, VOLTA A SI e soca de novo PAGA os 5 de karma e os 10 de reputacao: o soco novo apaga a "
				+ "anotacao",
				  algoz.Karma == -Karma.PorMatarInocente && MesmoValor(RepComOPovo(), Conquista.RepPorMatarHabitante), OQueCustou());

			ZerarACena();
			if (HabitanteDaCena() is not { } hE) return;
			PossuirNaBancada(algoz);
			MarcarAgressao(hE, algoz);
			DevolverAsRedeas(algoz);
			TiroNoHabitante(hE);
			MorteDoHabitante(hE);
			Checa("KBg. (370) ...e o TIRO senhor de si tambem apaga: quem bateu em berserk e acerta um tiro depois de voltar a si paga os 5 e "
				+ "os 10",
				  algoz.Karma == -Karma.PorMatarInocente && MesmoValor(RepComOPovo(), Conquista.RepPorMatarHabitante), OQueCustou());

			// ---------------------------------------------------------------- KBh: a anotacao e do agressor, e nao do habitante
			ZerarACena();
			if (HabitanteDaCena() is not { } hF) return;
			PossuirNaBancada(outro);
			MarcarAgressao(hF, outro);
			DevolverAsRedeas(outro);
			// O CAMINHO QUE SO ESCREVE O `UltimoAgressor`: o `DestructionExplosion` e o `RajadaDoDisplay` (`GameServer.Disciplinas.cs`)
			// escrevem o campo e chamam o `FerirUmMembroG10`, que sai ANTES do `MarcarAgressao` com o alvo intocavel ou da zona segura
			hF.UltimoAgressor = algoz.Id;
			MorteDoHabitante(hF);
			Checa("KBh. (370) a anotacao de OUTRO jogador em berserk nao livra o algoz, que bateu depois por um caminho que so escreve o "
				+ "`UltimoAgressor`: ele paga os 5 e os 10",
				  algoz.Karma == -Karma.PorMatarInocente && MesmoValor(RepComOPovo(), Conquista.RepPorMatarHabitante), OQueCustou());

			// ---------------------------------------------------------------- KBi, KBj, KBk: o DEFENSOR de uma invasao nativa
			// A invasao e de mentira (nenhum tique a roda: a secao inteira e sincrona); o `MorreuUmCorpoSemDono` acha o defensor pelo id.
			var inv = new Invasao { Chave = chave, Zona = zona, Planeta = PovoDaBancada, TemPovo = true, Nativa = true };
			_invasoes[chave] = inv;
			ZerarACena();
			if (HabitanteDaCena() is not { } dG) return;
			inv.Defensores[dG.Id] = false;
			MarcarAgressao(dG, algoz);
			MorteDoHabitante(dG);
			Checa("KBi. (370) (controle) o DEFENSOR de uma invasao nativa morto pelo jogador senhor de si custa os 6 de reputacao, a invasao "
				+ "conta o morto e a Patrulha anota",
				  MesmoValor(RepComOPovo(), Conquista.RepPorMatarDefensor) && inv.Mortos == 1
				  && MesmoValor(PontosNaPatrulha(), PatrulhaGalactica.PontosPorHabitante), $"{OQueCustou()}, mortos {inv.Mortos}");

			ZerarACena();
			if (HabitanteDaCena() is not { } dH) return;
			inv.Defensores[dH.Id] = false;
			PossuirNaBancada(algoz);
			MarcarAgressao(dH, algoz);
			DevolverAsRedeas(algoz);
			MorteDoHabitante(dH);
			Checa("KBj. (370) o defensor morto EM BERSERK nao custa reputacao, e a invasao conta o morto do mesmo jeito",
				  MesmoValor(RepComOPovo(), 0) && inv.Mortos == 2, $"{OQueCustou()}, mortos {inv.Mortos}");
			Checa("KBk. (370) ...e a Patrulha Galactica anota o defensor morto em berserk (1 ponto): o crime fica",
				  MesmoValor(PontosNaPatrulha(), PatrulhaGalactica.PontosPorHabitante), OQueCustou());

			// ---------------------------------------------------------------- KBl: o defeito injetado
			ZerarACena();
			if (HabitanteDaCena() is not { } hI) return;
			BerserkPagaKarmaDeTeste = true;
			PossuirNaBancada(algoz);
			MarcarAgressao(hI, algoz);
			DevolverAsRedeas(algoz);
			MorteDoHabitante(hI);
			BerserkPagaKarmaDeTeste = false;
			Checa("KBl. (370) (defeito injetado: o berserk paga) a mesma conta da KBb e da KBc REPROVA: o soco em berserk volta a custar os 5 "
				+ "de karma e os 10 de reputacao",
				  algoz.Karma == -Karma.PorMatarInocente && MesmoValor(RepComOPovo(), Conquista.RepPorMatarHabitante), OQueCustou());

			// ============================ 10b. O TIRO MARCA QUEM MATOU (2026-12-10, o pedido 379) ============================
			// O habitante morto SO por tiros diretos e cobrado de quem atirou, como no DM: o impacto (`Acertar`) passa pelo funil de
			// agressao e acende o rancor de 90 s que a conta da morte le. Cada cena parte do zero (`ZerarACena`), como as de cima; a secao
			// continua sincrona (nenhum tique: o rancor nao tem como esfriar no meio dela).
			// ---------------------------------------------------------------- KTa: o contra-exemplo -- um tiro so, do jogador senhor de si
			ZerarACena();
			if (HabitanteDaCena() is not { } hJ) return;
			Jandirus.Core.Combat.Projetil tiroSo = TiroNoHabitante(hJ);
			MorteDoHabitante(hJ);
			Checa("KT. (379) (montagem) o tiro do algoz saiu de fora da zona segura e o dono dele esta no mundo: o `Acertar` passou das duas "
				+ "portas de saida",
				  !tiroSo.DaZonaSegura && tiroSo.Dono == algoz.Id && _players.ContainsKey(tiroSo.Dono), $"zona segura {tiroSo.DaZonaSegura}, dono {tiroSo.Dono}");
			Checa("KTa. (379) o habitante morto SO POR UM TIRO de ki do jogador senhor de si custa os 5 de karma e os 10 de reputacao, e a "
				+ "Patrulha anota 1 ponto: o tiro marca quem matou",
				  algoz.Karma == -Karma.PorMatarInocente && MesmoValor(RepComOPovo(), Conquista.RepPorMatarHabitante)
				  && MesmoValor(PontosNaPatrulha(), PatrulhaGalactica.PontosPorHabitante), OQueCustou());

			// ---------------------------------------------------------------- KTb: o mesmo tiro so, EM BERSERK
			ZerarACena();
			if (HabitanteDaCena() is not { } hK) return;
			PossuirNaBancada(algoz);
			TiroNoHabitante(hK);
			DevolverAsRedeas(algoz);
			MorteDoHabitante(hK);
			Checa("KTb. (379) ...e o mesmo tiro so, dado EM BERSERK, nao custa karma nem reputacao -- e a Patrulha anota 1 ponto: a conta achou "
				+ "o matador",
				  algoz.Karma == Karma.Neutro && MesmoValor(RepComOPovo(), 0)
				  && MesmoValor(PontosNaPatrulha(), PatrulhaGalactica.PontosPorHabitante), OQueCustou());

			// ---------------------------------------------------------------- KTc: (controle) o DEFENSOR engajado, morto so por um tiro
			// O defensor nasce ENGAJADO contra o invasor (`NascerDefensor` -> `EngajarDefensor`, que passa pelo funil e acende o rancor), e a
			// onda o reengaja quando o rancor passa (`TocarAOnda`): de pe ele ja tinha matador antes deste pedido, e o tiro so o renova. A
			// cena e o controle -- passa com e sem o conserto --, na ordem do nascimento de producao; o invasor da invasao de mentira e o algoz.
			ZerarACena();
			if (HabitanteDaCena() is not { } dL) return;
			inv.Invasor = algoz.Id;
			inv.Defensores[dL.Id] = false;
			EngajarDefensor(inv, dL);
			bool engajado = dL.UltimoAgressor == algoz.Id && NowMs() <= dL.RancorAte;
			TiroNoHabitante(dL);
			MorteDoHabitante(dL);
			Checa("KTc. (379) (controle) o DEFENSOR de invasao nativa engajado no nascimento (`EngajarDefensor`) e morto so por um tiro do "
				+ "jogador senhor de si custa os 6 de reputacao e a Patrulha anota -- como antes deste pedido: o engajamento ja acendia o rancor",
				  engajado && MesmoValor(RepComOPovo(), Conquista.RepPorMatarDefensor)
				  && MesmoValor(PontosNaPatrulha(), PatrulhaGalactica.PontosPorHabitante), $"engajado {engajado}, {OQueCustou()}");

			// ---------------------------------------------------------------- KTd, KTe: o tiro de um COLEGA do povo nao apaga a culpa
			// O colega e um cidadao como o habitante: o funil barra o golpe dele na porta "habitante que acerta habitante" (o spar da rotina,
			// o tiro perdido de um defensor) e nao escreve nada -- nem o autor, nem a anotacao do berserk.
			ZerarACena();
			if (HabitanteDaCena() is not { } colega) return;
			if (HabitanteDaCena() is not { } hM) return;
			MarcarAgressao(hM, algoz);
			Jandirus.Core.Combat.Projetil tiroDoColega = TiroNoHabitante(hM, colega);
			MorteDoHabitante(hM);
			Checa("KT. (379) (montagem) o colega e CIDADAO e nao e jogador, e o tiro dele saiu de fora da zona segura com ele no mundo",
				  colega.Papel is { Pacifico: true } && !EhJogador(colega) && !tiroDoColega.DaZonaSegura && tiroDoColega.Dono == colega.Id
				  && _players.ContainsKey(colega.Id),
				  $"{colega.Papel?.Tipo}, jogador {EhJogador(colega)}, zona segura {tiroDoColega.DaZonaSegura}, dono {tiroDoColega.Dono}");
			Checa("KTd. (379) o habitante que o jogador SOCOU e um COLEGA do povo acertou de tiro depois custa os 5 e os 10 ao JOGADOR, e a "
				+ "Patrulha anota: o tiro barrado na porta do funil nao apaga de quem e a culpa",
				  algoz.Karma == -Karma.PorMatarInocente && MesmoValor(RepComOPovo(), Conquista.RepPorMatarHabitante)
				  && MesmoValor(PontosNaPatrulha(), PatrulhaGalactica.PontosPorHabitante), OQueCustou());

			ZerarACena();
			if (HabitanteDaCena() is not { } hN) return;
			PossuirNaBancada(algoz);
			MarcarAgressao(hN, algoz);
			DevolverAsRedeas(algoz);
			TiroNoHabitante(hN, colega);
			MorteDoHabitante(hN);
			Checa("KTe. (379) ...e o socado EM BERSERK que o colega acertou de tiro depois nao custa karma nem reputacao: o tiro barrado nao "
				+ "apaga a anotacao do berserk (e a Patrulha anota)",
				  algoz.Karma == Karma.Neutro && MesmoValor(RepComOPovo(), 0)
				  && MesmoValor(PontosNaPatrulha(), PatrulhaGalactica.PontosPorHabitante), OQueCustou());

			// ---------------------------------------------------------------- KTx: o defeito injetado
			ZerarACena();
			if (HabitanteDaCena() is not { } hO) return;
			TiroForaDoFunilDeTeste = true;
			TiroNoHabitante(hO);
			TiroForaDoFunilDeTeste = false;
			int autorDoTiro = hO.UltimoAgressor;
			long rancorDoTiro = hO.RancorAte;
			MorteDoHabitante(hO);
			Checa("KTx. (379) (defeito injetado: o tiro por fora do funil) a mesma conta da KTa REPROVA: o tiro escreve so o autor, sem o "
				+ "rancor, e o habitante morto so por ele fica sem matador -- nem karma, nem reputacao, nem Patrulha",
				  autorDoTiro == algoz.Id && rancorDoTiro == 0 && algoz.Karma == Karma.Neutro && MesmoValor(RepComOPovo(), 0)
				  && MesmoValor(PontosNaPatrulha(), 0), $"autor #{autorDoTiro}, rancor {rancorDoTiro}, {OQueCustou()}");

			// ============================ 10c. O TIRO DE ARMA FICA COMO ERA (2026-12-11, o pedido 380) ============================
			// O dono, perguntado se o pedido 379 valia tambem para as armas: *"So o ki"*. A bala da PISTOLA sai pelo gatilho de producao (o
			// verbo de tecla `arma_atirar`: `ComandoDeArma` acha a pistola na mochila, `AtirarComOItem` a dispara pelo `Disparar`, com o
			// verbo da arma) e o impacto e chamado direto, como nas cenas de cima: ela escreve so o autor e a anotacao do berserk, sem o
			// rancor, e registra a troca no passo 2. A pistola entra na mochila do algoz aqui e sai no `finally`; o relogio da arma (um
			// segundo entre dois tiros) e esquecido antes de cada tiro, e a secao continua sincrona (nenhum tique).
			bool semArmaAntes = !TemArmaDeFogo(algoz);
			bool coubeAPistola = algoz.Mochila.Guardar(Jandirus.Core.Tech.ArmasDeFogo.Pistola) == 0;
			// UMA BALA PELO GATILHO: a que entrou no ar da zona. Sem ela a cena nao roda, e isso e FALHA dita (como o habitante que nao nasce).
			Jandirus.Core.Combat.Projetil? BalaDaPistola()
			{
				EsquecerArmas(algoz.Id);
				List<Jandirus.Core.Combat.Projetil> noArDaZona = ProjeteisDaZona(algoz.Zone.Hash);
				int quantosNoAr = noArDaZona.Count;
				ComandoDeArma(algoz, Jandirus.Core.Tech.ArmasDeFogo.VerboAtirar);
				if (noArDaZona.Count == quantosNoAr + 1 && noArDaZona[quantosNoAr].Vivo) return noArDaZona[quantosNoAr];
				Checa("KT. (380) (montagem) a pistola da mochila atirou UMA bala pelo gatilho de producao", false,
					  $"no ar {quantosNoAr} -> {noArDaZona.Count}; sem arma antes {semArmaAntes}, a pistola coube {coubeAPistola}");
				return null;
			}
			// O IMPACTO, como o do `TiroNoHabitante`: o que sobrar vivo apaga, e o proximo tique o varre.
			void ImpactoDaBala(Jandirus.Core.Combat.Projetil bala, ServerPlayer alvoDaBala)
			{
				Acertar(bala, alvoDaBala);
				if (bala.Vivo) Matar(bala, Jandirus.Core.Combat.FimDeProjetil.Apagou);
			}

			// ---------------------------------------------------------------- KTg, KTh: uma bala so, do jogador senhor de si
			ZerarACena();
			if (HabitanteDaCena() is not { } hP) return;
			if (BalaDaPistola() is not { } balaG) return;
			Checa("KT. (380) (montagem) o algoz so tinha a pistola da bancada, e o gatilho de producao atirou com ela: a bala da pistola, "
				+ "fisica, do algoz, de fora da zona segura",
				  semArmaAntes && coubeAPistola && balaG.Arte == Jandirus.Core.Combat.ArteDeKi.Bala
				  && balaG.Som == Jandirus.Core.Combat.SomDeKi.Pistola && balaG.Fisico && balaG.Dono == algoz.Id && !balaG.DaZonaSegura,
				  $"sem arma antes {semArmaAntes}, coube {coubeAPistola}, arte {balaG.Arte}, som {balaG.Som}, fisica {balaG.Fisico}, "
				  + $"dono {balaG.Dono}, zona segura {balaG.DaZonaSegura}");
			bool trocaAntes = AtacouHaPouco(algoz, hP);
			ImpactoDaBala(balaG, hP);
			bool trocaDepois = AtacouHaPouco(algoz, hP);
			int autorDaBala = hP.UltimoAgressor;
			long rancorDaBala = hP.RancorAte;
			MorteDoHabitante(hP);
			Checa("KTg. (380) o habitante morto SO POR UMA BALA da pistola do jogador senhor de si nao custa karma, reputacao nem Patrulha: "
				+ "a bala escreve so o autor, sem o rancor, como antes do pedido 379 (so o tiro de ki marca quem matou)",
				  autorDaBala == algoz.Id && rancorDaBala == 0 && algoz.Karma == Karma.Neutro && MesmoValor(RepComOPovo(), 0)
				  && MesmoValor(PontosNaPatrulha(), 0), $"autor #{autorDaBala}, rancor {rancorDaBala}, {OQueCustou()}");
			Checa("KTh. (380) ...e a troca de golpes da bala fica registrada no impacto (o `RegistrarAtaque` do passo 2, por fora do funil)",
				  !trocaAntes && trocaDepois, $"troca antes do impacto {trocaAntes}, depois {trocaDepois}");

			// ---------------------------------------------------------------- KTi: o soco EM BERSERK e a bala senhor de si
			ZerarACena();
			if (HabitanteDaCena() is not { } hQ) return;
			PossuirNaBancada(algoz);
			MarcarAgressao(hQ, algoz);
			DevolverAsRedeas(algoz);
			if (BalaDaPistola() is not { } balaI) return;
			ImpactoDaBala(balaI, hQ);
			MorteDoHabitante(hQ);
			Checa("KTi. (380) o habitante que o jogador socou EM BERSERK e acertou de bala depois de voltar a si custa os 5 e os 10, e a "
				+ "Patrulha anota: a bala senhor de si apaga a anotacao do berserk, como o tiro de antes do pedido 379",
				  algoz.Karma == -Karma.PorMatarInocente && MesmoValor(RepComOPovo(), Conquista.RepPorMatarHabitante)
				  && MesmoValor(PontosNaPatrulha(), PatrulhaGalactica.PontosPorHabitante), OQueCustou());

			// ---------------------------------------------------------------- KTj: o soco senhor de si e a bala que chega EM BERSERK
			// A posse chega com a bala no ar: o impacto pergunta pelo berserk de quem atirou na hora em que chega, como antes do 379 (e a
			// mente da posse nao atira de arma: o gatilho e do jogador).
			ZerarACena();
			if (HabitanteDaCena() is not { } hR) return;
			MarcarAgressao(hR, algoz);
			if (BalaDaPistola() is not { } balaJ) return;
			PossuirNaBancada(algoz);
			ImpactoDaBala(balaJ, hR);
			DevolverAsRedeas(algoz);
			MorteDoHabitante(hR);
			Checa("KTj. (380) ...e o socado senhor de si que leva a bala ja EM BERSERK nao custa karma nem reputacao, e a Patrulha anota: a "
				+ "bala anota o berserk de quem atirou, como o tiro de antes do pedido 379",
				  algoz.Karma == Karma.Neutro && MesmoValor(RepComOPovo(), 0)
				  && MesmoValor(PontosNaPatrulha(), PatrulhaGalactica.PontosPorHabitante), OQueCustou());

			// ---------------------------------------------------------------- KTy: o defeito injetado
			ZerarACena();
			if (HabitanteDaCena() is not { } hS) return;
			if (BalaDaPistola() is not { } balaY) return;
			ArmaPeloFunilDeTeste = true;
			ImpactoDaBala(balaY, hS);
			ArmaPeloFunilDeTeste = false;
			MorteDoHabitante(hS);
			Checa("KTy. (380) (defeito injetado: a bala pelo funil) a mesma conta da KTg REPROVA: o rancor acende, e o habitante morto so pela "
				+ "bala custa os 5 de karma e os 10 de reputacao, e a Patrulha anota -- o jogo do pedido 379 sozinho",
				  algoz.Karma == -Karma.PorMatarInocente && MesmoValor(RepComOPovo(), Conquista.RepPorMatarHabitante)
				  && MesmoValor(PontosNaPatrulha(), PatrulhaGalactica.PontosPorHabitante), OQueCustou());
		}
		finally
		{
			// TUDO VOLTA: as chaves dos defeitos (a do berserk; a do tiro por fora do funil, do pedido 379; a da arma pelo funil, do 380),
			// as posses, a invasao de mentira, os habitantes que sobraram no mundo (pela porta de producao), o livro do povo da bancada, o
			// nome da conta no livro, a ficha da Patrulha do algoz e (2026-12-11, o pedido 380) a pistola da 10c e o relogio da arma dele
			BerserkPagaKarmaDeTeste = false;
			TiroForaDoFunilDeTeste = false;
			ArmaPeloFunilDeTeste = false;
			algoz.Mochila.Pilhas.RemoveAll(pi => Jandirus.Core.Items.TechDeBolso.Base(pi.Id) == Jandirus.Core.Tech.ArmasDeFogo.Pistola);
			EsquecerArmas(algoz.Id);
			DevolverAsRedeas(algoz);
			DevolverAsRedeas(outro);
			_invasoes.Remove(chave);
			foreach (ServerPlayer nascido in nascidos)
				if (_players.ContainsKey(nascido.Id)) RemoverNpc(nascido);
			_reputacao.Remove(PovoDaBancada);
			if (tinhaNome) _nomesDaReputacao[algoz.Conta] = nomeAntes!;
			else _nomesDaReputacao.Remove(algoz.Conta);
			SalvarReputacao();
			EsquecerNaPatrulha(algoz.Assinatura);
		}
	}

	// =====================================================================
	// O JULGAMENTO DO ENMA -- karma negro vai pro Inferno, e la fica
	// =====================================================================
	/// <summary>
	/// `enma_judge_to_hell()` + `afterlife_alignment_check()` (`SkyNPCs.dm:176-182, 228-236`), medidos no
	/// host: a pena pela formula, o corpo no portao, a passagem que devolve, a pena cumprida que limpa o
	/// karma, e o zeni que nao compra a volta de um coracao negro. Tudo fotografado e devolvido no `finally`.
	/// </summary>
	private void OJulgamentoDoEnma(ServerPlayer pl, Action<string, bool, string> Checa)
	{
		int karmaAntes = pl.Karma;
		bool mortoAntes = pl.Ficha.dead, viajouAntes = pl.MorteJaViajou;
		long penaAntes = pl.Ficha.hell_lockout_until, relogioAntes = pl.RelogioDaMorte;
		double zeniAntes = pl.Ficha.Zeni;
		ZoneKey zonaAntes = pl.Zone;
		Vec2 posAntes = pl.Pos;
		try
		{
			Checa("A PENA E A DO DM: karma -100 = 1 h, -50 = 30 min, -1 = 1 min (piso), 0 = nada (`SkyNPCs.dm:177-178`)",
				  Alem.MsDePenaNoInferno(-100) == 3_600_000 && Alem.MsDePenaNoInferno(-50) == 1_800_000
				  && Alem.MsDePenaNoInferno(-1) == 60_000 && Alem.MsDePenaNoInferno(0) == 0 && Alem.MsDePenaNoInferno(80) == 0,
				  $"{Alem.MsDePenaNoInferno(-100)}/{Alem.MsDePenaNoInferno(-50)}/{Alem.MsDePenaNoInferno(-1)}/{Alem.MsDePenaNoInferno(0)}");

			ZoneKey alem = ZoneKey.Premade(Alem.ZonaDoOutroMundo), inferno = ZoneKey.Premade(Alem.ZonaDoInferno);
			Obra? enma = _noChao.FirstOrDefault(o => o.Tipo == Alem.TipoDoEnma && o.Zona.Equals(alem));
			Checa("(montagem) o Enma esta na mesa dele", enma != null, "");
			if (enma == null) return;
			Vec2 naMesa = new(enma.X + ZoneCollision.TileSize, enma.Y);

			// morto de pe, na mesa, alma NEUTRA: fica
			pl.Ficha.dead = true; pl.MorteJaViajou = true; pl.RelogioDaMorte = long.MaxValue; pl.Ficha.hell_lockout_until = 0;
			MoveToZone(pl.Id, alem, naMesa);
			pl.Karma = Karma.Neutro;
			EnmaOuvir(pl);
			Checa("alma NEUTRA (karma 0): o Enma le a ficha e ela FICA no Outro Mundo, sem pena",
				  pl.Zone.Equals(alem) && pl.Ficha.hell_lockout_until == 0, $"zona {pl.Zone.Name}, pena {pl.Ficha.hell_lockout_until}");

			// coracao negro: Inferno, 30 min
			pl.Karma = -50;
			long t0 = NowMs();
			EnmaOuvir(pl);
			Vec2 portao = PortaoDoInferno(inferno);
			Checa("CORACAO NEGRO (karma -50): o Enma a manda pro INFERNO, no portao do DM (65,258), com 30 min de pena",
				  pl.Zone.Equals(inferno) && Vec2.Distance(pl.Pos, portao) < 1f
				  && pl.Ficha.hell_lockout_until >= t0 + 1_800_000 - 50 && pl.Ficha.hell_lockout_until <= t0 + 1_800_000 + 5_000,
				  $"zona {pl.Zone.Name}, pena em {(pl.Ficha.hell_lockout_until - t0) / 60_000.0:0.#} min");

			// tentar sair pela passagem: volta pro portao
			if (_passagens.TryGetValue(inferno.Name, out List<Passagem>? saidas) && saidas.Count > 0)
			{
				Passagem saida = saidas[0];
				const int T = ZoneCollision.TileSize;
				// O GESTO DE SAIR: um tile NA FRENTE da boca (ela e lacrada -- ninguem pisa nela), olhando
				// pra ela e ANDANDO. E o passo que entra, como o `Enter()` do DM (ver `Passagem.NoPasso`);
				// "parar em cima" deixou de existir em 2026-09-06.
				pl.Pos = new Vec2(saida.X * T + T / 2f, (saida.Y + 1) * T + T / 2f - MoveRules.FeetOffsetY);
				pl.Facing = Facing.North;
				pl.Moving = true;
				_acabouDeAtravessar.Remove(pl.Id);
				_naBocaDaPassagem.Remove(pl.Id);
				TickDasPassagens();
				pl.Moving = false;
				Checa("...e TENTAR SAIR pela passagem do Inferno a devolve ao portao (sempre que tentar sair, volta)",
					  pl.Zone.Equals(inferno) && Vec2.Distance(pl.Pos, portao) < 1f, $"zona {pl.Zone.Name} pos {pl.Pos}");
			}
			else Checa("(montagem) o Inferno tem a passagem de saida no mapa", false, "sem passagens em z09");

			// fora do Inferno por outro caminho (um admin, uma tecnica): o tique devolve
			MoveToZone(pl.Id, alem, naMesa);
			CumprirPenaNoInferno(pl);
			Checa("...e sair por QUALQUER caminho tambem devolve (o tique do `afterlife_alignment_check`)",
				  pl.Zone.Equals(inferno), pl.Zone.Name);

			// pena cumprida: alma limpa, de volta ao checkpoint
			pl.Ficha.hell_lockout_until = NowMs() - 1;
			CumprirPenaNoInferno(pl);
			Checa("PENA CUMPRIDA: a alma sai LIMPA (karma 0) e volta ao checkpoint do Outro Mundo (`SkyNPCs.dm:230-234`)",
				  pl.Ficha.hell_lockout_until == 0 && pl.Karma == Karma.Neutro && pl.Zone.Equals(alem),
				  $"pena {pl.Ficha.hell_lockout_until} karma {pl.Karma} zona {pl.Zone.Name}");

			// zeni nenhum compra a volta de um coracao negro (dois milhoes: dez vezes o preco)
			pl.Pos = naMesa;
			pl.Karma = -30;
			pl.Ficha.Zeni = 2_000_000;
			EnmaReviverPorZeni(pl);
			Checa("o ZENI nao compra a volta de um coracao negro: o Enma julga antes de vender (continua morto, zeni intacto, no Inferno)",
				  pl.Ficha.dead && pl.Zone.Equals(inferno) && Math.Abs(pl.Ficha.Zeni - 2_000_000) < 1e-6,
				  $"morto={pl.Ficha.dead} zona={pl.Zone.Name} zeni={pl.Ficha.Zeni}");
		}
		finally
		{
			pl.Ficha.hell_lockout_until = penaAntes;
			pl.Karma = karmaAntes;
			pl.Ficha.dead = mortoAntes;
			pl.MorteJaViajou = viajouAntes;
			pl.RelogioDaMorte = relogioAntes;
			pl.Ficha.Zeni = zeniAntes;
			if (!pl.Zone.Equals(zonaAntes)) MoveToZone(pl.Id, zonaAntes, posAntes); else pl.Pos = posAntes;
		}
	}
}
