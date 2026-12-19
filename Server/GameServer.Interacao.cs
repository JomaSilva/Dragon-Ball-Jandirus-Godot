using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.Tech;

namespace Jandirus.Server;

/// <summary>
/// O LADO DE CA DA TECLA E -- os verbos que o menu de interacao manda.
///
/// ============================ O MENU NAO E PERMISSAO ============================
/// O cliente decide QUAIS BOTOES desenhar (ele le o mesmo <see cref="Interacoes"/>), mas quem
/// decide se a acao acontece e este arquivo. Um cliente mexido manda o verbo que quiser, e sem a
/// conferencia daqui "sacar tudo" funcionaria de pe numa arvore de maca, ou a dez tiles do banco.
///
/// Sao duas perguntas, e as duas precisam ser feitas:
///   * ESTOU PERTO de alguma coisa que aceita este verbo? (o `AlcanceDeUso`, que e do servidor)
///   * ESTE VERBO PERTENCE A ESTA COISA? (o `Interacoes.Aceita`, que e a mesma tabela do menu)
/// ================================================================================
/// </summary>
public sealed partial class GameServer
{
	/// <summary>
	/// Trata os verbos que so existem por interacao com objeto. Devolve `true` quando o comando era
	/// deste canal -- inclusive quando ele foi RECUSADO, senao o funil seguiria adiante e o jogador
	/// leria "comando desconhecido" depois de ja ter lido "longe demais".
	/// </summary>
	/// <summary>
	/// (v0.3.2) AS ESCOLHAS DE UMA PERGUNTA DO MENU (`S2C.Escolhas`): a resposta a um verbo de `Interacoes.Forma.Lista` mandado com o
	/// argumento vazio. So pra quem perguntou; ate 255 (o byte do tamanho), cada uma no teto do argumento de um verbo -- a escolha VOLTA
	/// como argumento.
	/// </summary>
	private void MandarEscolhas(ServerPlayer pl, string verbo, IEnumerable<string> escolhas)
	{
		List<string> itens = [.. escolhas.Where(e => e.Length > 0 && e.Length <= Jandirus.Net.Protocol.MaxArgDeVerbo).Take(byte.MaxValue)];
		EscutaDeEscolhas?.Add((pl.Id, verbo, itens));
		if (pl.Peer == null) return;
		var w = Jandirus.Net.Protocol.Begin(Jandirus.Net.Protocol.S2C.Escolhas);
		w.Put(verbo);
		w.Put((byte)itens.Count);
		foreach (string e in itens) w.Put(e);
		pl.Peer.Send(w, Jandirus.Net.Protocol.ChannelReliable, LiteNetLib.DeliveryMethod.ReliableOrdered);
	}

	/// <summary>A ESCUTA DA BANCADA (`--v030teste` J): cada lista de escolhas que sairia, com quem e o verbo. Nula em jogo.</summary>
	internal static List<(int Quem, string Verbo, List<string> Itens)>? EscutaDeEscolhas;

	private bool ComandoDeInteracao(ServerPlayer pl, string cmd, string arg)
	{
		switch (cmd)
		{
			case Interacoes.VerboDaNave422:
				if (arg.Length == 0) UsarANaveDoBabidi422(pl);
				return true;
			case Interacoes.VerboDaSaida422:
				// (2026-12-17, o pedido 422) O espectador tambem sai, de qualquer ponto da arena, sem apontar um terceiro.
				if (arg.Length == 0 && EhJogador(pl) && Jandirus.Core.World.Arenas422.Eh(pl.Zone)) SairDoDuelo422(pl);
				return true;

			case "colher": Colher(pl); return true;

			// A ROCHA DE MINERIO (`GameServer.Rochas.cs`). Como o cadaver e a porta erguida, ela nao passa pelo
			// `ObraQueAceita` -- nao e uma obra --, e o alcance e conferido la dentro, contra a celula dela.
			case Jandirus.Core.Economia.RochaDeMinerio.Verbo: ColetarRocha(pl); return true;

			// O ENMA DAIOH (ver `GameServer.Alem.cs`, secao 5): a fala e a volta paga.
			case "enma_ouvir": EnmaOuvir(pl); return true;
			case "enma_reviver": EnmaReviverPorZeni(pl); return true;
			// (v0.3.0) as duas saidas novas da mesa: o passe pros vivos e a reencarnacao (`GameServer.PasseEReencarnacao.cs`)
			case "enma_passe": EnmaPasse(pl, arg); return true;
			case "enma_reencarnar": EnmaReencarnar(pl, arg); return true;
			case Jandirus.Core.World.SnakeWay.Verbo: EnmaSnakeWay(pl); return true;   // (2026-10-27) o pedido 124d -- ver GameServer.SnakeWay.cs

			// O SR. KAIOH E O KORIN (v0.3.0, `GameServer.NpcsDeConversa.cs`): a conversa do DM, pelo menu E.
			case "kaioh_falar": SrKaiohFalar(pl); return true;
			case "korin_falar": KorinFalar(pl); return true;
			case "kai_ceu_417": AcaoViagem417(pl, "viagem:kai"); return true;
			case "baba_terra_417": AcaoViagem417(pl, "viagem:ida"); return true;
			case "baba_alem_417": AcaoViagem417(pl, "viagem:volta"); return true;
			// (2026-10-19) O GRANDE PATRIARCA DE NAMEK (`GameServer.Patriarca.cs`): falar com ele desperta o potencial. Corpo e nao obra,
			// como o Bills e o Whis -- o alcance e o estado dele sao conferidos la dentro.
			case Jandirus.Core.Npc.Patriarca.VerboFalar: FalarComOPatriarca(pl); return true;
			case Jandirus.Core.World.Yardrat.VerboAprender: AprenderComOMestreYardrat(pl); return true;   // (2026-10-27) o pedido 109
			// (2026-12-09, o pedido 354) o "Aprender a lingua" do habitante e do Kaioshin (`GameServer.Linguas.cs`): o NPC e conferido la dentro
			case Jandirus.Core.Races.Linguas.VerboPedirAoNpc: PedirALinguaAoNpc(pl, arg); return true;

			// OS VERBOS DE TECNOLOGIA JA EXISTIAM -- o menu so virou uma segunda porta pra eles. Por
			// isso o reenvio pro canal de sempre em vez de uma copia da logica aqui: duas copias
			// divergem na primeira mudanca, e estas conferem raca, tecnologia e zeni.
			//
			// ============================ O "Estudar" DO MENU E NAO CHEGAVA AQUI ============================
			// O comentario acima ja dizia que `estudar` era reenviado, e a lista NAO O TINHA: a acao
			// "Estudar" da bancada (`Interacoes.De("Research_Station")`) caia no `default`, o funil de
			// gravidade nao a conhecia e o clique morria calado -- o dono viu: *"apertar o botao E perto
			// da mesa e clicar em estudar nao funciona"*. O verb "Study" da aba Other manda pelo canal
			// de tech direto, por isso funcionava. Agora as duas portas chegam ao MESMO `estudar` -- que
			// alterna, como o verb (segunda vez para).
			//
			// O "Fabricar..." (`abrir_tech`) SAIU: fabricar mora na aba Tech do menu P desde 2026-09-03,
			// e a bancada e so mesa de estudo (e de recolher).
			// ============================================================================================
			case "estudar": ComandoDeTech(pl, "estudar", ""); return true;
			case "pegar":
			case "aparafusar":
			case "lab_androide":
			case "lab_bio":
			case "androide_absorcao":
			case "androide_infinito":
			case "colher_dna":
			case "gestar":
			case "lab_tuffle":     // (2026-10-18) o Neo Tuffle Lab, e a conversao dentro dele -- `GameServer.NeoTuffle.cs`
			case "virar_tuffle":
				ComandoDeTech(pl, cmd, arg);
				return true;

			// ============================ O CADAVER E A LAPIDE ============================
			// `enterrar` NAO passa pelo `ObraQueAceita`, e nao poderia: o alvo dele nao e uma obra, e
			// sim um CORPO na `ZoneList` (ver `GameServer.Cadaver.cs`). E a mesma excecao que os verbos
			// `nave_*` ja fazem, com a mesma disciplina -- o alcance e conferido LA DENTRO, contra a
			// posicao do corpo, e nao aqui.
			//
			// `lapide_ler` E do outro lado: a lapide E uma obra, entao ele entra pela porta normal e o
			// `ObraQueAceita` cobra os 64 px e o `Interacoes.Aceita` cobra que o verbo pertenca ao tipo.
			case "enterrar": Enterrar(pl, arg); return true;   // `arg` = o que foi escrito na caixa (vazio = o padrao do DM)
			case "lapide_ler": LerALapide(pl); return true;

			case "treinar_saco": TreinarNoSaco(pl); return true;
			case "maq_info": InfoDaMaquina(pl); return true;

			// A DRILL (`GameServer.Drill.cs`): o painel pergunta o estado, e o dono coleta e melhora. Como as
			// outras maquinas, o alcance e conferido la dentro, pelo `ObraQueAceita`.
			case Drill.VerboVer:
			case Drill.VerboInfo:
			case Drill.VerboColetar:
			case Drill.VerboMelhorar:
				return ComandoDeDrill(pl, cmd, arg);

			// A NAVE. Prefixo `nave_` e arquivo proprio (`GameServer.Nave.cs`) pela mesma razao do
			// banco: e um sistema com registro proprio (a nave NAO e uma `Obra` -- ver o cabecalho
			// de la) e nao meia duzia de `case`.
			//
			// ELA NAO PASSA PELO `ObraQueAceita`, e nao poderia: aquele varre `_noChao` filtrando
			// por NOME de zona, que e justamente o defeito que a nave nao pode herdar. O alcance e
			// conferido la dentro, contra a `ZoneKey` inteira.
			case "nave_usar":
			case "nave_lancar":
			case "nave_melhorar":
			case "nave_info":
			case "nave_pegar":
			case "nave_recondicionar":
			case "nave_abastecer":   // (2026-10-18) o combustivel -- ver `GameServer.Combustivel.cs`
			case "nave_tanque":      // (2026-10-31, o pedido 209) o tanque maior -- idem
			// A CAMADA 2 entra pelo MESMO canal, e nao por um paralelo: `nave_embarcar` e
			// `nave_pilotar` sao a mesma familia de "mexer com a nave" que `nave_usar`, e o despacho
			// de la ja sabe separar as tres naves. Um segundo `case` aqui pra cada verbo novo faria
			// desta lista o lugar que esquece um.
			case "nave_embarcar":
			case "nave_sair":
			case "nave_observar":
			case "nave_pilotar":
			case "nave_senha":
				return ComandoDeNave(pl, cmd, arg);

			// A PORTA DA SALA DO TEMPO. Ela e mobilia como o banco e a macieira, mas o que ela FAZ
			// e um sistema inteiro (autorizacao, recarga, lotacao, prisao) -- por isso mora em
			// arquivo proprio, pela mesma razao do banco. Ver `GameServer.SalaDoTempo.cs`.
			//
			// OS DOIS VERBOS DO GUARDIAO ENTRAM PELO MESMO CANAL de proposito: eles nao dependem
			// de estar perto da porta (o Guardiao autoriza de onde estiver, e solta quem esta a um
			// mapa de distancia), mas sao a MESMA regra -- separa-los em dois despachos seria a
			// tranca num arquivo e a chave noutro.
			case "sala_entrar":
			case "sala_regras":
			case "sala_autorizar":
			case "sala_soltar":
				return ComandoDaSalaDoTempo(pl, cmd, arg);

			// A PORTA ERGUIDA (`GameServer.Blocos.cs`): digitar a senha, bater, e o dono trocar a senha.
			// Como a nave e o cadaver, ela NAO passa pelo `ObraQueAceita` -- nao e uma obra, e um bloco
			// da base de alguem --, e o alcance e conferido la dentro, contra a celula dela.
			case "porta_senha":
			case "porta_bater":
			case "porta_trocar":
				return ComandoDePortaErguida(pl, cmd, arg);

			// A AGUA ULTRA DIVINA DO MIRANTE (`GameServer.AguaSagrada.cs`). Mobilia de mapa, como a porta da Sala
			// do Tempo -- e o alcance e conferido la dentro, pelo `ObraQueAceita`.
			case AguaSagrada.VerboBeber:
			case AguaSagrada.VerboSobre:
				return ComandoDaAguaSagrada(pl, cmd);

			// BILLS E WHIS, parados na casa deles (`GameServer.BillsTreino.cs`): treinar, desafiar pelo titulo, parar.
			// Sao CORPOS e nao obras -- o alcance, o lugar e o estado de quem pede sao conferidos la dentro.
			case Jandirus.Core.Npc.BillsEWhis.VerboTreinarComWhis:
			case Jandirus.Core.Npc.BillsEWhis.VerboTreinarComBills:
			case Jandirus.Core.Npc.BillsEWhis.VerboDesafiar:
			case Jandirus.Core.Npc.BillsEWhis.VerboParar:
				return ComandoDeBills(pl, cmd, arg);

			default: return ComandoDeRegenerador(pl, cmd, arg) || ComandoDeGravidade(pl, cmd, arg)
							|| ComandoDeTechPortada(pl, cmd, arg);   // (v0.2.1) as maquinas do lote da tech -- `GameServer.TechDeBolso.cs`
		}
	}

	// (2026-12-17, o pedido 422) A celula continua solida. O E usa o alcance normal e confere a obra do elo na hora do clique.
	private void UsarANaveDoBabidi422(ServerPlayer pl)
	{
		if (!EhJogador(pl)) return;
		if (Array.Find(_cadeia, e => e.Id == "boo") is not { } elo || !pl.Zone.Equals(Jandirus.Core.World.ZoneKey.Premade(elo.Planeta))
			|| ObraQueAceita(pl, Interacoes.VerboDaNave422) is not { } nave || !ReferenceEquals(nave, NaveDoEloNoMundo(elo)))
		{
			Avisar(pl, "Aproxime-se da nave do Babidi para entrar.");
			return;
		}
		if (_sagas.Do(elo.Id) is not { Disparou: true, TemNave: true, Fase: Jandirus.Core.Npc.FaseDaSaga.EmCurso } est
			|| PrimeiroDaNave422(est) is { DiasRestantes: > 0 })
		{
			Avisar(pl, "A nave do Babidi ainda está fechada. Espere o aviso de abertura.");
			return;
		}
		if (pl.Ficha.dead || !PodeMexerOCorpo(pl) || pl.Deitado || EstaPilotando(pl.Id) || Agarrado(pl) || AgarradoQueViaja(pl) != null)
		{
			Avisar(pl, "Você precisa estar livre para entrar na nave do Babidi.");
			return;
		}
		if (PorQueNaoSaiDaqui(pl) is { Length: > 0 } impedimento) { Avisar(pl, impedimento); return; }
		EntrarNoDuelo422(pl);
	}

	// =====================================================================
	// AS MAQUINAS DE TREINO E DE CURA
	// =====================================================================
	/// <summary>
	/// QUANTO O SACO DE PANCADA MULTIPLICA O TREINO. O original diz "dobra os ganhos".
	///
	/// O BONUS E LIGADO/DESLIGADO pela PRESENCA, e nao por um estado guardado: se voce esta perto de
	/// um saco aparafusado, treinar rende o dobro. Guardar "estou treinando no saco" num campo seria
	/// um estado que fica preso quando o jogador anda pra longe.
	/// </summary>
	private const double DobraDoSaco = 2;

	private void TreinarNoSaco(ServerPlayer pl)
	{
		Obra? saco = ObraQueAceita(pl, "treinar_saco");
		if (saco == null) { Avisar(pl, "não há saco de pancada por perto."); return; }
		// (2026-10-27, o pedido 136) o saco que ja estava numa Sala do Tempo nao rende -- ver `BonusDeTreinoPerto`. (2026-10-29, o pedido 164)
		// nem o da zona segura de quem nasce: `PorQueNaoRende`.
		if (PorQueNaoRende(saco) is { } naoRende) { Avisar(pl, naoRende); return; }
		if (!saco.Aparafusada) { Avisar(pl, "aparafuse o saco antes de bater nele."); return; }

		Avisar(pl, "você começa a bater no saco. Enquanto estiver por perto, o treino rende o dobro.");
	}

	/// <summary>
	/// O BONUS DE TREINO DAS MAQUINAS, olhado na hora do ganho.
	///
	/// Devolve o multiplicador que o saco de pancada por perto concede -- 1 quando nao ha nenhum.
	/// Quem chama e o tique de treino, e por isso ele e barato: uma varredura das obras da zona.
	/// </summary>
	private double BonusDeTreinoPerto(ServerPlayer pl)
	{
		foreach (Obra o in _noChao)
		{
			if (!o.Zona.Equals(pl.Zone) || !o.Aparafusada) continue;
			if (o.Tipo is not ("Punching_Bag" or "Punching_Machine")) continue;
			// (2026-10-27, o pedido 136) o saco e a maquina de socos que ja estavam numa Sala do Tempo nao dobram o treino la dentro -- (2026-10-29,
			// o pedido 164) nem na zona segura de quem nasce: `PorQueNaoRende`
			if (PorQueNaoRende(o) != null) continue;
			if (Math.Abs(o.X - pl.Pos.X) > AlcanceDeUso || Math.Abs(o.Y - pl.Pos.Y) > AlcanceDeUso) continue;
			return DobraDoSaco;
		}
		return 1;
	}

	/// <summary>O "ver estado" do CAMPO BIO -- o do regenerador e o `regen_info`, em `GameServer.Regenerador.cs`.</summary>
	private void InfoDaMaquina(ServerPlayer pl)
	{
		Obra? m = ObraQueAceita(pl, "maq_info");
		if (m == null) { Avisar(pl, "não há máquina por perto."); return; }

		Avisar(pl, $"-- {NomeDaObra(m)} --");
		Avisar(pl, m.Aparafusada
			? "  aparafusada: está trabalhando."
			: "  solta: aparafuse pra ela funcionar.");
		Avisar(pl, $"  cura quem estiver a até {RaioDoCampoBio / 32} tiles.");
	}

	// =====================================================================
	// CURA PASSIVA -- o Campo Bio
	// =====================================================================
	/// <summary>O campo bio cura num raio largo -- e uma torre, nao uma cama.</summary>
	private const float RaioDoCampoBio = 20 * 32f;

	private const double CuraDoCampoPorSegundo = 0.6;

	/// <summary>
	/// O CAMPO BIO TRABALHA SOZINHO -- ninguem o "usa".
	///
	/// ELE NAO CURA EM COMBATE, pela mesma razao da regeneracao passiva e dos remedios: uma torre que
	/// cura no meio da briga faz a briga nao acabar.
	///
	/// O REGENERADOR MORAVA NESTE MESMO LACO, achatado (3 de vida por segundo a um tile, e um membro de
	/// volta a cada 300 s). Saiu daqui em 2026-10-09 e virou a maquina do original, com interruptor,
	/// bateria e pulso -- `GameServer.Regenerador.cs`.
	/// </summary>
	private void TickDoCampoBio(double dt)
	{
		foreach (ServerPlayer pl in _players.Values)
		{
			if (CaidoPelaMorte(pl) || pl.Combate is not { } c) continue;
			if (c.EmCombate > 0 || pl.Ficha.HP >= 99.99) continue;
			// (2026-10-19) AO LEME A TORRE NAO ALCANCA: o casco isola quem pilota, do que fere e do que cura -- ver `GameServer.Leme.cs`.
			if (!LemeNoCampoBioDeTeste && CascoIsola(pl)) continue;

			double cura = 0;
			foreach (Obra o in _noChao)
			{
				if (o.Tipo != "Bio_Field" || !o.Aparafusada || !o.Zona.Equals(pl.Zone)) continue;
				if (Math.Abs(o.X - pl.Pos.X) > RaioDoCampoBio || Math.Abs(o.Y - pl.Pos.Y) > RaioDoCampoBio) continue;
				cura += CuraDoCampoPorSegundo;
			}

			if (cura <= 0) continue;   // longe de qualquer torre
			c.Corpo.Curar(cura * dt);
			c.SincronizarVida();
		}
	}


	/// <summary>
	/// PERTO DE QUE TIPO EU ESTOU? Devolve a obra mais proxima que aceita este verbo.
	///
	/// A busca e POR VERBO, e nao "a obra mais perto": com um banco e uma arvore lado a lado, pedir
	/// "colher" tem que achar a ARVORE, mesmo que o banco esteja um pixel mais perto.
	/// </summary>
	private Obra? ObraQueAceita(ServerPlayer pl, string verbo) => _noChao
		.Where(o => o.Zona.Equals(pl.Zone) && Interacoes.Aceita(o.Tipo, verbo))
		.OrderBy(o => (o.X - pl.Pos.X) * (o.X - pl.Pos.X) + (o.Y - pl.Pos.Y) * (o.Y - pl.Pos.Y))
		.FirstOrDefault(o => Math.Abs(o.X - pl.Pos.X) <= AlcanceDeUso
						  && Math.Abs(o.Y - pl.Pos.Y) <= AlcanceDeUso);

	// =====================================================================
	// A ARVORE DE MACA
	// =====================================================================
	/// <summary>
	/// QUANTAS MACAS UMA ARVORE CARREGA, e o quanto ela repoe de cada vez.
	///
	/// Numeros do original (`Plants.dm:59-75`): dez de teto, e a cada meio minuto ha metade de
	/// chance de brotarem mais tres. O sorteio importa -- sem ele a arvore vira uma torneira com
	/// vazao conhecida, e o jogador aprende a voltar no relogio em vez de passar por ela.
	/// </summary>
	private const int MacasPorArvore = 10;
	private const int MacasQueBrotam = 3;
	private const double ChanceDeBrotar = 0.50;
	private const long MsEntreBrotos = 50_000;

	/// <summary>
	/// QUANTAS MACAS CADA ARVORE AINDA TEM, por id de obra.
	///
	/// EM MEMORIA, e nao no `mundo.json`. Uma arvore que volta cheia depois de um reinicio e o
	/// comportamento do original (o `appleCount` do DM e `var` de objeto, e o mapa e recarregado a
	/// cada boot), e gravar isso poria estado de fruta no arquivo que guarda as CONSTRUCOES dos
	/// jogadores -- duas vidas uteis muito diferentes no mesmo arquivo.
	/// </summary>
	private readonly Dictionary<int, int> _macas = [];
	private long _proximoBroto;

	/// <summary>Quantas macas esta arvore tem agora. Arvore que nunca foi colhida esta cheia.</summary>
	private int MacasDe(int id) => _macas.TryGetValue(id, out int n) ? n : MacasPorArvore;

	private void Colher(ServerPlayer pl)
	{
		Obra? arvore = ObraQueAceita(pl, "colher");
		if (arvore == null) { Avisar(pl, "não há nada por perto pra colher."); return; }

		int restam = MacasDe(arvore.Id);
		if (restam <= 0)
		{
			Avisar(pl, "esta árvore está sem frutas. Volte daqui a pouco.");
			return;
		}

		// A MOCHILA PRIMEIRO, e a arvore depois. Se nao couber, a maca nao pode sair do galho --
		// tirar antes e descobrir que nao cabe seria destruir a fruta.
		if (!Guardar(pl, Jandirus.Core.Items.CatalogoDeItens.Maca)) return;

		_macas[arvore.Id] = restam - 1;
		Avisar(pl, $"você colhe uma maçã. {restam - 1} ainda pendem do galho.");
	}

	/// <summary>
	/// AS ARVORES REPOEM, de meio em meio minuto e por sorteio.
	///
	/// UM RELOGIO SO PRO MUNDO INTEIRO, e nao um por arvore: o original tinha um `spawn` recursivo
	/// por objeto, o que num mapa com centenas de arvores seriam centenas de laços. Aqui uma
	/// passada varre as que foram colhidas -- e so elas estao no dicionario.
	/// </summary>
	private void TickDasArvores()
	{
		long agora = NowMs();
		if (agora < _proximoBroto) return;
		_proximoBroto = agora + MsEntreBrotos;

		foreach (int id in _macas.Keys.ToList())
		{
			if (_macas[id] >= MacasPorArvore) { _macas.Remove(id); continue; }
			if (_rng.NextDouble() >= ChanceDeBrotar) continue;
			_macas[id] = Math.Min(_macas[id] + MacasQueBrotam, MacasPorArvore);
		}
	}
}
