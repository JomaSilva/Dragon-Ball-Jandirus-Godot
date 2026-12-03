using Godot;
using Jandirus.Core.Forms;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

/// <summary>
/// `--diagcutscene`: A CUTSCENE DA PRIMEIRA TRANSFORMACAO E A ESFERA DE CORES INVERTIDAS, NA TELA (2026-11-16, o pedido 236). O dono:
/// *"melhore as cinematicas das transformaçoes quando se transforma pela primeira vez, com jogos de cameras, efeitos de proximidade,
/// colocando aquelas 2 barras pretas no topo da tela pra parecer uma cutscene mesmo etc. e nas transformaçoes de LSSJ faça uma esfera de
/// shaders (todos q estao no local veem isso) q se expande, e tudo dessa esfera fica com as cores invertidas, e dps outra esfera pulsa
/// fazendo as cores voltarem, e fica nessa ate o fim da cinematica ao qual as cores ficam normais, sendo so um efeito da primeira vez q
/// transforma"*. Perguntado: *"Só de quem transforma"* (as faixas e a camera), *"Cortes secos, em degraus"* (o zoom) e *"Legendary e
/// Legendary Primal"* (a esfera).
///
/// O robo e o jogador do host:
///   C0. o Core, sem tela: so as dez estreias lendarias tem a esfera (nenhuma encurtada, nenhuma outra forma), cada uma e a cena do DM com
///       a bandeira no primeiro anel de choque; os ciclos da esfera (um nasce na virada, o ultimo fecha antes do fim); os planos de camera
///       de TODA estreia do catalogo (comecam com a cena, cada corte muda o enquadre, o aberto na virada, o normal no fim); a tabela de
///       zoom inteiro; quem tem cutscene (so a estreia, fora o Oozaru); as faixas no relogio;
///   C1. a estreia do Wrathful no MEU corpo, pelo caminho do pacote (`World.AoMudarForma`) e no relogio de verdade, com foto de cada
///       momento: as faixas entram (o HUD por baixo, o chat por cima), a camera corta perto / rosto / aberto / colado em zoom inteiro, a
///       esfera nasce aos 6 s, inverte, a segunda devolve, a ultima nasce na virada, e no fim tudo volta -- camera, faixas e cores;
///   C2. a ENCURTADA da mesma forma nao tem cutscene nem esfera (so na primeira vez);
///   C3. quem ASSISTE (a cena no corpo de outro, a tres tiles) nao ganha faixa nem camera -- e ve a esfera, em volta do outro;
///   C4. a regua de pixel, vista de fora (a cena a nove tiles, a camera parada, o relogio da cena na mao): dentro da esfera cada ponto
///       do mundo e o negativo da foto de antes, fora dela nada muda, a barra de Ki e o chat nao invertem, o aro escuro esta na frente, a
///       segunda esfera devolve as cores por dentro, e no fim do ciclo a foto e a de antes;
///   C5. a cena interrompida no meio devolve a camera e some com as faixas e a esfera;
///   C6. uma estreia que nao e lendaria (o SSJ1) tem cutscene e nao tem esfera; e o chao solto mede a tela do plano aberto;
///   C7. no SSJ2 a cutscene so comeca quando o preludio acaba;
///   C10. (2026-11-17) a interface SAI DA TELA, e nao e apagada: a pausa aberta no meio da cutscene aparece (a camada dela, fechada, nunca
///        saiu); a tela que estava aberta sai e volta a ser do dono quando ele mexe nela (uma tela de bancada, e o menu P -- que fechado
///        no meio da cena nao volta aceso no fim); a camada de fundo sai mesmo sem mostrar nada e nao volta quando acende; a camada que
///        morre no meio nao derruba a cena; o chat volta enquanto quem joga digita, por cima da faixa de baixo -- e a tela em que ele
///        digita num campo de texto volta a ser dele; o QTE do embate e o anel do treino focado nao saem; a dica "[E]" nao acende
///        sozinha no meio da cena;
///   C12. a camada que morre junto com a cena (a primeira da lista do que volta) nao estraga a volta das outras;
///   C13. (2026-11-17) o ensaio do aquecimento abre e fecha a cutscene: o codigo dela ja rodou antes de a primeira estreia nascer e nao
///        deixou nada fora do lugar; a porta do ensaio, chamada com a interface na tela, a devolve na mesma chamada; e com uma cutscene
///        em curso o ensaio nao roda (a regua C13e, no meio do bloco C10);
///   C14. (2026-11-17) a esfera tambem passa pelo aquecimento: a fila dele segura o shader dela quando o roteiro comeca, e a primeira
///        esfera do processo (a do C1) nao monta pipeline nenhuma;
///   C11. a saida da cena que para no primeiro passo: a camera e a interface ja voltaram.
///   C15. (2026-11-28, o pedido 263) o X no meio da estreia, PELO SERVIDOR e no relogio de verdade (o dono: *"Ignorar o X"*): mandado
///        aos 4 s pelo pacote da tecla, nao faz nada -- a transformacao segue, e quando o servidor solta o corpo as duas pontas estao
///        no Super Saiyajin; solto o corpo, o mesmo pacote devolve a base; e a cena acaba sem deixar no boneco o cabelo de uma forma
///        que o servidor nao tem. (2026-11-28, o pedido 264: *"Sim, em toda cena"*) E na cena ENCURTADA tambem -- as reguas C15f e C15g.
///   C16. (2026-11-29, o pedido 267) o C duplo e a tecla de forma no meio da cena, PELO SERVIDOR e no relogio de verdade (o dono:
///        *"Ignorar, como o X"*): nao fazem nada -- o servidor fica na forma e em cena, e o boneco com uma cena so; solto o corpo, voltam
///        a valer. E a forma TROCADA pelo servidor no meio de uma cena (o X no instante em que ele solta o corpo, o admin): a cena que
///        ainda fosse virar depois de a forma nova estar vestida acaba ali, sem vestir a dela, e a trava da pose fica com a cena nova;
///        a que vira antes segue ate o fim. As guardas (montadas a mao): a cena da mesma forma, a do Oozaru e a sem forma nao acabam.
///   C17. (2026-11-30, o pedido 269) a frase do gesto ignorado NA PROPRIA CENA (o dono: *"Mostrar na cena"*): na estreia, com o chat fora
///        da tela, o X ignorado escreve a frase no meio da faixa de baixo (as reguas C15b2 a C15b7, pelo servidor, com a porta da cena e
///        a foto); ela sai sozinha, so ela aparece (nem outro recado, nem a mesma frase dita por alguem), uma segunda chegada recomeca
///        o tempo, e a cena que acaba deixa de ouvir o chat (C15e2); em ingles a faixa mostra a inglesa (C17a); a que chega no preludio
///        do SSJ2 espera o preludio (C17b); com o menu P aberto por cima ela continua a vista (C10f2); a cena curta, com o chat na
///        tela, nao a escreve (C16a2); o relogio da frase, no Core (C0h); e ela entra com a faixa (C10f3).
/// Cada regra tem o defeito injetado dela, e a mesma regua reprova.
///
///     Godot --janela -- --host --rede 13120 --campoteste 12 --horateste 0.5 --semfauna --diagcutscene --raca Saiyan --conta bancada_cutscene --nome Cutscene
/// </summary>
public partial class RoboDaCutscene : Node
{
	private const int T = Jandirus.Core.World.ZoneCollision.TileSize;

	private int _ok, _falha, _fotos;
	private readonly List<string> _reprovadas = [];
	private Transformacao? _cena;

	/// <summary>O corpo de OUTRO, forjado no mundo: a tres tiles (C3) e a nove (C4). A cena so pergunta onde ele esta.</summary>
	private Node2D? _outro;

	private static void Nota(string s) => GD.Print("[dcutscene] " + s);

	private void Checa(string oque, bool passou, string detalhe = "")
	{
		Nota((passou ? "  OK     " : "  FALHA  ") + oque + (detalhe.Length > 0 ? $"   [{detalhe}]" : ""));
		if (passou) _ok++;
		else { _falha++; _reprovadas.Add(oque); }
	}

	private static GameClient? C => GameClient.Instance;
	private static bool SemJanela => DisplayServer.GetName() == "headless";

	public override void _Ready() => _ = Rodar();

	/// <summary>Uma excecao no roteiro e um vermelho com placar, e nao uma bancada muda ate o prazo.</summary>
	private async Tarefa Rodar()
	{
		try { await Percurso(); }
		catch (Exception e)
		{
			Checa("o roteiro correu ate o fim sem lancar excecao", false, $"{e.GetType().Name}: {e.Message}");
			Nota(e.ToString());
			Encerrar(3);
		}
	}

	private void DesligarOsDefeitos()
	{
		Cinematicas.EstreiasLendariasDeAntesDeTeste = false;
		Cutscene.EmTodaCenaDeTeste = false;
		Transformacao.SemCutsceneDeTeste = Transformacao.CutscenePraQuemAssisteDeTeste = false;
		Transformacao.EsferaSoDeQuemViraDeTeste = Transformacao.CutsceneNaoDevolveDeTeste = Transformacao.InterfaceNaCutsceneDeTeste = false;
		Transformacao.TelaFechadaSaiDaTelaDeTeste = Transformacao.DigitaAsCegasDeTeste = Transformacao.FaixasPorCimaDoChatDeTeste = false;
		Transformacao.SaidaQuebradaDeTeste = Transformacao.VoltaSemConferirDeTeste = MenuDeInteracao.DicaNaCutsceneDeTeste = false;
		Transformacao.EnsaioNaoFechaDeTeste = Transformacao.EnsaioComCutsceneEmCursoDeTeste = false;
		World.CameraDaCutsceneDesligadaDeTeste = World.LockOnPorBaixoDaCutsceneDeTeste = false;
	}

	public override void _ExitTree() => DesligarOsDefeitos();

	private void Encerrar(int codigo)
	{
		DesligarOsDefeitos();
		Descartar(_cena);
		FundoDaEstreia.Ativo?.Fechar();
		if (_outro != null && IsInstanceValid(_outro)) _outro.Free();
		if (Chat.Digitando) Tecla(Key.Escape);
		if (PauseMenu.Instancia is { Aberto: true } pausaAberta) pausaAberta.Fechar();
		if (MenuJogo.Aberto) MenuJogo.Instancia?.Fechar();
		World.Instancia?.PararDeTeste();
		Nota("==================================================================================");
		Nota($" PLACAR: {_ok} OK, {_falha} FALHA(S)");
		foreach (string r in _reprovadas) Nota("   FALHA  " + r);
		Nota(_falha == 0 ? "===== TUDO OK =====" : $"===== {_falha} FALHA(S) =====");
		GetTree().Quit(codigo);
	}

	// =====================================================================
	// O ROTEIRO
	// =====================================================================
	private async Tarefa Percurso()
	{
		Nota("==================================================================================");
		Nota(" A CUTSCENE DA PRIMEIRA TRANSFORMACAO -- as faixas, a camera em cortes, e a esfera de cores invertidas do LSSJ");
		Nota("==================================================================================");

		OCore();

		bool pronto = await Ate(() => C is { Connected: true, LocalId: > 0 } c && c.Atributos.Raca is { Length: > 0 }
									  && World.Instancia != null && Hud.Instancia != null && Chat.Instancia != null, 90);
		Checa("o mundo chegou (conexao, ficha lenta, painel e chat de pe)", pronto);
		if (!pronto || C is not { } cli || World.Instancia is not { } mundo || Hud.Instancia is not { } hud || Chat.Instancia is not { } chat)
		{
			Encerrar(2);
			return;
		}
		// O ENSAIO DO LOBBY PRIMEIRO: os 9 s de pipelines dele no meio de uma cena atrasariam os quadros que este roteiro conta.
		await Ate(() => Aquecimento.Terminou && Aquecimento.Ensaiou, 60);
		// MEIO-DIA E CEU LIMPO NA ZONA DO ROBO: a regua de pixel compara a foto de dentro da esfera com a de antes, e a noite ou a chuva
		// mudariam o chao entre as duas.
		Jandirus.Server.GameServer.Instance?.CravarMeioDiaDaVariedade(cli.LocalId);
		await Segundos(4.0);
		// (2026-11-30, o pedido 269) O CARTAO DO JORNAL FORA DO ROTEIRO: a edicao do dia sai sozinha nos primeiros segundos do mundo, e o
		// cartao dela (`AvisoDoJornal`, 45 s na pilha dos pedidos) CONTA como interface a vista. Conforme caia antes ou depois da
		// contagem de baixo, as reguas que comparam "as mesmas camadas de antes" reprovavam sem defeito nenhum: visto na rodada `ad1`
		// (a passada do mutante `xn6`: o jornal saiu ANTES da contagem -- 7 camadas nela, 6 depois, e C1s, C2, C3, C5b, C5c e a do
		// defeito do C1r vermelhas); nas outras passadas do dia ele saiu logo depois dela. O cartao some assim que acende, ate o
		// roteiro acabar (o processo fecha com ele).
		if (AvisoDoJornal.Instancia is { } jornal)
		{
			jornal.VisibilityChanged += () => { if (jornal.Visible) jornal.Esconder(); };
			jornal.Esconder();
		}
		Node2D? corpo = mundo.CorpoDeTeste(cli.LocalId);
		Checa("(montagem) o corpo do robo esta na tela", corpo != null);
		if (corpo == null) { Encerrar(1); return; }
		Node atores = corpo.GetParent();
		int eu = cli.LocalId;
		int cheio = Boot.Config.Zoom;
		int perto = Cutscene.Zoom(Cutscene.Enquadre.Perto, cheio, Settings.ZoomMin), rosto = Cutscene.Zoom(Cutscene.Enquadre.Rosto, cheio, Settings.ZoomMin);
		int colado = Cutscene.Zoom(Cutscene.Enquadre.Colado, cheio, Settings.ZoomMin), aberto = Cutscene.Zoom(Cutscene.Enquadre.Aberto, cheio, Settings.ZoomMin);
		Checa("(montagem) o zoom do jogador e o de fabrica (3x) e o piso do menu e 2x: os enquadres sao 4x, 5x, 6x e 2x -- todos diferentes do dele",
			  cheio == 3 && Settings.ZoomMin == 2 && Math.Abs(mundo.ZoomDaCameraDeTeste - cheio) < 0.01f && perto == 4 && rosto == 5 && colado == 6 && aberto == 2,
			  $"zoom {cheio}, camera {mundo.ZoomDaCameraDeTeste:0.##}, piso {Settings.ZoomMin}; perto {perto}, rosto {rosto}, colado {colado}, aberto {aberto}");
		int interfaceAntes = InterfaceAVista();
		// (2026-11-17) O QUE O AQUECIMENTO DEIXOU, lido antes de qualquer cena do roteiro: as reguas C13, C13a e C14 o cobram la embaixo.
		int ensaiosDoLobby = Transformacao.EnsaiosDaCutsceneDeTeste;
		bool seguravaDepoisDoLobby = Transformacao.InterfaceForaDaTela;
		string foraDepoisDoLobby = string.Join(", ", Camadas().Where(Fora).Select(c => c.Name.ToString()));
		// (o shader da esfera: quem responde e a FILA do aquecimento, e nao o `ResourceLoader.HasCached` -- o ato do ensaio tambem o carrega,
		// e o que ele carregou fica no cache ate o coletor do .NET soltar o embrulho: a resposta dependeria de o coletor ja ter passado)
		bool shaderDaEsferaPreso = Aquecimento.SeguraDeTeste(Transformacao.CaminhoDoShaderDaEsfera);
		bool shaderDaEsferaNaMemoria = ResourceLoader.HasCached(Transformacao.CaminhoDoShaderDaEsfera);
		Checa("(montagem) antes de tudo a interface esta na tela: o painel (camada 1) e o chat (camada 2) acesos, no lugar e mostrando alguma coisa",
			  hud.Layer == 1 && hud.Visible && !Fora(hud) && chat.Layer == 2 && chat.Visible && !Fora(chat) && interfaceAntes >= 2,
			  $"{interfaceAntes} camada(s) de interface na tela");

		FormaDef wr = Catalogo.Def(Catalogo.IdWrathful)!, ssj1 = Catalogo.Def(Catalogo.IdSsj1)!, ssj2 = Catalogo.Def("ssj2")!;
		Cinematica eWr = Cinematicas.NoDegrau(wr, DegrauDeCena.Estreia)!;
		ushort b = Catalogo.Rede(Catalogo.IdBase);
		Vector2 visivel = GetViewport().GetVisibleRect().Size;
		float raioCheio(int zoom) => EsferaInvertida.RaioEmTiles * T * zoom;

		// linhas no chat, pra regua "o chat fica por cima da faixa" ter letra pra achar no rodape dele
		for (int i = 0; i < 12; i++) Chat.Sistema($"regua da cutscene, linha {i + 1}: o chat some com o resto da interface");
		await Segundos(0.5);

		// ======================================================== C1. a estreia do Wrathful no meu corpo, no relogio de verdade
		Nota("---- C1. a estreia do Wrathful no meu corpo, pelo caminho do pacote e no relogio de verdade ----");
		Image? f0 = await Foto("antes");
		mundo.AoMudarForma(eu, b, b, DegrauDeCena.Nenhuma);
		mundo.AoMudarForma(eu, b, wr.IdRede, DegrauDeCena.Estreia);
		_cena = CenaViva(atores);
		Checa("C1. a estreia nasce pelo `World.AoMudarForma` com o degrau `Estreia`: a cena e a estreia lendaria (a do DM com a esfera), e ela "
			  + "ABRIU A CUTSCENE nesta tela",
			  _cena != null && ReferenceEquals(_cena.CenaDeTeste, eWr) && _cena.CutsceneDeTeste,
			  $"cena {(_cena == null ? "nao nasceu" : "nasceu")}, cutscene {_cena?.CutsceneDeTeste}");
		if (_cena == null) { Encerrar(1); return; }

		await AteOSegundo(0.5);
		await Quadros(2);
		var cam05 = mundo.CameraDaCenaDeTeste;
		Checa("C1a. **A CAMERA E DA CENA DESDE O PRIMEIRO PLANO**: meio segundo depois a cutscene esta com a camera e pede o enquadre PERTO -- o "
			  + "zoom INTEIRO um degrau acima do do jogador",
			  cam05.Ligada && cam05.Zoom == perto, $"ligada {cam05.Ligada}, pede {cam05.Zoom}x (o do jogador e {cheio}x)");
		Checa("C1a2. ...e A CAMERA DE VERDADE ESTA NESSE ZOOM: o que a cena pede e o que o `World` escreve na camera",
			  Math.Abs(mundo.ZoomDaCameraDeTeste - perto) < 0.01f, $"a camera esta em {mundo.ZoomDaCameraDeTeste:0.##}x");

		await AteOSegundo(1.6);
		Image? f1 = await Foto("as-faixas-e-o-plano-perto");
		var fx = _cena.FaixasDeTeste;
		var pilha = _cena.PilhaDaCutsceneDeTeste;
		Checa("C1b. **AS DUAS FAIXAS PRETAS**: a 1,6 s estao inteiras na tela, em cima e embaixo, com a altura da cena de chegada de chefe (92 px)",
			  fx.NaTela && Math.Abs(fx.DeCima - Cutscene.AlturaDaFaixa) < 0.5f && Math.Abs(fx.DeBaixo - Cutscene.AlturaDaFaixa) < 0.5f,
			  $"na tela {fx.NaTela}, de cima {fx.DeCima:0.#} px, de baixo {fx.DeBaixo:0.#} px");
		Checa("C1b2. ...na camada 2: acima do mundo e dos efeitos de tela dele (a esfera mora na zero), abaixo dos menus (camada 3 em diante) que "
			  + "quem joga abrir no meio da cena", pilha.CamadaDasFaixas == 2 && pilha.CamadaDaEsfera == 0,
			  $"faixas na camada {pilha.CamadaDasFaixas}, esfera na {pilha.CamadaDaEsfera}");
		Checa("C1r. **TODA A INTERFACE SOME ENQUANTO A CUTSCENE DURA** (o dono: 'Esconder o painel' e, vendo a segunda rodada, 'Esconda toda a UI "
			  + "do jogo'): nenhuma camada de interface na tela -- o painel e o chat estao FORA dela (deslocados, e nao apagados: continuam acesos)",
			  InterfaceAVista() == 0 && Fora(hud) && Fora(chat) && hud.Visible && chat.Visible,
			  $"{InterfaceAVista()} camada(s) de interface na tela (eram {interfaceAntes}); painel em {hud.Offset}, chat em {chat.Offset}");
		Checa("C1t. ...e SO A INTERFACE: o veu do clima, o filtro do tempo parado, um filtro de tela da camada zero e as camadas da propria cena "
			  + "NAO sao interface (os efeitos de mundo ficam); o painel e o chat sao", OQueEDeInterface(hud, chat, _cena));
		if (f0 != null && f1 != null)
		{
			// o topo: a faixa inteira preta, inclusive onde o topo do painel estava (canto de cima a esquerda); o rodape da direita: preto
			float topoAntes = MaisClaro(f0, new Rect2(0.01f, 0.01f, 0.30f, 0.10f)), topo = MaisClaro(f1, new Rect2(0.01f, 0.01f, 0.98f, 0.10f));
			float rodapeDaDireita = MaisClaro(f1, new Rect2(0.50f, 0.90f, 0.49f, 0.09f));
			Checa("C1c. ...e na foto: a faixa de cima e PRETA de ponta a ponta (antes, o topo do painel estava ali), e o rodape da direita tambem",
				  topoAntes > 0.3f && topo < 0.06f && rodapeDaDireita < 0.06f,
				  $"o ponto mais claro do topo: {topoAntes:0.00} antes (o painel), {topo:0.00} agora; do rodape da direita: {rodapeDaDireita:0.00}");
			Color barraAntes = Media(f0, TrechoDaBarraDeNutricao(hud, f0)), barraAgora = Media(f1, TrechoDaBarraDeNutricao(hud, f1));
			Rect2 doChat = new(0.02f, 0.62f, 0.40f, 0.35f);
			int letrasAntes = Claros(f0, doChat, 0.55f), letras = Claros(f1, doChat, 0.55f);
			// (2026-12-01, o pedido 277) A BARRA QUE SE MEDE E A DE NUTRICAO, e nao mais a de Ki: no painel de luta o Ki subiu pra dentro
			// da faixa preta de cima (o miolo do 1o gomo a ~75 px do topo, a faixa tem 92), e ali a foto e preta com ou sem o painel -- a
			// metade "a barra saiu dali" nao mediria nada. A de nutricao fica a ~105 px do topo, no MUNDO: a mesma regua de antes (a cor
			// da barra antes, a do mundo agora, a mais de 0,2), num lugar onde ela ainda enxerga. O trecho so vale com a barra cheia nele.
			double nutricao = hud.BarraDeNutricao.PreenchimentoDeTeste;
			Checa("C1r2. ...e na foto: onde ficava a barra de nutricao (abaixo da faixa preta) agora e o mundo, onde ficava o chat nao ha mais "
				  + "letra, e a faixa de baixo e preta de ponta a ponta",
				  nutricao >= 0.4 && Distancia(barraAntes, barraAgora) > 0.2f && letrasAntes > 200 && letras < letrasAntes / 20
				  && MaisClaro(f1, new Rect2(0.01f, 0.90f, 0.98f, 0.09f)) < 0.06f,
				  $"barra de nutricao (cheia a {nutricao:0.00}) {Txt(barraAntes)} -> {Txt(barraAgora)}; letras claras do chat {letrasAntes} -> {letras}");
			Color meio = Media(f1, new Vector2(0.30f, 0.40f));
			Checa("C1e. ...e o meio da tela continua o jogo (nao e preto)", Lum(meio) > 0.12f, Txt(meio));
		}

		await AteOSegundo(4.7);
		await Quadros(2);
		await Foto("o-plano-do-rosto");
		Checa("C1f. **CORTE PRO ROSTO** no beat dos 4,0 s: o zoom e o do enquadre ROSTO, dois degraus acima do do jogador, inteiro",
			  mundo.CameraDaCenaDeTeste.Zoom == rosto && Math.Abs(mundo.ZoomDaCameraDeTeste - rosto) < 0.01f, $"{mundo.ZoomDaCameraDeTeste:0.##}x");

		// (2026-11-17) A PRIMEIRA ESFERA DO PROCESSO: quantas pipelines 2D o motor monta do plano do rosto ate ela estar na tela (o C14b)
		ulong pipelinesAntesDaEsfera = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsCanvas);
		bool esferaPorNascer = !_cena.EsferaDeTeste.NaTela && _cena.CiclosDaEsferaDeTeste.Length == 0;
		await AteOSegundo(6.5);
		ulong pipelinesComAEsfera = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.PipelineCompilationsCanvas) - pipelinesAntesDaEsfera;
		await Quadros(2);
		var e65 = _cena.EsferaDeTeste;
		await Foto("a-esfera-nascendo-no-plano-aberto");
		Checa("C1g. **CORTE PRO PLANO ABERTO** no primeiro anel de choque (6,0 s): o zoom desce um degrau abaixo do do jogador, sem passar do piso",
			  mundo.CameraDaCenaDeTeste.Zoom == aberto && Math.Abs(mundo.ZoomDaCameraDeTeste - aberto) < 0.01f, $"{mundo.ZoomDaCameraDeTeste:0.##}x");
		Checa("C1h. **A ESFERA NASCE COM O ANEL** e esta CRESCENDO: meio segundo depois dos 6,0 s o quad esta a vista, a frente de fora a meio "
			  + "caminho do raio cheio e a de dentro ainda nao existe -- com o aro escuro e o centro no corpo",
			  e65.NaTela && e65.DeFora > 0.2f * raioCheio(aberto) && e65.DeFora < 0.95f * raioCheio(aberto) && e65.DeDentro == 0f && e65.Aro > 1f
			  && e65.Centro.DistanceTo(visivel / 2f) < 40f,
			  $"a vista {e65.NaTela}, de fora {e65.DeFora:0} px (cheio {raioCheio(aberto):0}), de dentro {e65.DeDentro:0}, aro {e65.Aro:0.#} px, centro {e65.Centro}");

		Checa("C14. **O AQUECIMENTO SEGURA O SHADER DA ESFERA**: quando o roteiro comecou a fila dele ja o tinha pedido e recolhido -- esta na "
			  + "memoria, e a primeira estreia lendaria do processo nao o le do disco no quadro em que nasce",
			  shaderDaEsferaPreso && shaderDaEsferaNaMemoria, $"preso pela fila {shaderDaEsferaPreso}, na memoria {shaderDaEsferaNaMemoria}");
		Checa("C14b. **A PRIMEIRA ESFERA DO PROCESSO NAO MONTA PIPELINE**: do plano do rosto (4,7 s, a esfera ainda por armar) ate ela estar na "
			  + "tela (6,5 s; ela nasce aos 6,0) o motor nao montou nenhuma pipeline 2D -- a dela ja vinha montada do palco do aquecimento",
			  esferaPorNascer && pipelinesComAEsfera == 0 && _cena.EsferaDeTeste.NaTela,
			  $"{pipelinesComAEsfera} pipeline(s) 2D montada(s) dos 4,7 aos 6,5 s; por armar no comeco da janela: {esferaPorNascer}");
		await AteOSegundo(7.8);
		var e78 = _cena.EsferaDeTeste;
		await Foto("tudo-invertido");
		Checa("C1i. ...e CHEGA AO RAIO CHEIO (12 tiles) e fica: aos 7,8 s a frente de fora esta no raio cheio e a de dentro nao nasceu -- a tela "
			  + "inteira de quem vira esta em negativo",
			  e78.NaTela && Math.Abs(e78.DeFora - raioCheio(aberto)) < 1f && e78.DeDentro == 0f, $"de fora {e78.DeFora:0} px, de dentro {e78.DeDentro:0}");

		double volta1 = _cena.CiclosDaEsferaDeTeste.Length > 0 ? _cena.CiclosDaEsferaDeTeste[0].Volta : -1;
		await AteOSegundo(volta1 + 0.18);
		var ePulso = _cena.EsferaDeTeste;
		await Foto("a-segunda-esfera-devolve-as-cores");
		Checa("C1j. **A SEGUNDA ESFERA PULSA** e devolve as cores por dentro: logo depois da volta do primeiro ciclo a frente de dentro esta entre "
			  + "o corpo e a de fora, que continua no raio cheio",
			  volta1 > 0 && ePulso.NaTela && ePulso.DeDentro > 0f && ePulso.DeDentro < ePulso.DeFora && Math.Abs(ePulso.DeFora - raioCheio(aberto)) < 1f,
			  $"volta aos {volta1:0.00} s; de dentro {ePulso.DeDentro:0} px, de fora {ePulso.DeFora:0} px");

		await AteOSegundo(9.2);
		Checa("C1k. ...e quando a segunda alcanca a primeira AS DUAS SOMEM: aos 9,2 s nao ha esfera (o quad apagado), ate a proxima", !_cena.EsferaDeTeste.NaTela);

		await AteOSegundo(10.4);
		await Quadros(2);
		var cam104 = mundo.CameraDaCenaDeTeste;
		await AteOSegundo(11.6);
		await Quadros(2);
		var cam116 = mundo.CameraDaCenaDeTeste;
		Checa("C1l. **O QUE DESLIZA E SO O DESLOCAMENTO**: no plano perto dos 10 s o zoom fica parado no inteiro dele e a camera anda de lado -- "
			  + "o deslocamento muda entre 10,4 s e 11,6 s, sempre num ponto da grade da tela (multiplo de 1/zoom)",
			  cam104.Zoom == perto && cam116.Zoom == perto && Math.Abs(cam116.Desloc.X - cam104.Desloc.X) > 0.5f
			  && NaGrade(cam104.Desloc, perto) && NaGrade(cam116.Desloc, perto) && Math.Abs(mundo.ZoomDaCameraDeTeste - perto) < 0.01f,
			  $"{cam104.Desloc} -> {cam116.Desloc}, no zoom {cam116.Zoom}x");

		await AteOSegundo(27.1);
		await Quadros(2);
		await Foto("colado-antes-da-virada");
		Checa("C1m. **COLADO NO ROSTO ANTES DA VIRADA** (1,4 s antes dela): o enquadre mais fechado, tres degraus acima do do jogador",
			  mundo.CameraDaCenaDeTeste.Zoom == colado && Math.Abs(mundo.ZoomDaCameraDeTeste - colado) < 0.01f, $"{mundo.ZoomDaCameraDeTeste:0.##}x");

		await AteOSegundo(28.45);
		await Quadros(2);
		var e284 = _cena.EsferaDeTeste;
		await Foto("a-virada-no-plano-aberto");
		Checa("C1n. **A VIRADA ABRE** -- o estouro: a camera no plano aberto",
			  mundo.CameraDaCenaDeTeste.Zoom == aberto && Math.Abs(mundo.ZoomDaCameraDeTeste - aberto) < 0.01f, $"{mundo.ZoomDaCameraDeTeste:0.##}x");
		float cheioAgora = EsferaInvertida.RaioEmTiles * T * mundo.ZoomDaCameraDeTeste;
		Checa("C1n2. ...e A ULTIMA ESFERA NASCE NA VIRADA: meio segundo depois dela a frente de fora ainda esta crescendo, e a de dentro nao existe",
			  e284.NaTela && e284.DeFora > 0f && e284.DeFora < 0.95f * cheioAgora && e284.DeDentro == 0f,
			  $"esfera a vista {e284.NaTela}, de fora {e284.DeFora:0} px (o raio cheio neste zoom e {cheioAgora:0})");

		await AteOSegundo(30.45);
		await Quadros(2);
		var fxSaindo = _cena.FaixasDeTeste;
		await Foto("a-camera-voltou-e-as-faixas-saem");
		Checa("C1o. **NO FIM A CAMERA VOLTA E AS FAIXAS SAEM**: a meio segundo do fim o zoom e o do jogador de novo, e as faixas estao no meio do "
			  + "caminho de saida",
			  Math.Abs(mundo.ZoomDaCameraDeTeste - cheio) < 0.01f && fxSaindo.NaTela && fxSaindo.DeCima > 2f && fxSaindo.DeCima < Cutscene.AlturaDaFaixa - 2f,
			  $"{mundo.ZoomDaCameraDeTeste:0.##}x; faixa de cima {fxSaindo.DeCima:0.#} px");

		bool acabou = await Ate(() => !IsInstanceValid(_cena) || !_cena.Rodando, 6);
		await Segundos(0.6);
		Image? f9 = await Foto("depois");
		var camFim = mundo.CameraDaCenaDeTeste;
		Checa("C1p. **E A CENA ACABA SEM DEIXAR NADA**: acabou sozinha, a camera e do jogador (o zoom dele, o deslocamento zerado), e nao sobrou "
			  + "camada de faixa nem de esfera na arvore",
			  acabou && !camFim.Ligada && Math.Abs(mundo.ZoomDaCameraDeTeste - cheio) < 0.01f && mundo.DeslocamentoDaCameraDeTeste.Length() < 0.5f
			  && CamadasDaCutsceneNaArvore() == 0,
			  $"acabou {acabou}, camera ligada {camFim.Ligada}, {mundo.ZoomDaCameraDeTeste:0.##}x, deslocamento {mundo.DeslocamentoDaCameraDeTeste}, "
			+ $"{CamadasDaCutsceneNaArvore()} camada(s)");
		Checa("C1s. ...e A INTERFACE VOLTA quando a cena acaba: as mesmas camadas de antes, com o painel e o chat no lugar",
			  InterfaceAVista() == interfaceAntes && !Fora(hud) && !Fora(chat) && hud.Offset == Vector2.Zero && chat.Offset == Vector2.Zero,
			  $"{InterfaceAVista()} camada(s) na tela (eram {interfaceAntes}); painel em {hud.Offset}, chat em {chat.Offset}");
		if (f0 != null && f9 != null)
		{
			float topo = MaisClaro(f9, new Rect2(0.01f, 0.01f, 0.30f, 0.10f));
			Color canto0 = Media(f0, CantoLivre), canto9 = Media(f9, CantoLivre);
			Checa("C1q. ...e na foto de depois o painel esta de volta no topo e o canto livre do mundo tem a cor de antes (nem preto, nem negativo)",
				  topo > 0.3f && Distancia(canto0, canto9) < 0.12f, $"topo {topo:0.00}; canto {Txt(canto0)} -> {Txt(canto9)}");
		}
		_cena = null;
		mundo.AoMudarForma(eu, wr.IdRede, b, DegrauDeCena.Nenhuma);
		await Segundos(0.5);

		// ======================================================== C2. a encurtada: sem cutscene, sem esfera
		Nota("---- C2. a encurtada do Wrathful: so a primeira vez tem cutscene e esfera ----");
		_cena = MudarNoMeuCorpo(mundo, atores, eu, wr, DegrauDeCena.Curta);
		bool curtaCerta = _cena != null && ReferenceEquals(_cena.CenaDeTeste, Cinematicas.NoDegrau(wr, DegrauDeCena.Curta));
		Bombear(_cena, 0.6);
		await Quadros(3);
		bool semCutscene = _cena != null && !_cena.CutsceneDeTeste && !_cena.FaixasDeTeste.NaTela && !mundo.CameraDaCenaDeTeste.Ligada
						   && Math.Abs(mundo.ZoomDaCameraDeTeste - cheio) < 0.01f && InterfaceAVista() == interfaceAntes;
		Bombear(_cena, 2.7);   // o anel dos 6,0 s cai aos 2,14 s na encurtada (k = 10/28)
		await Quadros(2);
		bool semEsfera = _cena != null && !_cena.EsferaDeTeste.NaTela && _cena.CiclosDaEsferaDeTeste.Length == 0 && _cena.PilhaDaCutsceneDeTeste.CamadaDaEsfera < 0;
		Checa("C2. **SO NA PRIMEIRA VEZ**: a cena ENCURTADA da mesma forma (o degrau `Curta`) nasce sem cutscene -- nem faixa, nem camera, o zoom "
			  + "do jogador -- e, passado o anel dela, sem esfera nenhuma",
			  curtaCerta && semCutscene && semEsfera, $"e a encurtada {curtaCerta}; sem cutscene {semCutscene}; sem esfera {semEsfera}");
		DescartarEVoltarPraBase(mundo, eu, wr);
		await Segundos(0.3);
		Cutscene.EmTodaCenaDeTeste = true;
		try
		{
			_cena = MudarNoMeuCorpo(mundo, atores, eu, wr, DegrauDeCena.Curta);
			Bombear(_cena, 0.6);
			await Quadros(3);
			Checa("   (defeito injetado: `Cutscene.EmTodaCenaDeTeste`, o pedido lido sem o 'pela primeira vez') a encurtada abre faixas e toma a "
				  + "camera -- a regua do C2 REPROVA", _cena != null && _cena.CutsceneDeTeste && mundo.CameraDaCenaDeTeste.Ligada);
			DescartarEVoltarPraBase(mundo, eu, wr);
		}
		finally { Cutscene.EmTodaCenaDeTeste = false; }
		await Segundos(0.3);

		// ======================================================== C3. quem assiste: sem faixa e sem camera, com a esfera
		Nota("---- C3. quem assiste, a tres tiles ----");
		_outro = new Node2D { Name = "QuemViraPerto", Position = corpo.Position + new Vector2(3 * T, 0) };
		atores.AddChild(_outro);
		// o BONECO do outro, levantado do chao como o de quem voa (`SubirComOVoo` levanta o node `Visual`): e dele que a esfera nasce
		var boneco = new Node2D { Name = "Visual", Position = new Vector2(0, -40) };
		_outro.AddChild(boneco);
		Transformacao NoOutro() => Transformacao.Rodar(atores, _outro!, wr, eWr, souEu: false, estreia: true);
		_cena = NoOutro();
		Bombear(_cena, 1.6);
		await Quadros(3);
		Vector2I alcanceDeQuemAssiste = _cena.AlcanceDePedraDeTeste;
		Checa("C3. **AS FAIXAS E A CAMERA SAO SO DE QUEM TRANSFORMA** (o dono: 'Só de quem transforma'): a estreia de OUTRO, a tres tiles, nao "
			  + "abre cutscene na minha tela -- nem faixa, nem camera, o meu zoom, e o meu painel a vista",
			  !_cena.CutsceneDeTeste && !_cena.FaixasDeTeste.NaTela && !mundo.CameraDaCenaDeTeste.Ligada && Math.Abs(mundo.ZoomDaCameraDeTeste - cheio) < 0.01f
			  && InterfaceAVista() == interfaceAntes,
			  $"cutscene {_cena.CutsceneDeTeste}, faixas {_cena.FaixasDeTeste.NaTela}, camera {mundo.CameraDaCenaDeTeste.Ligada}, {mundo.ZoomDaCameraDeTeste:0.##}x, "
			+ $"{InterfaceAVista()} camada(s) de interface a vista");
		Bombear(_cena, 7.7);
		var eOutro = _cena.EsferaDeTeste;
		Vector2 outroNaTela = boneco.GetGlobalTransformWithCanvas().Origin;
		Checa("C3b. **A ESFERA E DO MUNDO, E TODOS VEEM** (o dono: 'todos q estao no local veem isso'): na minha tela ela esta a vista, cheia, com "
			  + "o raio de 12 tiles na escala da minha camera",
			  eOutro.NaTela && Math.Abs(eOutro.DeFora - raioCheio(cheio)) < 1f,
			  $"a vista {eOutro.NaTela}, de fora {eOutro.DeFora:0} px (12 tiles = {raioCheio(cheio):0})");
		Checa("C3c. ...e o centro dela e O BONECO DO OUTRO, a tres tiles do meu e levantado do chao (como o de quem vira voando) -- e nao o "
			  + "chao dele, nem o meio da minha tela",
			  eOutro.Centro.DistanceTo(outroNaTela) < 2f && eOutro.Centro.DistanceTo(_outro.GetGlobalTransformWithCanvas().Origin) > 30 * cheio
			  && eOutro.Centro.DistanceTo(visivel / 2f) > 2 * T * cheio,
			  $"centro {eOutro.Centro}; o boneco esta em {outroNaTela}, o chao dele em {_outro.GetGlobalTransformWithCanvas().Origin}, o meio da tela em {visivel / 2f}");
		Descartar(_cena);
		_cena = null;
		await Segundos(0.4);

		Transformacao.CutscenePraQuemAssisteDeTeste = true;
		try
		{
			_cena = NoOutro();
			Bombear(_cena, 1.6);
			await Quadros(3);
			Checa("   (defeito injetado: `CutscenePraQuemAssisteDeTeste`) quem assiste ganha as faixas e perde a camera -- a regua do C3 REPROVA",
				  _cena.CutsceneDeTeste && _cena.FaixasDeTeste.NaTela && mundo.CameraDaCenaDeTeste.Ligada);
			Descartar(_cena);
			_cena = null;
		}
		finally { Transformacao.CutscenePraQuemAssisteDeTeste = false; }
		await Segundos(0.4);
		Transformacao.EsferaSoDeQuemViraDeTeste = true;
		try
		{
			_cena = NoOutro();
			Bombear(_cena, 7.7);
			Checa("   (defeito injetado: `EsferaSoDeQuemViraDeTeste`) quem assiste fica sem a esfera -- a regua do C3b REPROVA", !_cena.EsferaDeTeste.NaTela);
			Descartar(_cena);
			_cena = null;
		}
		finally { Transformacao.EsferaSoDeQuemViraDeTeste = false; }
		_outro.Free();
		_outro = null;
		await Segundos(1.0);

		// ======================================================== C4. a regua de pixel, de fora
		Nota("---- C4. a regua de pixel: a cena a nove tiles, a camera parada, o relogio da cena na mao ----");
		_outro = new Node2D { Name = "QuemViraLonge", Position = corpo.Position + new Vector2(-9 * T, 0) };
		atores.AddChild(_outro);
		_cena = NoOutro();
		// OS PONTOS, em tiles a partir do MEU corpo (o outro esta 9 a esquerda): dois dentro do raio de 12, um fora, um em cima do aro.
		// Todos a mais de 7,5 tiles do outro: e ate onde o chao solto da cena dele levanta pedra, e pedra numa foto e nao na outra nao e esfera.
		Vector2 dentroPerto = new(-1.0f * T, -2.4f * T);   // a 8,35 tiles do outro
		Vector2 dentroLonge = new(1.5f * T, -2.5f * T);    // a 10,8 tiles
		Vector2 fora = new(5.0f * T, -2.5f * T);           // a 14,2 tiles
		Vector2 noAro = new((-9f + MathF.Sqrt(144f - 2.25f)) * T, -1.5f * T);   // a 12,0 tiles
		Bombear(_cena, 5.5);
		await Segundos(1.0);   // o tremor do ultimo beat assenta: as fotos se comparam ponto a ponto
		Image? a = await Foto("de-fora-antes-da-esfera");
		Bombear(_cena, 7.7);
		await Segundos(1.0);
		Image? bb = await Foto("de-fora-a-esfera-cheia");
		var eCheia = _cena.EsferaDeTeste;
		double volta = _cena.CiclosDaEsferaDeTeste.Length > 0 ? _cena.CiclosDaEsferaDeTeste[0].Volta : 0;
		Bombear(_cena, volta + 0.244);   // a frente de dentro a 9,5 tiles do outro: entre o ponto de perto e o de longe
		await Segundos(1.0);
		Image? cc = await Foto("de-fora-a-segunda-esfera");
		var ePulsoFora = _cena.EsferaDeTeste;
		Bombear(_cena, 9.3);
		await Segundos(1.0);
		Image? dd = await Foto("de-fora-o-ciclo-acabou");
		var pilhaDaEsfera = _cena.PilhaDaCutsceneDeTeste;
		Checa("C4. (montagem) a cena do outro, a nove tiles a esquerda: a esfera cheia tem o centro FORA da tela e o raio de 12 tiles; no pulso a "
			  + "frente de dentro passou do ponto de perto e nao chegou ao de longe; aos 9,3 s nao ha esfera; e a camada dela e a zero, abaixo da do HUD",
			  eCheia.NaTela && eCheia.Centro.X < 0 && Math.Abs(eCheia.DeFora - raioCheio(cheio)) < 1f
			  && pilhaDaEsfera.CamadaDaEsfera == 0 && hud.Layer > 0 && hud.Visible && !Fora(hud)
			  && ePulsoFora.DeDentro > 9.2f * T * cheio && ePulsoFora.DeDentro < 9.8f * T * cheio && !_cena.EsferaDeTeste.NaTela
			  && !mundo.CameraDaCenaDeTeste.Ligada && Math.Abs(mundo.ZoomDaCameraDeTeste - cheio) < 0.01f,
			  $"centro {eCheia.Centro}, de fora {eCheia.DeFora:0} px; no pulso a de dentro em {ePulsoFora.DeDentro / (T * cheio):0.00} tiles");
		if (a != null && bb != null && cc != null && dd != null)
		{
			Color a1 = Media(a, Tela(corpo, dentroPerto)), b1 = Media(bb, Tela(corpo, dentroPerto)), c1 = Media(cc, Tela(corpo, dentroPerto));
			Color a2 = Media(a, Tela(corpo, dentroLonge)), b2 = Media(bb, Tela(corpo, dentroLonge)), c2 = Media(cc, Tela(corpo, dentroLonge));
			Color a3 = Media(a, Tela(corpo, fora)), b3 = Media(bb, Tela(corpo, fora));
			Checa("C4a. **DENTRO DA ESFERA AS CORES SAO O NEGATIVO**: nos dois pontos do chao dentro do raio a foto da esfera cheia e 1 - a foto de "
				  + "antes, canal a canal (e bem diferente da de antes)",
				  Distancia(b1, Negativo(a1)) < 0.12f && Distancia(b2, Negativo(a2)) < 0.12f && Distancia(b1, a1) > 0.25f && Distancia(b2, a2) > 0.25f,
				  $"perto {Txt(a1)} -> {Txt(b1)} (o negativo e {Txt(Negativo(a1))}); longe {Txt(a2)} -> {Txt(b2)} (o negativo e {Txt(Negativo(a2))})");
			Checa("C4b. **FORA DELA NADA MUDA**: o ponto a 14 tiles do outro e o mesmo nas duas fotos", Distancia(b3, a3) < 0.06f, $"{Txt(a3)} -> {Txt(b3)}");
			Color kiA = Media(a, TrechoDaBarraDeKi(hud, a)), kiB = Media(bb, TrechoDaBarraDeKi(hud, bb));
			Rect2 doChat = new(0.02f, 0.885f, 0.40f, 0.085f);
			int letrasA = Claros(a, doChat, 0.55f), letrasB = Claros(bb, doChat, 0.55f);
			Checa("C4c. **A INTERFACE NAO INVERTE** (o quad mora abaixo do HUD): a barra de Ki e as letras do chat, que estao DENTRO do raio da "
				  + "esfera na tela, sao as mesmas nas duas fotos",
				  Distancia(kiA, kiB) < 0.06f && letrasA > 40 && Math.Abs(letrasA - letrasB) <= letrasA / 5,
				  $"barra de Ki {Txt(kiA)} -> {Txt(kiB)}; letras claras do chat {letrasA} -> {letrasB}");
			Color aroA = Media(a, Tela(corpo, noAro), 2), aroB = Media(bb, Tela(corpo, noAro), 2);
			Checa("C4d. **O ARO ESCURO NA FRENTE DA ESFERA** (a borda da imagem do dono): o ponto a 12 tiles do outro, que era chao claro, esta escuro",
				  Lum(aroA) > 0.25f && Lum(aroB) < 0.18f && Lum(aroB) < Lum(aroA) * 0.5f, $"{Txt(aroA)} -> {Txt(aroB)}");
			Checa("C4e. **A SEGUNDA ESFERA DEVOLVE AS CORES POR DENTRO**: no pulso, o ponto perto do outro (ja alcancado) voltou a foto de antes, e o "
				  + "de longe (ainda nao) continua em negativo",
				  Distancia(c1, a1) < 0.08f && Distancia(c2, Negativo(a2)) < 0.12f,
				  $"perto {Txt(a1)} -> {Txt(c1)}; longe {Txt(a2)} -> {Txt(c2)} (o negativo e {Txt(Negativo(a2))})");
			Color d1 = Media(dd, Tela(corpo, dentroPerto)), d2 = Media(dd, Tela(corpo, dentroLonge)), d4 = Media(dd, Tela(corpo, noAro), 2);
			Checa("C4f. **E AS CORES FICAM NORMAIS** no fim do ciclo: os dois pontos de dentro e o do aro sao os da foto de antes",
				  Distancia(d1, a1) < 0.08f && Distancia(d2, a2) < 0.08f && Distancia(d4, aroA) < 0.1f, $"{Txt(d1)}, {Txt(d2)}, {Txt(d4)}");
		}
		else Checa("C4a. as quatro fotos da regua de pixel sairam (so com janela)", SemJanela, "sem janela nao ha pixel pra medir");
		Descartar(_cena);
		_cena = null;
		_outro.Free();
		_outro = null;
		await Segundos(0.5);

		// ======================================================== C5. a cena interrompida devolve tudo
		Nota("---- C5. a cena interrompida no meio ----");
		Transformacao NoMeuCorpo(FormaDef d) => Transformacao.Rodar(atores, corpo, d, Cinematicas.NoDegrau(d, DegrauDeCena.Estreia)!, souEu: true, estreia: true);
		_cena = NoMeuCorpo(wr);
		Bombear(_cena, 7.7);
		await Quadros(3);
		bool noMeio = _cena.FaixasDeTeste.NaTela && _cena.EsferaDeTeste.NaTela && mundo.CameraDaCenaDeTeste.Ligada && Math.Abs(mundo.ZoomDaCameraDeTeste - aberto) < 0.01f;
		int interfaceNoMeio = InterfaceAVista();
		Descartar(_cena);
		await Quadros(3);
		Checa("C5. **A CENA INTERROMPIDA DEVOLVE TUDO**: morta aos 7,7 s -- com as faixas na tela, a esfera cheia e a camera no plano aberto --, "
			  + "tres quadros depois a camera e do jogador, no zoom dele, e nao ha camada de faixa nem de esfera",
			  noMeio && !mundo.CameraDaCenaDeTeste.Ligada && Math.Abs(mundo.ZoomDaCameraDeTeste - cheio) < 0.01f && CamadasDaCutsceneNaArvore() == 0,
			  $"no meio {noMeio}; depois: camera ligada {mundo.CameraDaCenaDeTeste.Ligada}, {mundo.ZoomDaCameraDeTeste:0.##}x, {CamadasDaCutsceneNaArvore()} camada(s)");
		Checa("C5b. ...e A INTERFACE TAMBEM: fora da tela no meio da cena, de volta ao lugar tres quadros depois de ela morrer",
			  interfaceNoMeio == 0 && InterfaceAVista() == interfaceAntes && !Fora(hud) && !Fora(chat),
			  $"no meio {interfaceNoMeio} camada(s), depois {InterfaceAVista()} (eram {interfaceAntes})");
		// DUAS ESTREIAS QUE SE CRUZAM (o corpo fica solto na cauda da primeira, e a forma seguinte estreia ali): a interface so volta
		// quando a ULTIMA sair
		_cena = NoMeuCorpo(wr);
		Bombear(_cena, 2.0);
		Transformacao segunda = NoMeuCorpo(ssj1);
		Bombear(segunda, 1.0);
		Descartar(_cena);
		await Quadros(3);
		int comASegunda = InterfaceAVista();
		Descartar(segunda);
		await Quadros(3);
		Checa("C5c. **DUAS ESTREIAS QUE SE CRUZAM**: a primeira morre com a segunda em curso e a interface CONTINUA fora da tela; so quando a "
			  + "segunda sai ela volta inteira, pro lugar que tinha antes da PRIMEIRA (a segunda nao guarda de novo a camada que ja saiu)",
			  comASegunda == 0 && InterfaceAVista() == interfaceAntes && hud.Offset == Vector2.Zero && chat.Offset == Vector2.Zero,
			  $"com a segunda em curso {comASegunda} camada(s), depois {InterfaceAVista()} (eram {interfaceAntes}); painel em {hud.Offset}, chat em {chat.Offset}");
		_cena = null;
		mundo.AoMudarForma(eu, ssj1.IdRede, b, DegrauDeCena.Nenhuma);
		_cena = null;
		mundo.AoMudarForma(eu, wr.IdRede, b, DegrauDeCena.Nenhuma);
		await Segundos(0.4);
		Transformacao.CutsceneNaoDevolveDeTeste = true;
		Transformacao morta = NoMeuCorpo(wr);
		try
		{
			Bombear(morta, 7.7);
			await Quadros(3);
			Descartar(morta);
			await Quadros(3);
			Checa("   (defeito injetado: `CutsceneNaoDevolveDeTeste`) a cena morre sem devolver: a camera fica presa no plano aberto -- a regua do C5 REPROVA",
				  mundo.CameraDaCenaDeTeste.Ligada && Math.Abs(mundo.ZoomDaCameraDeTeste - aberto) < 0.01f, $"{mundo.ZoomDaCameraDeTeste:0.##}x");
		}
		finally
		{
			Transformacao.CutsceneNaoDevolveDeTeste = false;
			mundo.SoltarACameraDaCena(morta);
		}
		mundo.AoMudarForma(eu, wr.IdRede, b, DegrauDeCena.Nenhuma);
		await Segundos(0.5);

		// ======================================================== C6. uma estreia que nao e lendaria
		Nota("---- C6. a estreia do SSJ1: cutscene sem esfera ----");
		_cena = NoMeuCorpo(ssj1);
		Bombear(_cena, 0.3);
		// o tremor do beat zero cai sozinho (o relogio da cena esta parado): a medida e no fim dele, ainda vivo e ja pequeno
		bool tremendo = await Ate(() => mundo.TremorDeTeste is > 0f and < 1f, 3);
		float tremor = mundo.TremorDeTeste;
		Vector2 pedido03 = mundo.CameraDaCenaDeTeste.Desloc, real03 = mundo.DeslocamentoDaCameraDeTeste;
		Checa("C6c. **A CENA TREME POR CIMA DO ENQUADRE**: com a camera ainda tremendo, o deslocamento de verdade dela e o do plano (o primeiro "
			  + "plano sobe dos pes: 7,25 px abaixo do corpo aos 0,3 s) MAIS o tremor -- e nao o tremor sozinho",
			  tremendo && pedido03.Y > 6f && real03.DistanceTo(pedido03) < 1.5f,
			  $"tremor {tremor:0.00} px; o plano pede {pedido03}; a camera esta em {real03}");
		Bombear(_cena, 1.6);
		await Quadros(3);
		bool comCutscene = _cena.CutsceneDeTeste && _cena.FaixasDeTeste.NaTela && mundo.CameraDaCenaDeTeste.Zoom == perto && Math.Abs(mundo.ZoomDaCameraDeTeste - perto) < 0.01f;
		Vector2I alcance = _cena.AlcanceDePedraDeTeste;
		Bombear(_cena, 8.0);   // o primeiro anel do SSJ1 e aos 7,4 s
		await Quadros(2);
		Checa("C6. **TODA ESTREIA TEM A CUTSCENE, E SO AS LENDARIAS TEM A ESFERA**: a do SSJ1 abre as faixas e toma a camera (o plano perto), e "
			  + "passado o primeiro anel dela nao ha esfera nem camada de esfera",
			  comCutscene && !_cena.EsferaDeTeste.NaTela && _cena.PilhaDaCutsceneDeTeste.CamadaDaEsfera < 0,
			  $"cutscene {comCutscene}; esfera {_cena.EsferaDeTeste.NaTela}, camada {_cena.PilhaDaCutsceneDeTeste.CamadaDaEsfera}");
		int doAberto = Mathf.CeilToInt(visivel.X / (2f * aberto) / T), doJogador = Mathf.CeilToInt(visivel.X / (2f * cheio) / T);
		Checa("C6b. **O CHAO SOLTO MEDE A TELA DO PLANO ABERTO**: na cena com cutscene as pedras alcancam a meia-largura da tela no zoom do plano "
			  + "aberto -- e na de quem so assiste (o C3), a do zoom do jogador",
			  alcance.X == doAberto && alcanceDeQuemAssiste.X == doJogador && doAberto > doJogador,
			  $"com cutscene {alcance.X} tiles (aberto: {doAberto}); assistindo {alcanceDeQuemAssiste.X} (jogador: {doJogador})");
		DescartarEVoltarPraBase(mundo, eu, ssj1);
		await Segundos(0.4);

		Transformacao.SemCutsceneDeTeste = true;
		try
		{
			_cena = NoMeuCorpo(ssj1);
			Bombear(_cena, 1.6);
			await Quadros(3);
			Checa("   (defeito injetado: `SemCutsceneDeTeste`, o jogo de antes) a estreia nasce sem faixa e sem camera -- as reguas do C1 e do C6 REPROVAM",
				  !_cena.CutsceneDeTeste && !_cena.FaixasDeTeste.NaTela && !mundo.CameraDaCenaDeTeste.Ligada && Math.Abs(mundo.ZoomDaCameraDeTeste - cheio) < 0.01f);
			DescartarEVoltarPraBase(mundo, eu, ssj1);
		}
		finally { Transformacao.SemCutsceneDeTeste = false; }
		await Segundos(0.4);
		Transformacao.InterfaceNaCutsceneDeTeste = true;
		try
		{
			_cena = NoMeuCorpo(ssj1);
			Bombear(_cena, 1.6);
			await Quadros(3);
			Checa("   (defeito injetado: `InterfaceNaCutsceneDeTeste`, a primeira foto que o dono viu) as faixas entram e a interface continua na "
				  + "tela, cortada por elas -- a regua do C1r REPROVA", _cena.FaixasDeTeste.NaTela && InterfaceAVista() == interfaceAntes && !Fora(hud));
			DescartarEVoltarPraBase(mundo, eu, ssj1);
		}
		finally { Transformacao.InterfaceNaCutsceneDeTeste = false; }
		await Segundos(0.4);
		World.CameraDaCutsceneDesligadaDeTeste = true;
		try
		{
			_cena = NoMeuCorpo(ssj1);
			Bombear(_cena, 1.6);
			await Quadros(3);
			Checa("   (defeito injetado: `World.CameraDaCutsceneDesligadaDeTeste`) as faixas entram e a camera ignora o enquadre: o zoom fica o do "
				  + "jogador -- a regua do zoom REPROVA",
				  _cena.FaixasDeTeste.NaTela && Math.Abs(mundo.ZoomDaCameraDeTeste - cheio) < 0.01f, $"{mundo.ZoomDaCameraDeTeste:0.##}x");
			DescartarEVoltarPraBase(mundo, eu, ssj1);
		}
		finally { World.CameraDaCutsceneDesligadaDeTeste = false; }
		await Segundos(0.4);

		// ======================================================== C10. a interface sai da tela, e as telas continuam do dono delas
		Nota("---- C10. a pausa, uma tela aberta, o menu P e o chat no meio da cutscene ----");
		if (PauseMenu.Instancia is not { } pausa || MenuJogo.Instancia is not { } menu)
			Checa("C10. (premissa) a pausa e o menu P existem neste processo", false);
		else
		{
			Nota("  telas mostrando alguma coisa agora: " + string.Join(", ", Camadas()
				.Where(c => Transformacao.EhDeInterface(c) && !Transformacao.EhDeFundo(c) && Transformacao.MostraAlgo(c)).Select(c => c.Name.ToString()).DefaultIfEmpty("nenhuma")));
			Checa("C10. (premissa) A PAUSA FECHADA E UMA CAMADA ACESA QUE NAO MOSTRA NADA -- como a tela de carregamento e o QTE do embate: as telas "
				  + "deste jogo abrem acendendo um filho, e nao a camada. O menu P e a excecao: fechado, a camada dele esta apagada",
				  pausa.Visible && !pausa.Aberto && !Transformacao.MostraAlgo(pausa) && !Transformacao.EhDeFundo(pausa)
				  && Camadas().OfType<TelaDeCarregamento>().Any() && Camadas().OfType<TelaDeCarregamento>().All(c => c.Visible && !Transformacao.MostraAlgo(c))
				  && Camadas().OfType<ClashQte>().Any() && Camadas().OfType<ClashQte>().All(c => c.Visible && !Transformacao.MostraAlgo(c))
				  && !menu.Visible && !MenuJogo.Aberto,
				  $"pausa acesa {pausa.Visible}, aberta {pausa.Aberto}, mostra {Transformacao.MostraAlgo(pausa)}; menu P aceso {menu.Visible}");

			// ---- a pausa aberta no meio da cena
			Vector2 chao = new(0.30f, 0.40f);
			_cena = NoMeuCorpo(wr);
			Bombear(_cena, 1.6);
			await Quadros(3);
			Image? semPausa = await Foto("antes-de-abrir-a-pausa");
			bool pausaNoLugar = !Fora(pausa) && Fora(hud) && Fora(chat);
			pausa.Abrir();
			Bombear(_cena, 1.7);
			await Quadros(3);
			Image? comPausa = await Foto("a-pausa-por-cima-da-cutscene");
			bool escureceu = semPausa != null && comPausa != null ? Escureceu(semPausa, comPausa, chao) && Escureceu(semPausa, comPausa, CantoLivre) : SemJanela;
			Checa("C10a. **A TELA QUE ABRE NO MEIO DA CUTSCENE APARECE**: a pausa, fechada, nao saiu da tela com a interface; aberta aos 1,6 s, esta "
				  + "no lugar e mostrando -- e na foto o veu dela escureceu o mundo (dois pontos do chao a menos de 55% do que eram), com o painel "
				  + "e o chat ainda fora",
				  pausaNoLugar && pausa.Aberto && !Fora(pausa) && Transformacao.MostraAlgo(pausa) && Fora(hud) && Fora(chat) && escureceu,
				  semPausa != null && comPausa != null
					  ? $"no lugar antes {pausaNoLugar}; chao {Lum(Media(semPausa, chao, 20)):0.00} -> {Lum(Media(comPausa, chao, 20)):0.00}, "
						+ $"canto {Lum(Media(semPausa, CantoLivre, 20)):0.00} -> {Lum(Media(comPausa, CantoLivre, 20)):0.00}"
					  : "sem janela");
			pausa.Fechar();
			DescartarEVoltarPraBase(mundo, eu, wr);
			await Segundos(0.4);
			Transformacao.TelaFechadaSaiDaTelaDeTeste = true;
			try
			{
				_cena = NoMeuCorpo(wr);
				Bombear(_cena, 1.6);
				await Quadros(3);
				Image? semPausaD = await Foto("defeito-antes-de-abrir-a-pausa");
				pausa.Abrir();
				Bombear(_cena, 1.7);
				await Quadros(3);
				Image? comPausaD = await Foto("defeito-a-pausa-aberta-e-invisivel");
				bool naoEscureceu = semPausaD != null && comPausaD != null
					? !(Escureceu(semPausaD, comPausaD, chao) && Escureceu(semPausaD, comPausaD, CantoLivre)) : SemJanela;
				Checa("   (defeito injetado: `TelaFechadaSaiDaTelaDeTeste`, a cutscene de antes de 2026-11-17) a pausa abre FORA da tela -- aberta, e a "
					  + "foto nao escurece: a regua do C10a REPROVA", pausa.Aberto && Fora(pausa) && naoEscureceu, $"pausa em {pausa.Offset}");
				pausa.Fechar();
				DescartarEVoltarPraBase(mundo, eu, wr);
			}
			finally { Transformacao.TelaFechadaSaiDaTelaDeTeste = false; }
			await Segundos(0.4);

			// ---- uma tela de bancada: um retangulo magenta na camada 4, no meio da direita (entre as duas faixas, longe do corpo)
			var tela = new CanvasLayer { Name = "TelaDeBancada", Layer = 4 };
			var marca = new ColorRect { Name = "Raiz", Color = new Color(1f, 0f, 1f), Position = new Vector2(980, 260), Size = new Vector2(160, 90), MouseFilter = Control.MouseFilterEnum.Ignore };
			tela.AddChild(marca);
			AddChild(tela);
			Vector2 naMarca = new(1060f / visivel.X, 305f / visivel.Y);
			async System.Threading.Tasks.Task<(bool Saiu, bool Devolvida, bool Reaberta)> AbertaNoNascimento(string nome)
			{
				_cena = NoMeuCorpo(wr);
				Bombear(_cena, 1.6);
				await Quadros(3);
				Image? fora = await Foto(nome + "-a-tela-aberta-saiu");
				bool saiu = Fora(tela) && tela.Visible && marca.Visible && (fora == null ? SemJanela : !EMagenta(Media(fora, naMarca)));
				marca.Visible = false;   // o dono fecha a tela dele
				Bombear(_cena, 1.7);
				bool devolvida = !Fora(tela) && tela.Offset == Vector2.Zero;
				marca.Visible = true;    // e abre de novo
				Bombear(_cena, 1.8);
				await Quadros(3);
				Image? deVolta = await Foto(nome + "-a-tela-reaberta");
				bool reaberta = !Fora(tela) && (deVolta == null ? SemJanela : EMagenta(Media(deVolta, naMarca)));
				DescartarEVoltarPraBase(mundo, eu, wr);
				await Quadros(3);
				return (saiu, devolvida, reaberta);
			}
			var aberta = await AbertaNoNascimento("c10b");
			Checa("C10b. **A TELA ABERTA SAI, E VOLTA A SER DO DONO QUANDO ELE MEXE NELA**: a tela de bancada, mostrando o retangulo dela quando a "
				  + "estreia nasce, sai da tela ainda acesa (na foto, onde ele estava agora e o mundo); o dono a fecha e ela volta pro lugar; ele a "
				  + "abre de novo e o retangulo esta na foto, por cima da cutscene",
				  aberta.Saiu && aberta.Devolvida && aberta.Reaberta && !Fora(tela) && marca.Visible,
				  $"saiu {aberta.Saiu}, devolvida {aberta.Devolvida}, reaberta {aberta.Reaberta}");
			Transformacao.TelaFechadaSaiDaTelaDeTeste = true;
			try
			{
				var comDefeito = await AbertaNoNascimento("defeito-c10b");
				Checa("   (defeito injetado: `TelaFechadaSaiDaTelaDeTeste`) ninguem vigia a tela que saiu: fechada e reaberta pelo dono, ela continua "
					  + "FORA da tela ate a cena acabar -- a regua do C10b REPROVA", comDefeito.Saiu && !comDefeito.Devolvida && !comDefeito.Reaberta);
			}
			finally { Transformacao.TelaFechadaSaiDaTelaDeTeste = false; }

			// ---- a mesma tela, FECHADA quando a estreia nasce: nao sai, e aberta no meio aparece
			marca.Visible = false;
			_cena = NoMeuCorpo(wr);
			Bombear(_cena, 1.6);
			bool fechadaFicou = !Fora(tela);
			marca.Visible = true;
			Bombear(_cena, 1.7);
			await Quadros(3);
			Image? abertaNoMeio = await Foto("a-tela-de-bancada-aberta-no-meio");
			Checa("C10c. ...e A TELA FECHADA NAO SAI: com o retangulo apagado no nascimento da cena a camada fica onde esta, e aceso no meio dela "
				  + "ele esta na foto",
				  fechadaFicou && !Fora(tela) && (abertaNoMeio == null ? SemJanela : EMagenta(Media(abertaNoMeio, naMarca))),
				  abertaNoMeio == null ? "sem janela" : Txt(Media(abertaNoMeio, naMarca)));

			// ---- (2026-11-17) com esta cutscene em curso, o ensaio do aquecimento nao roda: a ida da interface dele levaria junto a tela de
			// bancada, que o dono abriu no meio da cena
			{
				int ensaiosAteAqui = Transformacao.EnsaiosDaCutsceneDeTeste;
				Vector2 longeDaCena = corpo.GlobalPosition + new Vector2(60 * T, 0);
				var palcoNoMeio = new Node2D { Name = "PalcoDaBancada" };
				mundo.AddChild(palcoNoMeio);
				Transformacao.Ensaiar(palcoNoMeio, longeDaCena);
				Checa("C13e. **COM UMA CUTSCENE EM CURSO O ENSAIO NAO RODA**: chamada no meio desta estreia, a porta do aquecimento nao abre outra "
					  + "cutscene por cima -- a tela que o dono abriu no meio da cena continua na tela, e o painel e o chat continuam fora ate a cena acabar",
					  Transformacao.EnsaiosDaCutsceneDeTeste == ensaiosAteAqui && !Fora(tela) && marca.Visible && Fora(hud) && Fora(chat)
					  && Transformacao.InterfaceForaDaTela,
					  $"{Transformacao.EnsaiosDaCutsceneDeTeste - ensaiosAteAqui} ensaio(s); a tela de bancada em {tela.Offset}, o painel em {hud.Offset}");
				palcoNoMeio.Free();
				Transformacao.EnsaioComCutsceneEmCursoDeTeste = true;
				try
				{
					palcoNoMeio = new Node2D { Name = "PalcoDaBancada" };
					mundo.AddChild(palcoNoMeio);
					Transformacao.Ensaiar(palcoNoMeio, longeDaCena);
					Checa("   (defeito injetado: `EnsaioComCutsceneEmCursoDeTeste`) o ensaio roda por cima da cutscene e leva a tela de bancada -- "
						  + "aberta e FORA da tela: a regua do C13e REPROVA", Fora(tela) && marca.Visible, $"a tela de bancada em {tela.Offset}");
					palcoNoMeio.Free();
				}
				finally { Transformacao.EnsaioComCutsceneEmCursoDeTeste = false; }
			}
			DescartarEVoltarPraBase(mundo, eu, wr);
			await Quadros(3);

			// ---- a camada que morre no meio da cena
			_cena = NoMeuCorpo(wr);
			Bombear(_cena, 1.6);
			bool saiuAntesDeMorrer = Fora(tela);
			tela.Free();
			Bombear(_cena, 2.0);
			await Quadros(2);
			Checa("C10d. **A CAMADA QUE MORRE NO MEIO DA CUTSCENE NAO DERRUBA A CENA** (a cena de chegada de um chefe acaba e se libera): tirada da "
				  + "tela aberta e liberada aos 1,6 s, a cena segue ate os 2,0 s com as faixas e a camera dela",
				  saiuAntesDeMorrer && IsInstanceValid(_cena) && _cena.Rodando && _cena.TempoDeTeste >= 1.99 && _cena.FaixasDeTeste.NaTela
				  && mundo.CameraDaCenaDeTeste.Ligada,
				  $"saiu {saiuAntesDeMorrer}; a cena esta aos {(IsInstanceValid(_cena) ? _cena.TempoDeTeste : -1):0.00} s");
			DescartarEVoltarPraBase(mundo, eu, wr);
			await Quadros(3);

			// ---- uma camada DE FUNDO que nao mostra nada (a faixa do radio com todo mundo calado): sai assim mesmo, e nao volta quando acende
			var fundoDeBancada = new CanvasLayer { Name = "FundoDeBancada", Layer = 1 };
			var marcaDoFundo = new ColorRect
			{
				Name = "Raiz", Color = new Color(1f, 0f, 1f), Position = new Vector2(980, 260), Size = new Vector2(160, 90), Visible = false,
				MouseFilter = Control.MouseFilterEnum.Ignore,
			};
			fundoDeBancada.AddChild(marcaDoFundo);
			AddChild(fundoDeBancada);
			_cena = NoMeuCorpo(wr);
			Bombear(_cena, 1.6);
			bool fundoSaiu = Fora(fundoDeBancada);
			marcaDoFundo.Visible = true;
			Bombear(_cena, 1.7);
			await Quadros(3);
			Image? fundoAceso = await Foto("a-camada-de-fundo-acende-e-continua-fora");
			bool continuaFora = Fora(fundoDeBancada) && (fundoAceso == null ? SemJanela : !EMagenta(Media(fundoAceso, naMarca)));
			DescartarEVoltarPraBase(mundo, eu, wr);
			await Quadros(3);
			Image? fundoDeVolta = await Foto("a-camada-de-fundo-de-volta");
			Checa("C10e. **A INTERFACE DE FUNDO SAI A CENA INTEIRA**: uma camada da altura do painel (a 1) que nao mostrava nada quando a estreia "
				  + "nasceu sai da tela assim mesmo; acende no meio da cena e CONTINUA fora (o retangulo dela nao esta na foto); e so volta "
				  + "quando a cena acaba (ai esta)",
				  fundoSaiu && continuaFora && !Fora(fundoDeBancada) && (fundoDeVolta == null ? SemJanela : EMagenta(Media(fundoDeVolta, naMarca))),
				  $"saiu {fundoSaiu}, continua fora {continuaFora}, depois em {fundoDeBancada.Offset}"
				+ (fundoDeVolta == null ? "" : $", na foto de depois {Txt(Media(fundoDeVolta, naMarca))}"));
			fundoDeBancada.Free();

			// ---- o menu P: a unica tela que abre e fecha pelo `Visible` da propria camada
			menu.Abrir();
			await Quadros(2);
			bool menuAberto = menu.Visible && MenuJogo.Aberto && Transformacao.MostraAlgo(menu);
			_cena = NoMeuCorpo(wr);
			Bombear(_cena, 1.6);
			await Quadros(3);
			await Foto("o-menu-p-aberto-saiu-da-tela");
			bool menuSaiu = Fora(menu) && menu.Visible && MenuJogo.Aberto;   // fora da tela, e aberto pro dono: a cena nao tocou no `Visible` dele
			menu.Fechar();   // quem joga aperta P
			Bombear(_cena, 1.7);
			bool menuDevolvido = !Fora(menu) && !menu.Visible && !MenuJogo.Aberto;
			menu.Abrir();    // e aperta de novo
			Bombear(_cena, 1.8);
			// (2026-11-30, o pedido 269) o quadro mais longo destes tres (o menu acabou de reabrir) vai no detalhe da regua C10f2
			double quadroSemALetra = await QuadroMaisLongo(3);
			Image? menuPorCima = await Foto("o-menu-p-reaberto-por-cima-da-cutscene");
			bool menuReaberto = !Fora(menu) && menu.Visible && MenuJogo.Aberto;
			// (2026-11-30, o pedido 269) A FRASE DO GESTO IGNORADO COM O MENU P ABERTO POR CIMA: o clique numa forma do menu e um dos gestos
			// que o servidor ignora no meio da cena. Esta cena e montada sem servidor: a frase chega pela porta de bancada do `Falou`, o
			// relogio da cena anda 0,45 s (a frase entra em 0,2 s) e a foto mede a LINHA dela, no meio da faixa de baixo.
			// E A PRIMEIRA FRASE DO PROCESSO (a letra nao passa pelo aquecimento do lobby): a letra nasce no primeiro passo do relogio
			// depois da chegada (50 ms), e o quadro mais longo dos tres seguintes -- o do nascimento e o do primeiro desenho dela
			// -- fica no detalhe da regua, entre DUAS COMPARACOES: o de uma linha qualquer chegando ao chat (a frase chega pelo mesmo
			// caminho, e nesse quadro a linha tambem entra no painel do chat) e o de um passo igual sem linha nenhuma. (Dois quadros
			// depois da foto, que para o processo por um instante.)
			await Quadros(2);
			cli.FalaDeTeste(Jandirus.Net.Protocol.Fala.Sistema, "", "regua do pedido 269: uma linha qualquer chegando ao chat");
			Bombear(_cena, 1.85);
			double quadroDeOutraLinha = await QuadroMaisLongo(3);
			cli.FalaDeTeste(Jandirus.Net.Protocol.Fala.Sistema, "", Cutscene.AvisoDoGestoIgnorado);
			Bombear(_cena, 1.9);
			double quadroDaLetra = await QuadroMaisLongo(3);
			Bombear(_cena, 1.95);
			double quadroComALetra = await QuadroMaisLongo(3);
			Bombear(_cena, 2.3);
			await Quadros(3);
			var avisoComOMenu = Aviso(_cena);
			int letrasDaCena = _cena?.LetrasNaFaixaDeTeste ?? 0;
			Image? fraseComOMenu = await Foto("a-frase-com-o-menu-p-aberto-por-cima");
			menu.Fechar();
			// (o relogio desta cena ja passou do 1,9 s que este passo usava antes do pedido 269: mais dois passos de 50 ms, pra a vigia
			// da interface ver o menu fechado de novo antes de a cena sair)
			Bombear(_cena, 2.4);
			DescartarEVoltarPraBase(mundo, eu, wr);
			await Quadros(3);
			Checa("C10f. **O MENU P**: aberto quando a estreia nasce, sai da tela AINDA ABERTO (a cena nao apaga a camada dele); fechado no meio "
				  + "dela, volta a ser do dono -- no lugar e apagado; reaberto, esta no lugar e aceso; e fechado de novo, NAO volta aceso quando a "
				  + "cena acaba",
				  menuAberto && menuSaiu && menuDevolvido && menuReaberto && !menu.Visible && !MenuJogo.Aberto && !Fora(menu),
				  $"aberto {menuAberto}, saiu {menuSaiu}, devolvido {menuDevolvido}, reaberto {menuReaberto}; no fim aceso {menu.Visible}, em {menu.Offset}");
			int letrasSemAFrase = menuPorCima == null ? -1 : Claros(menuPorCima, LinhaDaFrase(visivel), 0.5f);
			int letrasComOMenu = fraseComOMenu == null ? -1 : Claros(fraseComOMenu, LinhaDaFrase(visivel), 0.5f);
			Checa("C10f2. (o pedido 269) **A FRASE SE LE COM O MENU P ABERTO POR CIMA**: chegada com o menu reaberto no meio da cutscene, a frase "
				  + "esta inteira na faixa de baixo, e a foto tem as letras dela na linha do meio da faixa -- que, so com o menu, estava preta: "
				  + "no lugar e no tamanho de fabrica o menu acaba acima dela. E a cena tem UMA letra so, nove passos do relogio depois da chegada",
				  avisoComOMenu.NaTela && avisoComOMenu.Opacidade == 1f && avisoComOMenu.Texto == Cutscene.AvisoDoGestoIgnorado && letrasDaCena == 1
				  && (fraseComOMenu == null || menuPorCima == null ? SemJanela : letrasSemAFrase == 0 && letrasComOMenu > LetrasDaFrase),
				  $"na tela {avisoComOMenu.NaTela}, opacidade {avisoComOMenu.Opacidade:0.00}, {letrasDaCena} letra(s) na cena; na linha da "
				  + $"frase: {letrasSemAFrase} pixel(s) claro(s) "
				  + $"so com o menu, {letrasComOMenu} com a frase; o quadro mais longo: {quadroSemALetra:0.0} ms logo depois de reabrir o menu, "
				  + $"{quadroDeOutraLinha:0.0} ms com uma linha qualquer chegando ao chat, {quadroDaLetra:0.0} ms com a frase chegando (a letra "
				  + $"nasce: a primeira do processo), {quadroComALetra:0.0} ms num passo sem linha nenhuma");
			menu.Abrir();
			await Quadros(2);
			_cena = NoMeuCorpo(wr);
			Bombear(_cena, 1.6);
			bool menuForaDeNovo = Fora(menu);
			DescartarEVoltarPraBase(mundo, eu, wr);
			await Quadros(3);
			Checa("C10g. ...e o menu em que ninguem mexeu VOLTA ABERTO, no lugar, quando a cena acaba",
				  menuForaDeNovo && !Fora(menu) && menu.Offset == Vector2.Zero && menu.Visible && MenuJogo.Aberto,
				  $"fora no meio {menuForaDeNovo}; depois em {menu.Offset}, aceso {menu.Visible}");
			menu.Fechar();
			await Quadros(2);

			// ---- (2026-11-30, o pedido 269) a frase e DA FAIXA: entra (e sai) com ela. A cena montada a mao: a frase chega aos 0,05 s da
			// cutscene, e aos 0,3 s -- a frase ja inteira pelo relogio dela (0,25 s de tela acesa), a faixa a meio caminho (0,3 de 0,6 s)
			// -- a letra esta a meio
			_cena = NoMeuCorpo(wr);
			Bombear(_cena, 0.05);
			cli.FalaDeTeste(Jandirus.Net.Protocol.Fala.Sistema, "", Cutscene.AvisoDoGestoIgnorado);
			Bombear(_cena, 0.3);
			var comAFaixaEntrando = Aviso(_cena);
			float faixaAos03 = _cena?.FaixasDeTeste.DeBaixo ?? -1f;
			DescartarEVoltarPraBase(mundo, eu, wr);
			await Quadros(3);
			Checa("C10f3. (o pedido 269) **A FRASE ENTRA COM A FAIXA**: chegada no comeco da cutscene, aos 0,3 s -- a faixa de baixo a meio caminho "
				  + "-- a letra esta a meio tambem (a opacidade dela e a da frase vezes a da faixa): a frase nao fica opaca sobre o quadro",
				  comAFaixaEntrando.NaTela && Math.Abs(comAFaixaEntrando.Opacidade - 0.5f) < 0.06f
				  && Math.Abs(faixaAos03 - Cutscene.AlturaDaFaixa / 2f) < 6f,
				  $"na tela {comAFaixaEntrando.NaTela}, opacidade {comAFaixaEntrando.Opacidade:0.00}; a faixa de baixo com {faixaAos03:0.#} px de "
				  + $"{Cutscene.AlturaDaFaixa:0} px");

			// ---- o chat de quem digita
			Rect2 rodapeDoChat = new(0.02f, 0.885f, 0.40f, 0.085f);
			async System.Threading.Tasks.Task<(bool Fora, bool Voltou, int Letras, bool SaiuDeNovo)> DigitarNoMeio(string nome)
			{
				_cena = NoMeuCorpo(wr);
				Bombear(_cena, 1.6);
				await Quadros(3);
				bool fora = Fora(chat) && !Chat.Digitando;
				Tecla(Key.Enter);
				await Quadros(2);
				Bombear(_cena, 1.7);
				await Quadros(3);
				Image? digitando = await Foto(nome + "-digitando-no-meio-da-cutscene");
				int letras = digitando == null ? -1 : Claros(digitando, rodapeDoChat, 0.55f);
				bool voltou = Chat.Digitando && chat.LinhaAbertaDeTeste && !Fora(chat) && Fora(hud);
				Tecla(Key.Escape);
				await Quadros(2);
				Bombear(_cena, 1.8);
				bool saiuDeNovo = !Chat.Digitando && Fora(chat);
				DescartarEVoltarPraBase(mundo, eu, wr);
				await Quadros(3);
				return (fora, voltou, letras, saiuDeNovo);
			}
			var digitou = await DigitarNoMeio("c10h");
			Checa("C10h. **O CHAT VOLTA ENQUANTO QUEM JOGA DIGITA**: fora da tela aos 1,6 s; com o ENTER a linha abre, o campo tem o teclado e a "
				  + "camada do chat esta no lugar (o painel continua fora) -- na foto, as letras dele estao POR CIMA da faixa de baixo; com o ESC "
				  + "a linha fecha, o chat sai de novo, e a pausa nao abriu",
				  digitou.Fora && digitou.Voltou && (digitou.Letras > 40 || SemJanela) && digitou.SaiuDeNovo && !pausa.Aberto,
				  $"fora {digitou.Fora}, voltou {digitou.Voltou}, {digitou.Letras} letra(s) clara(s) em cima da faixa, saiu de novo {digitou.SaiuDeNovo}");
			Transformacao.DigitaAsCegasDeTeste = true;
			try
			{
				var semVolta = await DigitarNoMeio("defeito-c10h");
				Checa("   (defeito injetado: `DigitaAsCegasDeTeste`) quem digita escreve as cegas: a linha abre e o chat continua fora da tela -- "
					  + "a regua do C10h REPROVA", semVolta.Fora && !semVolta.Voltou && (semVolta.Letras < 10 || SemJanela),
					  $"voltou {semVolta.Voltou}, {semVolta.Letras} letra(s)");
			}
			finally { Transformacao.DigitaAsCegasDeTeste = false; }
			Transformacao.FaixasPorCimaDoChatDeTeste = true;
			try
			{
				var coberto = await DigitarNoMeio("defeito-c10h-a-faixa-por-cima");
				Checa("   (defeito injetado: `FaixasPorCimaDoChatDeTeste`) a faixa de baixo fica por cima do chat: a camada dele volta, e a linha de "
					  + "quem digita some atras do preto -- a regua do C10h REPROVA", coberto.Voltou && (coberto.Letras < 10 || SemJanela),
					  $"voltou {coberto.Voltou}, {coberto.Letras} letra(s)");
			}
			finally { Transformacao.FaixasPorCimaDoChatDeTeste = false; }

			// ---- quem ja estava digitando quando a estreia nasce
			Tecla(Key.Enter);
			await Quadros(2);
			bool digitandoAntes = Chat.Digitando && chat.LinhaAbertaDeTeste;
			_cena = NoMeuCorpo(wr);
			_cena.SetProcess(false);   // o relogio dela ainda nao andou: o que se mede e o nascimento
			await Quadros(2);
			bool semPiscar = !Fora(chat) && Fora(hud) && Chat.Digitando && chat.LinhaAbertaDeTeste;
			Tecla(Key.Escape);
			await Quadros(2);
			Bombear(_cena, 0.3);
			bool depoisSai = !Chat.Digitando && Fora(chat);
			Checa("C10i. **QUEM ESTA DIGITANDO QUANDO A ESTREIA NASCE NAO PERDE O CAMPO**: a linha continua aberta com o teclado, e a camada do chat "
				  + "nem chega a sair (o painel sai) -- antes de o relogio da cena andar",
				  digitandoAntes && semPiscar, $"digitando antes {digitandoAntes}, sem piscar {semPiscar}");
			Checa("C10i2. ...e desistida a frase, o chat sai da tela com o resto", depoisSai, $"depois sai {depoisSai}");
			DescartarEVoltarPraBase(mundo, eu, wr);
			await Segundos(0.4);

			// ---- uma TELA aberta com um campo de texto em que quem joga esta digitando (a caixa de texto do menu do E, a busca do menu P)
			var telaComCampo = new CanvasLayer { Name = "TelaComCampo", Layer = 4 };
			var campo = new LineEdit { Name = "Campo", Position = new Vector2(980, 260), Size = new Vector2(160, 40) };
			telaComCampo.AddChild(campo);
			AddChild(telaComCampo);
			await Quadros(2);
			campo.GrabFocus();
			await Quadros(1);
			bool comOTeclado = campo.HasFocus();
			_cena = NoMeuCorpo(wr);
			_cena.SetProcess(false);
			await Quadros(2);
			bool ficouNaTela = !Fora(telaComCampo) && campo.HasFocus() && Fora(hud);
			campo.ReleaseFocus();   // o clique no botao "Gravar" da caixa leva o teclado do campo
			Bombear(_cena, 0.3);
			bool continuaSemOTeclado = !Fora(telaComCampo) && Fora(hud);
			Bombear(_cena, 1.6);
			bool continuaDepois = !Fora(telaComCampo) && telaComCampo.Offset == Vector2.Zero;
			Checa("C10k. **QUEM DIGITA NUM CAMPO DE UMA TELA NAO ESCREVE AS CEGAS**: a tela de bancada, aberta e com o teclado no campo de texto "
				  + "dela quando a estreia nasce, FICA na tela (o painel sai) e o campo continua com o teclado -- e ela voltou a ser do dono DE "
				  + "VEZ: largado o campo (o clique no botao de gravar o leva), a tela continua onde esta, e nao foge de baixo do mouse",
				  comOTeclado && ficouNaTela && continuaSemOTeclado && continuaDepois,
				  $"com o teclado {comOTeclado}, ficou {ficouNaTela}, continua sem ele {continuaSemOTeclado}, e depois {continuaDepois}");
			DescartarEVoltarPraBase(mundo, eu, wr);
			telaComCampo.Free();
			await Quadros(3);

			// ---- os dois jogos de letra com prazo: sao jogo, e nao interface
			ClashQte qte = Camadas().OfType<ClashQte>().First();
			CanvasItem letrasDoQte = qte.GetChildren().OfType<CanvasItem>().First();
			letrasDoQte.Visible = true;   // o embate esta correndo: as letras dele estao na tela
			_cena = NoMeuCorpo(wr);
			_cena.SetProcess(false);
			bool qteFicou = Transformacao.MostraAlgo(qte) && !Fora(qte) && Fora(hud) && !Transformacao.EhDeInterface(qte);
			letrasDoQte.Visible = false;
			Checa("C10l. **O QTE DO EMBATE NAO SAI DA TELA**: com as letras dele acesas quando a estreia nasce (a que nasce da raiva chega do "
				  + "servidor no meio de um embate), a camada dele fica onde esta -- e jogo, com prazo, e nao interface; o painel sai",
				  qteFicou, $"mostrando e no lugar {qteFicou}; o QTE esta em {qte.Offset}, e de interface: {Transformacao.EhDeInterface(qte)}");
			DescartarEVoltarPraBase(mundo, eu, wr);
			await Quadros(3);
			TelaDoTreinoFocado anel = Camadas().OfType<TelaDoTreinoFocado>().First();
			CanvasItem letrasDoAnel = anel.GetChildren().OfType<CanvasItem>().First();
			letrasDoAnel.Visible = true;   // o treino focado esta correndo: o anel e a letra da vez estao na tela
			_cena = NoMeuCorpo(wr);
			_cena.SetProcess(false);
			bool anelFicou = Transformacao.MostraAlgo(anel) && !Fora(anel) && Fora(hud) && !Transformacao.EhDeInterface(anel);
			letrasDoAnel.Visible = false;
			Checa("C10m. **NEM O ANEL DO TREINO FOCADO**: com a letra da vez acesa quando a estreia nasce, a camada dele fica onde esta (o "
				  + "servidor conta cada letra perdida); o painel sai",
				  anelFicou, $"mostrando e no lugar {anelFicou}; o anel esta em {anel.Offset}, e de interface: {Transformacao.EhDeInterface(anel)}");
			DescartarEVoltarPraBase(mundo, eu, wr);
			await Quadros(3);

			// ---- a dica "[E] ..." que acenderia sozinha no meio da cena: um corpo morre ao lado de quem vira
			if (Jandirus.Server.GameServer.Instance is { } srvDaDica && MenuDeInteracao.Instancia is { } doE)
			{
				int obrasDaDica = srvDaDica.ObrasAgoraNaFotoDeCorpos();
				try
				{
					int vizinho = srvDaDica.ForjarParaAFotoDeCorpos(eu, new Jandirus.Core.World.Vec2(1 * T, 0), "Vizinho", 50_000);
					bool chegouOVizinho = await Ate(() => mundo.CorpoDeTeste(vizinho) != null, 10);
					await Segundos(0.6);
					bool semDicaAntes = !Transformacao.MostraAlgo(doE);   // um corpo vivo e de pe nao tem dica
					_cena = NoMeuCorpo(wr);
					Bombear(_cena, 1.6);
					bool morreu = srvDaDica.MatarNaFotoDeCorpos(vizinho);
					bool haCadaver = await Ate(() => srvDaDica.CadaverPertoNaFotoDeCorpos(eu).Id != 0, 5);
					// PRIMEIRO O DEFEITO: com a regra desligada a dica ACENDE no meio da cena -- e isso prova que o cliente ja ve o cadaver, e
					// que a amostra de baixo (a dica calada) mede a regra, e nao um cadaver que ainda nao chegou.
					MenuDeInteracao.DicaNaCutsceneDeTeste = true;
					bool acenderia;
					int letrasComDefeito;
					try
					{
						acenderia = await Ate(() => Transformacao.MostraAlgo(doE), 5);
						await Quadros(2);
						Image? comDefeito = await Foto("defeito-a-dica-acende-no-meio-da-cutscene");
						Rect2 rdD = doE.RetanguloDaDicaDeTeste;
						letrasComDefeito = comDefeito == null ? -1 : DaCor(comDefeito, new Rect2(rdD.Position / visivel, rdD.Size / visivel), Tema.Destaque);
					}
					finally { MenuDeInteracao.DicaNaCutsceneDeTeste = false; }
					Checa("   (defeito injetado: `MenuDeInteracao.DicaNaCutsceneDeTeste`) com um cadaver ao lado a dica do [E] ACENDE no meio da cutscene, "
						  + "com as letras laranja na foto -- a regua do C10j REPROVA", acenderia && (SemJanela || letrasComDefeito > 40),
						  $"acendeu {acenderia}, {letrasComDefeito} pixel(s) da cor da dica");
					await Quadros(3);
					Image? comOCadaver = await Foto("um-cadaver-ao-lado-no-meio-da-cutscene");
					bool calada = !Transformacao.MostraAlgo(doE) && !Fora(doE) && Fora(hud);
					DescartarEVoltarPraBase(mundo, eu, wr);
					bool dicaAcendeu = await Ate(() => Transformacao.MostraAlgo(doE), 3);
					await Quadros(3);
					Image? comADica = await Foto("a-dica-do-e-depois-da-cutscene");
					Rect2 rd = doE.RetanguloDaDicaDeTeste;
					Rect2 daDica = new(rd.Position / visivel, rd.Size / visivel);
					// AS LETRAS DA DICA PELA COR DELAS (o laranja do tema): a areia clara da cratera, que fica debaixo da dica, nao e laranja
					int letrasNoMeio = comOCadaver == null ? -1 : DaCor(comOCadaver, daDica, Tema.Destaque);
					int letrasDepois = comADica == null ? -1 : DaCor(comADica, daDica, Tema.Destaque);
					Checa("C10j. **A DICA DO [E] NAO ACENDE NO MEIO DA CUTSCENE**: um corpo morre a um tile de quem vira aos 1,6 s -- a camada do menu do "
						  + "E esta no lugar (nao mostrava nada quando a cena nasceu) e a dica fica APAGADA, sem letra laranja na foto; acabada a "
						  + "cena, a dica do cadaver acende e esta na foto",
						  chegouOVizinho && semDicaAntes && morreu && haCadaver && calada && dicaAcendeu
						  && (SemJanela || (letrasNoMeio < 5 && letrasDepois > 40)),
						  $"chegou {chegouOVizinho}, sem dica antes {semDicaAntes}, morreu {morreu}, cadaver {haCadaver}, calada {calada}, acendeu depois "
						+ $"{dicaAcendeu}; pixels da cor da dica: {letrasNoMeio} no meio, {letrasDepois} depois (em {rd})");
				}
				finally { srvDaDica.LimparAFotoDeCorpos(obrasDaDica); }
				await Segundos(1.0);
			}
			else Checa("C10j. (premissa) o servidor e o menu do E estao neste processo, pra por um cadaver ao lado de quem vira", false);
			await Segundos(0.4);
		}

		// ======================================================== C7. o SSJ2: a cutscene espera o preludio
		Nota("---- C7. a estreia do SSJ2: a cutscene so comeca quando o preludio acaba ----");
		// NO RELOGIO DE VERDADE: o fundo do preludio tem relogio proprio, e o que se pergunta e o encontro dos dois
		_cena = NoMeuCorpo(ssj2);
		await AteOSegundo(2.0);
		await Quadros(2);
		bool noPreludio = FundoDaEstreia.Ativo != null && _cena.CutsceneDeTeste && !_cena.FaixasDeTeste.NaTela && !mundo.CameraDaCenaDeTeste.Ligada
						  && Math.Abs(mundo.ZoomDaCameraDeTeste - cheio) < 0.01f && !hud.Visible;
		await AteOSegundo(Cinematicas.SegundosDoPreludio + 1.2);
		await Quadros(2);
		Checa("C7. **NO SSJ2 A CUTSCENE ESPERA O PRELUDIO** (o fundo dele apaga toda camada de tela): aos 2,0 s, com o fundo aberto, nao ha faixa "
			  + "nem camera tomada; 1,2 s depois do preludio o fundo fechou, as faixas estao na tela e a camera no plano perto -- e a interface, "
			  + "que a cutscene tirou da tela no nascimento da cena, NAO voltou com o fim do preludio: ele acendeu de volta o painel e o chat que "
			  + "apagou, e os dois continuam FORA da tela",
			  noPreludio && FundoDaEstreia.Ativo == null && _cena.FaixasDeTeste.NaTela && mundo.CameraDaCenaDeTeste.Zoom == perto
			  && Math.Abs(mundo.ZoomDaCameraDeTeste - perto) < 0.01f && InterfaceAVista() == 0 && hud.Visible && chat.Visible && Fora(hud) && Fora(chat),
			  $"no preludio {noPreludio}; depois: fundo {(FundoDaEstreia.Ativo == null ? "fechado" : "aberto")}, faixas {_cena.FaixasDeTeste.NaTela}, "
			+ $"{mundo.ZoomDaCameraDeTeste:0.##}x, painel {(hud.Visible ? "aceso" : "apagado")} em {hud.Offset}, chat {(chat.Visible ? "aceso" : "apagado")} em {chat.Offset}");
		FundoDaEstreia.Ativo?.Fechar();
		DescartarEVoltarPraBase(mundo, eu, ssj2);
		await Segundos(0.5);

		// ======================================================== C9. o lock-on espera a cutscene
		Nota("---- C9. com um alvo travado: a camera do lock-on espera a cutscene ----");
		if (Jandirus.Server.GameServer.Instance is { } srv)
		{
			bool caixaAntes = Boot.Config.CameraDoLockOn;
			Boot.Config.CameraDoLockOn = true;
			int obrasAntes = srv.ObrasAgoraNaFotoDeCorpos();
			try
			{
				int alvo = srv.ForjarParaAFotoDeCorpos(eu, new Jandirus.Core.World.Vec2(4 * T, 0), "Alvo", 50_000);
				bool chegou = await Ate(() => mundo.CorpoDeTeste(alvo) != null, 10);
				mundo.TravarNoMaisPerto();
				await Segundos(1.5);
				Vector2 meio = mundo.CorpoDeTeste(alvo) is { } ca ? (ca.GlobalPosition - corpo.GlobalPosition) / 2f : Vector2.Zero;
				Checa("C9. (premissa) travado num corpo a quatro tiles, a camera do lock-on esta no meio dos dois -- dois tiles pro lado dele",
					  chegou && cli.AlvoId == alvo && meio.X > 1.5f * T && mundo.DeslocamentoDaCameraDeTeste.DistanceTo(meio) < 6f,
					  $"alvo {cli.AlvoId} (forjado {alvo}); deslocamento {mundo.DeslocamentoDaCameraDeTeste}, o meio {meio}");
				_cena = NoMeuCorpo(ssj1);
				Bombear(_cena, 1.6);
				await Segundos(1.5);
				Vector2 pedido = mundo.CameraDaCenaDeTeste.Desloc, real = mundo.DeslocamentoDaCameraDeTeste;
				Checa("C9b. **A CUTSCENE E DONA DA CAMERA**: com o alvo ainda travado, o deslocamento do lock-on voltou a zero e a camera esta onde "
					  + "o plano pede -- em cima de quem vira, no zoom do plano",
					  cli.AlvoId == alvo && real.DistanceTo(pedido) < 1f && Math.Abs(mundo.ZoomDaCameraDeTeste - perto) < 0.01f,
					  $"o plano pede {pedido}; a camera esta em {real}, {mundo.ZoomDaCameraDeTeste:0.##}x");
				World.LockOnPorBaixoDaCutsceneDeTeste = true;
				try
				{
					await Segundos(1.5);
					Checa("   (defeito injetado: `World.LockOnPorBaixoDaCutsceneDeTeste`) o lock-on continua puxando: o plano fechado enquadra o meio "
						  + "dos dois, e nao quem vira -- a regua do C9b REPROVA",
						  mundo.DeslocamentoDaCameraDeTeste.X > meio.X * 0.7f, $"a camera esta em {mundo.DeslocamentoDaCameraDeTeste}");
				}
				finally { World.LockOnPorBaixoDaCutsceneDeTeste = false; }
				DescartarEVoltarPraBase(mundo, eu, ssj1);
				await Segundos(1.5);
				Checa("C9c. ...e acabada a cena O LOCK-ON VOLTA: a camera esta de novo no meio dos dois, no zoom do jogador",
					  mundo.DeslocamentoDaCameraDeTeste.DistanceTo(meio) < 6f && Math.Abs(mundo.ZoomDaCameraDeTeste - cheio) < 0.01f,
					  $"deslocamento {mundo.DeslocamentoDaCameraDeTeste}, o meio {meio}; {mundo.ZoomDaCameraDeTeste:0.##}x");
			}
			finally
			{
				cli.SendAlvo(0);
				srv.LimparAFotoDeCorpos(obrasAntes);
				Boot.Config.CameraDoLockOn = caixaAntes;
			}
			await Segundos(1.5);
		}
		else Checa("C9. (premissa) o servidor esta neste processo, pra forjar o alvo do lock-on", false);

		// ======================================================== C12. a camada que morre junto com a cena
		// A troca de zona derruba as duas no mesmo quadro: a vigia nao viu a camada morrer, e ela ainda esta na lista do que volta. A
		// CAMADA DE BANCADA E A PRIMEIRA DA ARVORE (filha da raiz, no indice zero): e a primeira da lista -- a volta passa por ela ANTES
		// do painel e do chat. (Uma camada morta no FIM da lista nao prova nada: quando a volta tropeca nela, os outros ja voltaram.)
		Nota("---- C12. a camada que morre junto com a cena ----");
		CanvasLayer MorreJunto()
		{
			var camada = new CanvasLayer { Name = "TelaQueMorreComACena", Layer = 4 };
			camada.AddChild(new ColorRect { Name = "Raiz", Color = new Color(1f, 0f, 1f), Position = new Vector2(980, 260), Size = new Vector2(160, 90), MouseFilter = Control.MouseFilterEnum.Ignore });
			GetTree().Root.AddChild(camada);
			GetTree().Root.MoveChild(camada, 0);
			return camada;
		}
		CanvasLayer camadaMorta = MorreJunto();
		_cena = NoMeuCorpo(wr);
		Bombear(_cena, 1.6);
		bool saiuComACena = Fora(camadaMorta) && Fora(hud) && Fora(chat) && ReferenceEquals(Camadas().First(), camadaMorta);
		camadaMorta.Free();
		DescartarEVoltarPraBase(mundo, eu, wr);   // sem bombear: a camada morta ainda esta na lista do que volta
		await Quadros(3);
		bool voltouInteira = !Fora(hud) && !Fora(chat) && hud.Offset == Vector2.Zero && chat.Offset == Vector2.Zero && !Transformacao.InterfaceForaDaTela;
		Checa("C12. **A CAMADA QUE MORRE JUNTO COM A CENA NAO ESTRAGA A VOLTA**: a primeira camada da arvore, tirada da tela aberta, e liberada "
			  + "sem a vigia ver e a cena e descartada em seguida -- a volta pula a morta, e o painel e o chat estao no lugar",
			  saiuComACena && voltouInteira, $"saiu (e era a primeira da arvore) {saiuComACena}, voltou {voltouInteira}; painel em {hud.Offset}, chat em {chat.Offset}");
		Transformacao.VoltaSemConferirDeTeste = true;
		try
		{
			CanvasLayer outraMorta = MorreJunto();
			_cena = NoMeuCorpo(wr);
			Bombear(_cena, 1.6);
			outraMorta.Free();
			DescartarEVoltarPraBase(mundo, eu, wr);
			await Quadros(3);
			Checa("   (defeito injetado: `VoltaSemConferirDeTeste`) a volta tropeca na camada morta e para ali: o painel e o chat FICAM fora da tela "
				  + "-- a regua do C12 REPROVA", Fora(hud) && Fora(chat), $"painel em {hud.Offset}, chat em {chat.Offset}");
		}
		finally { Transformacao.VoltaSemConferirDeTeste = false; }
		// a lista ficou com as sobras da volta cortada: a cena seguinte tira a morta dela (a vigia) e devolve o resto na saida
		_cena = NoMeuCorpo(wr);
		Bombear(_cena, 0.3);
		DescartarEVoltarPraBase(mundo, eu, wr);
		await Quadros(3);
		Checa("C12b. ...e a cena seguinte CURA a lista que a volta cortada deixou: o painel e o chat de volta no lugar",
			  !Fora(hud) && !Fora(chat) && hud.Offset == Vector2.Zero && chat.Offset == Vector2.Zero && !Transformacao.InterfaceForaDaTela,
			  $"painel em {hud.Offset}, chat em {chat.Offset}");
		await Segundos(0.4);

		// ======================================================== C13. o ensaio do aquecimento abre e fecha a cutscene
		// (2026-11-17) DEPOIS DAS CENAS DE CIMA E ANTES DO C11: o defeito injetado daqui deixa a interface fora da tela ate a cena do ensaio sair
		// da arvore, e nenhuma regua de cima pode herdar isso. A cena do ensaio nasce em volta de um corpo de palco, longe do de quem joga.
		// (A regua C13e, a do ensaio com uma cutscene em curso, esta no bloco C10: e la que ha uma tela aberta no meio de uma cena.)
		Nota("---- C13. o ensaio do aquecimento abre e fecha a cutscene ----");
		Checa("C13. **O AQUECIMENTO ENSAIA A CUTSCENE**: quando o roteiro comecou o codigo dela ja tinha rodado -- as duas cenas que o ato da "
			  + "cinematica monta abriram e fecharam a cutscene, antes de qualquer estreia",
			  ensaiosDoLobby == 2, $"{ensaiosDoLobby} ensaio(s) no aquecimento");
		Checa("C13a. ...E NAO DEIXOU NADA FORA DO LUGAR: quando o roteiro comecou nenhuma camada de tela estava fora dela, e nenhuma cena segurava "
			  + "a interface",
			  foraDepoisDoLobby.Length == 0 && !seguravaDepoisDoLobby,
			  foraDepoisDoLobby.Length == 0 ? $"segurando a interface: {seguravaDepoisDoLobby}" : "fora da tela: " + foraDepoisDoLobby);
		{
			Cutscene.Plano[] planosDaEstreia = Cutscene.Planos(Cinematicas.NoDegrau(ssj1, DegrauDeCena.Estreia)!);
			Vector2 longe = corpo.GlobalPosition + new Vector2(60 * T, 0);
			int naTela = InterfaceAVista(), ensaiosAntes = Transformacao.EnsaiosDaCutsceneDeTeste;
			Checa("(montagem do C13) antes do ensaio o painel e o chat estao acesos e no lugar, e nenhuma cena segura a interface",
				  hud.Visible && chat.Visible && hud.Offset == Vector2.Zero && chat.Offset == Vector2.Zero && !Transformacao.InterfaceForaDaTela,
				  $"painel em {hud.Offset}, chat em {chat.Offset}");
			var palco = new Node2D { Name = "PalcoDaBancada" };
			mundo.AddChild(palco);
			Transformacao.Ensaiar(palco, longe);
			Transformacao? ensaiada = palco.GetChildren().OfType<Transformacao>().FirstOrDefault();
			Checa("C13b. **O ENSAIO ABRE E FECHA NA MESMA CHAMADA**: com a interface na tela, a porta do aquecimento (`Transformacao.Ensaiar`) roda o "
				  + "nascimento da cutscene com o plano de camera da ESTREIA da forma e a fecha -- a cena do ensaio sem cutscene aberta, o painel e o "
				  + "chat no lugar, as mesmas camadas de interface na tela, e nenhuma cena segurando a interface",
				  Transformacao.EnsaiosDaCutsceneDeTeste == ensaiosAntes + 1 && ensaiada is { CutsceneDeTeste: false }
				  && ensaiada.PlanosDeTeste.SequenceEqual(planosDaEstreia) && planosDaEstreia.Length > 2
				  && hud.Offset == Vector2.Zero && chat.Offset == Vector2.Zero && InterfaceAVista() == naTela && !Transformacao.InterfaceForaDaTela,
				  $"{Transformacao.EnsaiosDaCutsceneDeTeste - ensaiosAntes} ensaio(s) a mais; {ensaiada?.PlanosDeTeste.Length ?? -1} plano(s) contra "
				  + $"{planosDaEstreia.Length} da estreia; painel em {hud.Offset}, chat em {chat.Offset}; {InterfaceAVista()} camada(s) de interface na tela "
				  + $"contra {naTela} de antes");
			palco.Free();

			Transformacao.EnsaioNaoFechaDeTeste = true;
			try
			{
				palco = new Node2D { Name = "PalcoDaBancada" };
				mundo.AddChild(palco);
				Transformacao.Ensaiar(palco, longe);
			}
			finally { Transformacao.EnsaioNaoFechaDeTeste = false; }
			Checa("C13c. (defeito injetado: `EnsaioNaoFechaDeTeste`, o ensaio abre a cutscene e nao fecha) o painel e o chat ficam fora da tela -- a "
				  + "regua do C13b REPROVA", Fora(hud) && Fora(chat) && Transformacao.InterfaceForaDaTela, $"painel em {hud.Offset}, chat em {chat.Offset}");
			palco.Free();
			Checa("C13d. ...e a rede de seguranca: a cena do ensaio sai da arvore e a interface volta, sem camada de cutscene sobrando",
				  hud.Offset == Vector2.Zero && chat.Offset == Vector2.Zero && InterfaceAVista() == naTela && !Transformacao.InterfaceForaDaTela
				  && CamadasDaCutsceneNaArvore() == 0,
				  $"painel em {hud.Offset}, chat em {chat.Offset}; {InterfaceAVista()} camada(s) de interface na tela contra {naTela} de antes; "
				  + $"{CamadasDaCutsceneNaArvore()} de cutscene");
		}
		await Segundos(0.4);

		// ======================================================== C15. o X no meio da estreia, pelo servidor e no relogio de verdade
		// (2026-11-28, o pedido 263) O DONO, perguntado se o X no meio da cutscene da primeira transformacao devia ser ignorado ou cancelar
		// a transformacao: "Ignorar o X". E A UNICA FAMILIA DO ROTEIRO QUE PASSA PELO SERVIDOR: a estreia nasce pelo `admin_forma` (o host e
		// admin), o X sai pelo MESMO pacote que a tecla manda (`GameClient.SendTransformar(false)`, a linha do `LocalPlayer.LerAcoes`) e a
		// cena corre no relogio de verdade, o do cliente e o do servidor. A TRANCA DO CORPO E CONTADA A PARTIR DO QUE JA ESTAVA PRESO:
		// os defeitos injetados das familias de cima deixam uma presa de proposito (medido no jogo de antes, a rodada `qc2`: uma, ao
		// chegar aqui), e o C11, logo abaixo, deixa outra.
		// AS REGUAS DECIDEM QUANDO O SERVIDOR SOLTA O CORPO (o `SegundosPreso` da cena), e nao no fim dela: o tanque de Ki desta bancada e
		// pequeno, e solto o corpo o dreno do Super Saiyajin o esvazia em menos de 3 s -- a forma cairia sozinha, por outro motivo.
		// O CABELO SO E LIDO DEPOIS DA VIRADA: ate ela a cena do Super Saiyajin PISCA o penteado (`Efeito.PiscaCabelo`).
		Nota("---- C15. o X no meio da estreia do Super Saiyajin, pelo servidor e no relogio de verdade ----");
		if (Jandirus.Server.GameServer.Instance is not { } srvDoX || mundo.VisualLocalDeTeste is not { } meuBoneco)
			Checa("C15. (premissa) o servidor e o boneco do robo estao neste processo", false);
		else
		{
			string NoServidor() => srvDoX.FormaDoCorpoDeTeste(eu);
			bool BaseNasDuasPontas() => (cli.Atributos.FormaAtual == b || cli.Atributos.FormaAtual == 0) && NoServidor() == Catalogo.IdBase;
			Transformacao? daEstreia = null;
			// (2026-11-29, o pedido 268) o que o chat de quem joga recebe durante a estreia: o aviso do X ignorado (a regua C15b2)
			var ditasNaEstreia = new List<string>();
			// (2026-11-30, o pedido 269) ...e, a parte, o que chega pelo canal do say (a regua C15b6: a frase dita por alguem)
			var ditasNoSay = new List<string>();
			Action<Jandirus.Net.Protocol.Fala, string, string> ouvirAEstreia = (canal, _, texto) =>
			{
				ditasNaEstreia.Add(texto);
				if (canal == Jandirus.Net.Protocol.Fala.Diz) ditasNoSay.Add(texto);
			};
			cli.Falou += ouvirAEstreia;
			// (2026-11-30, o pedido 269) quantos ouvintes o chat de quem joga tem antes da estreia (a regua C15e2)
			int ouvintesAntes = cli.OuvintesDaFalaDeTeste;
			try
			{
				// a. a base nas duas pontas, e a ESTREIA do Super Saiyajin por acontecer no servidor
				srvDoX.EstreiaDeNovoNoTrailer(eu, Catalogo.IdSsj1);
				await Segundos(0.3);
				string cabeloDaBase = meuBoneco.CabeloDeTeste;
				int presosAntes = Transformacao.PresosDeTeste;
				Checa("C15. (montagem) antes: a base no fio e no servidor, nenhuma cena nas duas pontas, a interface na tela e o menu fechado",
					  BaseNasDuasPontas() && !srvDoX.EmCenaDeTeste(eu) && mundo.CenaEmCursoDeTeste(eu) == null
					  && !Transformacao.InterfaceForaDaTela && !MenuJogo.Aberto && cabeloDaBase.Length > 0,
					  $"fio {cli.Atributos.FormaAtual}, servidor '{NoServidor()}', {presosAntes} tranca(s) ja presa(s), cabelo '{cabeloDaBase}'");

				// b. a estreia pelo servidor: o pacote da forma chega antes da ficha lenta, e com o fio no Super Saiyajin a cena ja nasceu
				cli.SendVerbo("admin_forma", Catalogo.IdSsj1);
				bool estreou = await Ate(() => cli.Atributos.FormaAtual == ssj1.IdRede && mundo.CenaEmCursoDeTeste(eu) is { Rodando: true }, 12);
				daEstreia = mundo.CenaEmCursoDeTeste(eu);
				_cena = daEstreia;
				int ouvintesNaEstreia = cli.OuvintesDaFalaDeTeste;
				// (o fim da cena e lido na SAIDA dela da arvore: depois disso o node nao vale mais)
				Transformacao.FimDaCena fimDaEstreia = Transformacao.FimDaCena.Rodando;
				if (daEstreia is { } aCena) aCena.TreeExiting += () => fimDaEstreia = aCena.FimDeTeste;
				double preso = Cinematicas.NoDegrau(ssj1, DegrauDeCena.Estreia)!.SegundosPreso;
				Checa("C15a. (montagem) a ESTREIA nasce pelo servidor: o Super Saiyajin no fio e no servidor, o corpo preso nas duas pontas e a "
					  + "cutscene na tela",
					  estreou && daEstreia is { CutsceneDeTeste: true } && NoServidor() == Catalogo.IdSsj1 && srvDoX.EmCenaDeTeste(eu)
					  && Transformacao.PresosDeTeste == presosAntes + 1 && Transformacao.InterfaceForaDaTela,
					  $"fio {cli.Atributos.FormaAtual}, servidor '{NoServidor()}' (em cena {srvDoX.EmCenaDeTeste(eu)}), cutscene {daEstreia?.CutsceneDeTeste}, "
					  + $"{Transformacao.PresosDeTeste} tranca(s) (eram {presosAntes})");

				if (daEstreia != null)
				{
					// c. o X aos 4 s, pelo pacote da tecla
					// (2026-11-30, o pedido 269) ...com a foto da faixa de baixo ANTES dele (aos 3,4 s); um segundo depois dele, a porta da
					// frase e a foto da faixa COM ela (as reguas C15b2 e C15b3). O QUADRO MAIS LONGO desse segundo fica no detalhe da C15b2:
					// e nele que a letra DESTA cena nasce (a primeira do processo nasce antes, na C10f2: la esta a medida do primeiro uso)
					await AteOSegundo(3.4);
					Image? antesDoX = await Foto("x-na-estreia-antes-do-x");
					await AteOSegundo(4.0);
					cli.SendTransformar(false);
					ulong xNaEstreiaEm = Time.GetTicksMsec();
					double quadroMaisLongo = 0;
					while (Time.GetTicksMsec() - xNaEstreiaEm < 1000)
					{
						await Quadros(1);
						quadroMaisLongo = Math.Max(quadroMaisLongo, GetProcessDeltaTime());
					}
					var avisoNaEstreia = Aviso(daEstreia);
					Image? comAFrase = await Foto("x-na-estreia-a-frase-na-faixa");
					await Segundos(0.5);
					bool mesmaCena = IsInstanceValid(daEstreia) && daEstreia.Rodando && ReferenceEquals(mundo.CenaEmCursoDeTeste(eu), daEstreia);
					Checa("C15b. **O X NO MEIO DA ESTREIA NAO FAZ NADA** (o dono: 'Ignorar o X'): mandado aos 4 s pelo pacote da tecla, um segundo e "
						  + "meio depois o servidor continua no Super Saiyajin e com o corpo em cena, o fio tambem, e a cena do cliente e a mesma",
						  NoServidor() == Catalogo.IdSsj1 && srvDoX.EmCenaDeTeste(eu) && cli.Atributos.FormaAtual == ssj1.IdRede && mesmaCena,
						  $"servidor '{NoServidor()}' (em cena {srvDoX.EmCenaDeTeste(eu)}), fio {cli.Atributos.FormaAtual}, a mesma cena {mesmaCena} "
						  + $"(aos {(IsInstanceValid(daEstreia) ? daEstreia.TempoDeTeste : -1):0.0} s)");
					// (2026-11-29, o pedido 268) O AVISO DO X IGNORADO NA ESTREIA: chega pelo fio, e o chat esta FORA DA TELA -- a cutscene
					// (o pedido 236) tira a interface inteira ate a cena acabar.
					// (2026-11-30, o pedido 269) "QUEM APERTOU SO A LE QUANDO A CENA ACABA" DEIXOU DE VALER -- o dono, perguntado o que fazer
					// com a frase na estreia: "Mostrar na cena". A cena a escreve no meio da faixa de baixo: a porta dela, lida um segundo
					// depois do X (a frase inteira, no retangulo da faixa de baixo e centrada nele), e a foto (a regua de baixo)
					int avisosNaEstreia = ditasNaEstreia.Count(d => d.StartsWith("a transforma", StringComparison.Ordinal)
																	&& d.EndsWith("o terminou.", StringComparison.Ordinal));
					Rect2 faixaDeBaixo = new(0f, visivel.Y - Cutscene.AlturaDaFaixa, visivel.X, Cutscene.AlturaDaFaixa);
					Rect2 ondeAFrase = avisoNaEstreia.Onde;
					bool naFaixa = ondeAFrase.Position.Y >= faixaDeBaixo.Position.Y - 0.5f && ondeAFrase.End.Y <= faixaDeBaixo.End.Y + 0.5f
								   && ondeAFrase.Size.Y > 20f && (ondeAFrase.GetCenter() - faixaDeBaixo.GetCenter()).Length() < 1f;
					Checa("C15b2. (o pedido 269) **NA ESTREIA A FRASE APARECE NA PROPRIA CENA** (o dono: 'Mostrar na cena'): o X ignorado deixa no "
						  + "chat a linha 'a transformacao ainda nao terminou.' (uma), o painel e o chat continuam fora da tela, e um segundo depois "
						  + "a cutscene tem a frase escrita, inteira, no meio da faixa de baixo",
						  avisosNaEstreia == 1 && Transformacao.InterfaceForaDaTela && Fora(hud) && Fora(chat) && avisoNaEstreia.NaTela
						  && avisoNaEstreia.Texto == Cutscene.AvisoDoGestoIgnorado && avisoNaEstreia.Opacidade == 1f && naFaixa,
						  $"{avisosNaEstreia} aviso(s) no chat; interface fora {Transformacao.InterfaceForaDaTela}, painel fora {Fora(hud)}, "
						  + $"chat fora {Fora(chat)}; a frase na tela {avisoNaEstreia.NaTela} ('{avisoNaEstreia.Texto}', opacidade "
						  + $"{avisoNaEstreia.Opacidade:0.00}) em {ondeAFrase} (a faixa de baixo e {faixaDeBaixo}); o quadro mais longo do segundo "
						  + $"depois do X: {quadroMaisLongo * 1000:0.0} ms");
					// A FOTO: as letras estao na linha do meio da faixa de baixo, e SO nela -- o resto das duas faixas continua preto; na foto
					// de antes do X a linha esta preta
					int letrasAntes = antesDoX == null ? -1 : Claros(antesDoX, LinhaDaFrase(visivel), 0.5f);
					int letras = comAFrase == null ? -1 : Claros(comAFrase, LinhaDaFrase(visivel), 0.5f);
					int foraDaLinha = comAFrase == null ? -1 : ForaDaLinhaDaFrase(comAFrase, visivel);
					Checa("C15b3. (o pedido 269, a foto) **AS LETRAS ESTAO NA LINHA DO MEIO DA FAIXA DE BAIXO, E SO NELA**: antes do X a linha esta "
						  + "preta; um segundo depois dele ela tem as letras da frase, e o resto das duas faixas continua preto",
						  comAFrase == null || antesDoX == null ? SemJanela : letrasAntes == 0 && letras > LetrasDaFrase && foraDaLinha == 0,
						  $"{letrasAntes} pixel(s) claro(s) na linha antes do X, {letras} com a frase; {foraDaLinha} no resto das duas faixas");

					// (2026-11-30, o pedido 269) A FRASE SAI SOZINHA: o tempo dela na tela e conta do Core (`Cutscene.AvisoNaCena`), medido aqui
					// do X ate ela sumir -- com a cutscene em curso, a mesma cena, e a interface ainda fora
					bool saiu = await Ate(() => !Aviso(daEstreia).NaTela, Cutscene.AvisoNaCena + 2.5);
					double durou = (Time.GetTicksMsec() - xNaEstreiaEm) / 1000.0;
					Image? semAFrase = await Foto("x-na-estreia-a-frase-saiu");
					int letrasDepois = semAFrase == null ? -1 : Claros(semAFrase, LinhaDaFrase(visivel), 0.5f);
					Checa("C15b4. (o pedido 269) **A FRASE SAI SOZINHA**: uns 4 s depois do X ela nao esta mais na faixa (a linha da foto volta a "
						  + "ficar preta), e a cutscene segue -- a mesma cena, em curso, com a interface fora da tela",
						  saiu && durou > Cutscene.AvisoNaCena - 0.5 && durou < Cutscene.AvisoNaCena + 1.5 && (semAFrase == null ? SemJanela : letrasDepois == 0)
						  && IsInstanceValid(daEstreia) && daEstreia.Rodando && daEstreia.CutsceneDeTeste && Transformacao.InterfaceForaDaTela,
						  $"saiu {saiu}, {durou:0.00} s depois do X (a frase fica {Cutscene.AvisoNaCena:0.#} s na tela); {letrasDepois} pixel(s) "
						  + "claro(s) na linha");

					// (2026-11-30, o pedido 269) SO ESSA FRASE, E SO DO SERVIDOR: outro recado do servidor (o anuncio de admin, no mesmo canal)
					// chega ao chat e NAO vai pra faixa; e a MESMA frase dita por alguem no say (aqui, por mim mesmo) tambem nao
					cli.SendVerbo("admin_anunciar", "regua do pedido 269");
					bool anuncioChegou = await Ate(() => ditasNaEstreia.Any(d => d.Contains("regua do pedido 269")), 3);
					await Segundos(0.5);
					bool anuncioNaFaixa = Aviso(daEstreia).NaTela;
					Checa("C15b5. (o pedido 269) **SO ESSA FRASE**: outro recado do servidor (o anuncio de admin, no mesmo canal) chega ao chat de "
						  + "quem joga e nao aparece na faixa",
						  anuncioChegou && !anuncioNaFaixa, $"o anuncio chegou {anuncioChegou}; na faixa {anuncioNaFaixa}");
					cli.SendChat(Jandirus.Net.Protocol.Fala.Diz, Cutscene.AvisoDoGestoIgnorado);
					bool ditaChegou = await Ate(() => ditasNoSay.Contains(Cutscene.AvisoDoGestoIgnorado), 3);
					await Segundos(0.5);
					bool ditaNaFaixa = Aviso(daEstreia).NaTela;
					Checa("C15b6. (o pedido 269) **E SO DO SERVIDOR**: a mesma frase DITA por alguem (no say, letra por letra) chega ao chat e nao "
						  + "aparece na faixa -- quem esta perto nao poe letra na cutscene de ninguem",
						  ditaChegou && !ditaNaFaixa, $"a frase dita chegou {ditaChegou} [{string.Join(" | ", ditasNoSay.TakeLast(2))}]; na faixa {ditaNaFaixa}");

					// (2026-11-30, o pedido 269) UMA SEGUNDA CHEGADA RECOMECA O TEMPO: o servidor avisa uma vez por cena DELE, e a cena de outra
					// forma que nasce por cima desta devolve o aviso com esta cutscene ainda na tela. Aqui a segunda chegada vem pela porta de
					// bancada do `Falou`: nesta cena o servidor ja avisou
					bool vaziaAntes = !Aviso(daEstreia).NaTela;
					cli.FalaDeTeste(Jandirus.Net.Protocol.Fala.Sistema, "", Cutscene.AvisoDoGestoIgnorado);
					await Segundos(0.7);
					var deNovo = Aviso(daEstreia);
					int letrasNaEstreia = IsInstanceValid(daEstreia) ? daEstreia.LetrasNaFaixaDeTeste : -1;
					Checa("C15b7. (o pedido 269) **UMA SEGUNDA CHEGADA RECOMECA O TEMPO DA FRASE**: com a primeira ja fora da faixa, a frase que "
						  + "chega de novo na mesma cutscene aparece inteira outra vez -- na MESMA letra: a cena continua com uma so",
						  vaziaAntes && deNovo.NaTela && deNovo.Opacidade == 1f && deNovo.Texto == Cutscene.AvisoDoGestoIgnorado && letrasNaEstreia == 1,
						  $"a faixa vazia antes {vaziaAntes}; 0,7 s depois da segunda chegada: na tela {deNovo.NaTela}, opacidade {deNovo.Opacidade:0.00}, "
						  + $"{letrasNaEstreia} letra(s) na cena");

					// d. o servidor solta o corpo e a virada veste a forma: as duas pontas contam a mesma historia
					bool soltou = await Ate(() => !srvDoX.EmCenaDeTeste(eu) && Transformacao.PresosDeTeste <= presosAntes, preso + 15);
					ulong soltoEm = Time.GetTicksMsec();
					await Quadros(3);
					string cabeloNaVirada = meuBoneco.CabeloDeTeste, noServidorNaVirada = NoServidor();
					ushort noFioNaVirada = cli.Atributos.FormaAtual;
					double aosQuantos = IsInstanceValid(daEstreia) ? daEstreia.TempoDeTeste : -1;
					// (a guarda do passo e. sai JA, antes da foto: solto o corpo o dreno comeca, e a foto para o processo por um instante)
					ulong xEm = Time.GetTicksMsec();
					cli.SendTransformar(false);
					bool caiu = await Ate(() => NoServidor() == Catalogo.IdBase, 1.0);
					await Foto("x-na-estreia-a-virada");
					Checa("C15c. **E A TRANSFORMACAO SEGUE ATE O FIM**: quando o servidor solta o corpo (o tempo que a cena prende) ele ESTA no Super "
						  + "Saiyajin, o fio tambem, e o boneco vestiu o cabelo da forma na virada -- as duas pontas contam a mesma historia",
						  soltou && aosQuantos >= preso - 0.5 && noServidorNaVirada == Catalogo.IdSsj1 && noFioNaVirada == ssj1.IdRede
						  && cabeloNaVirada.Length > 0 && cabeloNaVirada != cabeloDaBase,
						  $"solto aos {aosQuantos:0.0} s da cena (ela prende {preso:0.#} s); servidor '{noServidorNaVirada}', fio {noFioNaVirada}, "
						  + $"cabelo '{cabeloNaVirada}' (o da base e '{cabeloDaBase}')");

					// e. a guarda, e a prova de que o pacote do X chega la: SOLTO O CORPO, o mesmo pacote devolve a base. E FOI O X, e nao o
					// Ki acabando: ele saiu a menos de 0,8 s de o servidor soltar o corpo, e o dreno precisa de mais de 2 s pra esvaziar o tanque
					Checa("C15d. (guarda) **SOLTO O CORPO, O X VOLTA A VALER**: o mesmo pacote, mandado logo depois da virada, devolve a base no "
						  + "servidor em menos de um segundo -- e e a prova de que o pacote do X chega la",
						  noServidorNaVirada == Catalogo.IdSsj1 && caiu && xEm - soltoEm < 800,
						  $"antes do X o servidor em '{noServidorNaVirada}'; o X saiu {xEm - soltoEm} ms depois de o servidor soltar o corpo; "
						  + $"depois em '{NoServidor()}'");

					// f. a cena acaba sozinha, e nao sobra no boneco o cabelo de uma forma que o servidor nao tem
					bool acabouSozinha = await Ate(() => mundo.CenaEmCursoDeTeste(eu) == null && !Transformacao.InterfaceForaDaTela, 15);
					await Ate(BaseNasDuasPontas, 4);
					await Segundos(0.5);
					await Foto("x-na-estreia-depois-da-cena");
					// (2026-11-29, o pedido 267) O FIM DA CENA MUDOU: a base que o X da guarda devolveu chega com a estreia ainda na CAUDA (a
					// cena dura mais que o tempo que prende), e a cena de uma forma que o servidor ja trocou acaba ALI -- era `Sozinha`.
					Checa("C15e. ...e A CENA NAO DEIXA NADA: ela acaba quando a base do X chega (a forma dela foi trocada), a interface de volta, o "
						  + "corpo solto, a base nas duas pontas e o boneco com o cabelo da base -- o defeito era o cabelo do Super Saiyajin num "
						  + "boneco que o servidor tinha na base",
						  acabouSozinha && fimDaEstreia == Transformacao.FimDaCena.FormaMudou && BaseNasDuasPontas() && meuBoneco.CabeloDeTeste == cabeloDaBase
						  && Transformacao.PresosDeTeste == presosAntes && !Fora(hud) && !Fora(chat),
						  $"acabou {acabouSozinha} ({fimDaEstreia}); fio {cli.Atributos.FormaAtual}, servidor '{NoServidor()}', cabelo '{meuBoneco.CabeloDeTeste}' "
						  + $"(o da base e '{cabeloDaBase}'), {Transformacao.PresosDeTeste} tranca(s) (eram {presosAntes}), painel em {hud.Offset}");
					// (2026-11-30, o pedido 269) A CENA QUE ACABA DEIXA DE OUVIR O CHAT: o ouvinte que ficasse seguraria a cena morta na memoria
					int ouvintesDepois = cli.OuvintesDaFalaDeTeste;
					Checa("C15e2. (o pedido 269) **A CENA QUE ACABA DEIXA DE OUVIR O CHAT**: a cutscene se inscreve no chat de quem joga enquanto "
						  + "segura a interface fora da tela (um ouvinte a mais durante a estreia), e quando a cena acaba o numero de ouvintes "
						  + "volta ao de antes",
						  ouvintesNaEstreia == ouvintesAntes + 1 && ouvintesDepois == ouvintesAntes,
						  $"{ouvintesAntes} ouvinte(s) antes, {ouvintesNaEstreia} durante a estreia, {ouvintesDepois} depois");

					// g. (2026-11-28, o pedido 264) E NA CENA ENCURTADA TAMBEM -- o dono: "Sim, em toda cena". A segunda transformacao (a
					// estreia ja foi vista, e a maestria esta longe dos 50%: a regua confere que foi a curta que nasceu) toca a cena
					// curta, sem cutscene. O X vai aos 2 s dela; as reguas decidem quando o servidor solta o corpo, como em cima, e o X
					// da guarda sai logo depois (a prova de que foi ele e o tempo).
					double presoNaCurta = Cinematicas.NoDegrau(ssj1, DegrauDeCena.Curta)!.SegundosPreso;
					cli.SendVerbo("admin_forma", Catalogo.IdSsj1);
					bool curtaNasceu = await Ate(() => cli.Atributos.FormaAtual == ssj1.IdRede
													   && mundo.CenaEmCursoDeTeste(eu) is { Rodando: true, CutsceneDeTeste: false }, 12);
					_cena = mundo.CenaEmCursoDeTeste(eu);
					await AteOSegundo(2.0);
					cli.SendTransformar(false);
					await Segundos(1.5);
					bool mudoNaCurta = NoServidor() == Catalogo.IdSsj1 && srvDoX.EmCenaDeTeste(eu);
					bool soltouACurta = await Ate(() => !srvDoX.EmCenaDeTeste(eu) && Transformacao.PresosDeTeste <= presosAntes, presoNaCurta + 10);
					ulong curtaSoltaEm = Time.GetTicksMsec();
					await Quadros(3);
					string cabeloNaCurta = meuBoneco.CabeloDeTeste, servidorNaCurta = NoServidor();
					ulong xNaCurtaEm = Time.GetTicksMsec();
					cli.SendTransformar(false);
					bool caiuDaCurta = await Ate(() => NoServidor() == Catalogo.IdBase, 1.0);
					Checa("C15f. (o pedido 264) **NA CENA ENCURTADA TAMBEM** (o dono: 'Sim, em toda cena'): o X mandado aos 2 s da cena curta nao "
						  + "faz nada -- um segundo e meio depois o servidor continua no Super Saiyajin e em cena --, e quando ele solta o corpo "
						  + "as duas pontas estao na forma",
						  curtaNasceu && mudoNaCurta && soltouACurta && servidorNaCurta == Catalogo.IdSsj1 && cabeloNaCurta.Length > 0
						  && cabeloNaCurta != cabeloDaBase,
						  $"a curta nasceu {curtaNasceu} (prende {presoNaCurta:0.#} s); 1,5 s depois do X o servidor mudo {mudoNaCurta}; solto "
						  + $"{soltouACurta}: servidor '{servidorNaCurta}', cabelo '{cabeloNaCurta}' (o da base e '{cabeloDaBase}')");
					bool curtaAcabou = await Ate(() => mundo.CenaEmCursoDeTeste(eu) == null, 8);
					await Ate(BaseNasDuasPontas, 4);
					await Segundos(0.5);
					await Foto("x-na-curta-depois-da-cena");
					Checa("C15g. (guarda) SOLTA A CENA CURTA, O X VOLTA A VALER -- o mesmo pacote, mandado logo depois de o servidor soltar o "
						  + "corpo, devolve a base em menos de um segundo (foi o X, e nao o Ki acabando) --, e a cena acaba com a base nas duas "
						  + "pontas e o cabelo da base no boneco",
						  servidorNaCurta == Catalogo.IdSsj1 && caiuDaCurta && xNaCurtaEm - curtaSoltaEm < 800 && curtaAcabou && BaseNasDuasPontas()
						  && meuBoneco.CabeloDeTeste == cabeloDaBase && Transformacao.PresosDeTeste == presosAntes,
						  $"antes do X o servidor em '{servidorNaCurta}'; o X saiu {xNaCurtaEm - curtaSoltaEm} ms depois de o servidor soltar o corpo "
						  + $"e caiu {caiuDaCurta}; a cena acabou {curtaAcabou}; no fim: servidor '{NoServidor()}', cabelo "
						  + $"'{meuBoneco.CabeloDeTeste}', {Transformacao.PresosDeTeste} tranca(s) (eram {presosAntes})");
					_cena = null;
				}
			}
			finally
			{
				cli.Falou -= ouvirAEstreia;
				// A SAIDA DEVOLVE O CORPO como o achou, venha o roteiro como vier: a cena de verdade sai (se ainda viver), o servidor volta
				// a base e o cliente veste a base (no jogo de antes o cabelo da forma ficava no boneco com o servidor na base)
				if (daEstreia != null && IsInstanceValid(daEstreia)) Descartar(daEstreia);
				Descartar(_cena);   // (a cena curta do passo g., se o roteiro saiu no meio dela)
				_cena = null;
				if (NoServidor() != Catalogo.IdBase) cli.SendVerbo("admin_forma", Catalogo.IdBase);
				mundo.AoMudarForma(eu, ssj1.IdRede, b, DegrauDeCena.Nenhuma);
			}
			await Ate(BaseNasDuasPontas, 6);
			await Segundos(0.5);
		}
		// ======================================================== C17. a frase do gesto ignorado na cena: em ingles, e no preludio do SSJ2
		await AFraseNaCenaEmInglesENoPreludio(mundo, cli, eu);
		// ======================================================== C16. o C duplo, a tecla de forma e a forma trocada no meio da cena
		await OsGestosEAFormaTrocadaNaCena(mundo, cli, corpo, atores, eu, hud, chat);
		// ======================================================== C11. a saida da cena que quebra no meio
		// POR ULTIMO: com o defeito ligado o resto da saida nao roda (a pose e a forma pendurada ficam por devolver), e nenhuma cena vem depois.
		Nota("---- C11. a saida da cena interrompida logo no comeco: a cutscene ja devolveu ----");
		Transformacao.SaidaQuebradaDeTeste = true;
		try
		{
			_cena = NoMeuCorpo(ssj1);
			Bombear(_cena, 1.6);
			await Quadros(3);
			bool presa = Fora(hud) && Fora(chat) && mundo.CameraDaCenaDeTeste.Ligada && Math.Abs(mundo.ZoomDaCameraDeTeste - perto) < 0.01f;
			Descartar(_cena);
			await Quadros(3);
			Checa("C11. **A CUTSCENE SAI PRIMEIRO**: com a saida da cena parando logo depois do primeiro passo (defeito injetado "
				  + "`SaidaQuebradaDeTeste`: o passo de baixo que quebra), a camera JA e do jogador e o painel e o chat JA estao no lugar -- a "
				  + "lista do que saiu da tela e estatica, e uma saida que quebrasse antes de devolver deixaria a tela sem painel ate o jogo fechar",
				  presa && !mundo.CameraDaCenaDeTeste.Ligada && Math.Abs(mundo.ZoomDaCameraDeTeste - cheio) < 0.01f
				  && hud.Offset == Vector2.Zero && chat.Offset == Vector2.Zero && !Transformacao.InterfaceForaDaTela,
				  $"no meio {presa}; depois: camera ligada {mundo.CameraDaCenaDeTeste.Ligada}, {mundo.ZoomDaCameraDeTeste:0.##}x, painel em {hud.Offset}, "
				+ $"chat em {chat.Offset}");
		}
		finally { Transformacao.SaidaQuebradaDeTeste = false; }
		_cena = null;
		mundo.AoMudarForma(eu, ssj1.IdRede, b, DegrauDeCena.Nenhuma);
		await Segundos(0.5);

		Checa("C8. depois de tudo a tela e a de sempre: a camera do jogador, sem camada de cutscene, o painel e o chat acesos e no lugar, e "
			  + "nenhuma camada de tela do jogo ficou fora dela",
			  !mundo.CameraDaCenaDeTeste.Ligada && Math.Abs(mundo.ZoomDaCameraDeTeste - cheio) < 0.01f && CamadasDaCutsceneNaArvore() == 0 && hud.Visible && chat.Visible
			  && !Camadas().Any(Fora), string.Join(", ", Camadas().Where(Fora).Select(c => c.Name.ToString())));

		Encerrar(_falha == 0 ? 0 : 1);
	}

	// =====================================================================
	// C16. O C DUPLO, A TECLA DE FORMA E A FORMA TROCADA NO MEIO DA CENA
	// =====================================================================
	/// <summary>
	/// (2026-11-29, o pedido 267) O dono, perguntado o que o C duplo e a tecla de forma deviam fazer no meio da cena de transformacao:
	/// *"Ignorar, como o X"*. PELO SERVIDOR E NO RELOGIO DE VERDADE, como a familia C15: o C duplo sai pela ACAO da tecla (dois toques, o
	/// que o `LocalPlayer.LerTeclaC` le) e pelo pacote dela (`GameClient.SendTransformar(true)`), a tecla de forma pelo pacote que ela
	/// manda (`SendVerbo("forma", id)`, a linha do `Atalhos.DispararForma`) e o X pelo dele. O PALCO e o da sonda do pedido 266: o poder
	/// e o tanque de quem tem o Super Saiyajin e o Super Saiyajin 2 (850 milhoes de BP: acima da maior porta pessoal do SSJ2; o tanque
	/// de Ki desse BP, pra forma nao cair por falta de Ki no meio da medida), as duas formas ja do personagem, com a maestria de cada
	/// caso, e os grades fora do caminho do C. CADA REGUA MONTA A CENA DELA: no jogo de antes o gesto do meio mudava a forma.
	/// E A FORMA TROCADA PELO SERVIDOR com a cena no ar -- o que eu disse ao dono no fecho do pedido 266: a cena nunca deixa no boneco
	/// uma forma que o servidor ja trocou. Quem troca aqui e o X no instante em que o servidor solta o corpo (o achado do 266) e o
	/// `admin_forma`, que nao tem portao.
	/// </summary>
	private async Tarefa OsGestosEAFormaTrocadaNaCena(World mundo, GameClient cli, Node2D corpo, Node atores, int eu, Hud hud, Chat chat)
	{
		Nota("---- C16. o C duplo, a tecla de forma e a forma trocada no meio da cena: pelo servidor e no relogio de verdade ----");
		if (Jandirus.Server.GameServer.Instance is not { } srv || mundo.VisualLocalDeTeste is not { } boneco || srv.FormaDeTeste(eu) is not { } est)
		{
			Checa("C16. (premissa) o servidor, o estado de forma e o boneco do robo estao neste processo", false);
			return;
		}
		FormaDef ssj1 = Catalogo.Def(Catalogo.IdSsj1)!, ssj2 = Catalogo.Def("ssj2")!;
		ushort b = Catalogo.Rede(Catalogo.IdBase);
		Cinematica curta1 = Cinematicas.NoDegrau(ssj1, DegrauDeCena.Curta)!, curta2 = Cinematicas.NoDegrau(ssj2, DegrauDeCena.Curta)!;
		bool? gradesDeAntes = est.GradesLigados;
		var ditas = new List<string>();
		Action<Jandirus.Net.Protocol.Fala, string, string> ouvir = (_, _, texto) => ditas.Add(texto);
		cli.Falou += ouvir;

		string NoServidor() => srv.FormaDoCorpoDeTeste(eu);
		int Faisca() => corpo.GetNodeOrNull<RaiosDaForma>("Raios")?.IntensidadeDeTeste ?? 0;
		List<Transformacao> Vivas() => atores.GetChildren().OfType<Transformacao>()
			.Where(t => IsInstanceValid(t) && !t.IsQueuedForDeletion() && t.Rodando && t.AlvoDaCena == corpo).ToList();
		// o fim de uma cena e lido na SAIDA dela da arvore: depois disso o node nao vale mais
		Func<Transformacao.FimDaCena> FimDe(Transformacao? cena)
		{
			Transformacao.FimDaCena fim = Transformacao.FimDaCena.Rodando;
			if (cena != null) cena.TreeExiting += () => fim = cena.FimDeTeste;
			return () => fim;
		}
		// O C DUPLO PELA ACAO DA TECLA: dois toques dentro de um segundo (o segundo manda o `C2S.Transformar(true)`)
		async Tarefa CDuploPelaTecla()
		{
			StringName acao = Teclas.NomeNoMotor("transformar");
			for (int toque = 0; toque < 2; toque++)
			{
				Input.ActionPress(acao);
				await Quadros(3);
				Input.ActionRelease(acao);
				await Quadros(4);
			}
		}

		try
		{
			// ---- o palco: o poder e o tanque (a sonda do pedido 266), os grades fora do caminho do C
			cli.SendVerbo("admin_bp", $"{eu}|850000000");
			cli.SendVerbo("admin_por", $"{eu}|baseKi|15000");
			await Segundos(1.2);
			cli.SendVerbo("admin_curar", $"{eu}");
			est.GradesLigados = false;

			// O PENTEADO E A FAISCA DE CADA FORMA, MEDIDOS NO VESTIR SEM CENA (o nome nao se adivinha: o SSJ2 usa o penteado do Grade 2)
			mundo.AoMudarForma(eu, b, b, DegrauDeCena.Nenhuma);
			await Quadros(2);
			string cabBase = boneco.CabeloDeTeste;
			mundo.AoMudarForma(eu, b, ssj1.IdRede, DegrauDeCena.Nenhuma);
			await Quadros(2);
			string cabSsj1 = boneco.CabeloDeTeste;
			int faiscaSsj1 = Faisca();
			mundo.AoMudarForma(eu, ssj1.IdRede, ssj2.IdRede, DegrauDeCena.Nenhuma);
			await Quadros(2);
			string cabSsj2 = boneco.CabeloDeTeste;
			int faiscaSsj2 = Faisca();
			mundo.AoMudarForma(eu, ssj2.IdRede, b, DegrauDeCena.Nenhuma);
			await Quadros(2);
			Checa("C16. (montagem) no vestir sem cena os tres penteados sao diferentes e so o Super Saiyajin 2 tem faisca: e por eles que as "
				  + "reguas dizem que forma o boneco veste",
				  cabBase.Length > 0 && cabSsj1 != cabBase && cabSsj2 != cabBase && cabSsj2 != cabSsj1 && faiscaSsj1 == 0 && faiscaSsj2 > 0
				  && boneco.CabeloDeTeste == cabBase && Faisca() == 0,
				  $"base '{cabBase}', SSJ1 '{cabSsj1}' (faisca {faiscaSsj1}), SSJ2 '{cabSsj2}' (faisca {faiscaSsj2})");
			string Veste() => boneco.CabeloDeTeste == cabBase ? "base" : boneco.CabeloDeTeste == cabSsj1 ? "ssj1" : boneco.CabeloDeTeste == cabSsj2 ? "ssj2" : "?";

			// A BASE NAS DUAS PONTAS E NENHUMA CENA NO BONECO, com as duas formas ja do personagem (despertas e vistas) e esta maestria em
			// cada uma: abaixo de 50% a forma entra com a cena curta, com 50% ou mais entra sem cena. O `admin_forma` nao tem portao.
			async System.Threading.Tasks.Task<bool> NaBase(double m1, double m2)
			{
				if (NoServidor() != Catalogo.IdBase) cli.SendVerbo("admin_forma", Catalogo.IdBase);
				bool limpo = await Ate(() => NoServidor() == Catalogo.IdBase && !srv.EmCenaDeTeste(eu) && Vivas().Count == 0, 45);
				// (no jogo de antes a cena que sobrava vestia a forma dela no fim: o boneco volta a base de qualquer jeito)
				mundo.AoMudarForma(eu, b, b, DegrauDeCena.Nenhuma);
				est.Liberar(ssj1.Id);
				est.Liberar(ssj2.Id);
				est.EstreiaVista.Add(ssj1.IdRede);
				est.EstreiaVista.Add(ssj2.IdRede);
				est.Maestria.Por(ssj1.Id, m1);
				est.Maestria.Por(ssj2.Id, m2);
				cli.SendVerbo("admin_curar", $"{eu}");
				await Segundos(0.4);
				ditas.Clear();
				_cena = null;
				return limpo && Veste() == "base" && Faisca() == 0;
			}
			// UMA TROCA DE FORMA PELO SERVIDOR, e a cena que nasceu dela no boneco (nulo: entrou sem cena)
			async System.Threading.Tasks.Task<Transformacao?> Abrir(Action gesto, FormaDef forma, bool comCena)
			{
				List<Transformacao> antes = Vivas();
				gesto();
				await Ate(() => NoServidor() == forma.Id && (!comCena || Vivas().Any(t => !antes.Contains(t))), 4);
				Transformacao? nova = Vivas().FirstOrDefault(t => !antes.Contains(t));
				if (nova != null) _cena = nova;
				return nova;
			}
			int presosAntes = Transformacao.PresosDeTeste, donosAntes = boneco.DonosDaPoseDeTeste;

			// ======================================================== C16a. o C duplo no meio da cena curta
			bool limpo = await NaBase(10, 10);
			bool pelaTecla = false;
			for (int vez = 0; vez < 3 && !pelaTecla; vez++)
			{
				await CDuploPelaTecla();
				pelaTecla = await Ate(() => NoServidor() == ssj1.Id, 0.6);
			}
			if (!pelaTecla) cli.SendTransformar(true);
			await Ate(() => NoServidor() == ssj1.Id && Vivas().Count == 1, 4);
			Transformacao? aCurta = Vivas().FirstOrDefault();
			_cena = aCurta;
			Checa("C16. (montagem) da base, o C duplo PELA TECLA (dois toques) abre pelo servidor a cena CURTA do Super Saiyajin: uma cena no "
				  + "boneco, sem cutscene, e o corpo em cena no servidor",
				  limpo && pelaTecla && aCurta is { CutsceneDeTeste: false } && Math.Abs(aCurta.CenaDeTeste.SegundosPreso - curta1.SegundosPreso) < 0.01
				  && Vivas().Count == 1 && NoServidor() == ssj1.Id && srv.EmCenaDeTeste(eu),
				  $"palco limpo {limpo}; pela tecla {pelaTecla}; servidor '{NoServidor()}' (em cena {srv.EmCenaDeTeste(eu)}), {Vivas().Count} cena(s), "
				  + $"prende {aCurta?.CenaDeTeste.SegundosPreso:0.##} s (a curta prende {curta1.SegundosPreso:0.##} s)");
			await AteOSegundo(2.0);
			await CDuploPelaTecla();
			cli.SendTransformar(true);
			await Segundos(1.5);
			List<Transformacao> vivas = Vivas();
			await Foto("c-duplo-no-meio-da-cena");
			Checa("C16a. **NO MEIO DA CENA DE TRANSFORMACAO O C DUPLO NAO FAZ NADA** (o dono: 'Ignorar, como o X'): apertado aos 2 s da cena curta "
				  + "do Super Saiyajin (os dois toques na tecla, e o pacote do toque duplo), um segundo e meio depois o servidor continua no Super "
				  + "Saiyajin e em cena, e o boneco tem UMA cena so -- a mesma",
				  NoServidor() == ssj1.Id && srv.EmCenaDeTeste(eu) && vivas.Count == 1 && ReferenceEquals(vivas[0], aCurta),
				  $"servidor '{NoServidor()}' (em cena {srv.EmCenaDeTeste(eu)}), {vivas.Count} cena(s) no boneco, a mesma "
				  + $"{vivas.Count > 0 && ReferenceEquals(vivas[0], aCurta)}");
			// (2026-11-29, o pedido 268) O GESTO IGNORADO AVISA, UMA VEZ POR CENA -- o dono: "Mostrar a frase". Pelo fio: o que o chat de
			// quem joga recebeu desde a montagem -- os dois C duplos ignorados de cima (o da tecla e o do pacote) e, quando a montagem
			// precisou repetir o toque, o que caiu ja dentro da cena: dois gestos ignorados ou mais, e UMA linha
			int avisos = ditas.Count(d => d.StartsWith("a transforma", StringComparison.Ordinal) && d.EndsWith("o terminou.", StringComparison.Ordinal));
			// (2026-11-30, o pedido 269) ...e na cena CURTA a frase fica so no chat, que esta na tela. GUARDA DE ESTRUTURA: a cena sem
			// cutscene nem se inscreve no chat, e a porta dela responde vazio -- o que se cobra e que a porta continue respondendo assim
			Checa("C16a2. (o pedido 268) **E QUEM APERTOU LE POR QUE, UMA VEZ**: os C duplos ignorados nesta cena (os dois de cima, no minimo) "
				  + "deixam no chat UMA linha -- 'a transformacao ainda nao terminou.' -- e a cena curta, com o chat na tela, nao tem letra "
				  + "nenhuma (guarda: a cena sem cutscene nao ouve o chat)",
				  avisos == 1 && !Aviso(aCurta).NaTela && !Fora(chat),
				  $"{avisos} aviso(s) no chat; escrita na cena {Aviso(aCurta).NaTela}, chat fora {Fora(chat)} | {string.Join(" | ", ditas.TakeLast(4))}");

			// ======================================================== C16b. solto o corpo o C duplo volta a valer, e a cena que ja ia virar nao e cortada
			limpo = await NaBase(10, 10);
			aCurta = await Abrir(() => cli.SendTransformar(true), ssj1, comCena: true);
			Func<Transformacao.FimDaCena> fimDaCurta = FimDe(aCurta);
			bool soltou = await Ate(() => !srv.EmCenaDeTeste(eu), curta1.SegundosPreso + 10);
			ulong soltoEm = Time.GetTicksMsec();
			string antesDoC = NoServidor();
			double faltava = aCurta != null && IsInstanceValid(aCurta) ? aCurta.FaltaPraVirada : -1;
			cli.SendTransformar(true);
			ulong cEm = Time.GetTicksMsec();
			bool subiu = await Ate(() => NoServidor() == ssj2.Id, 1.0);
			Checa("C16b. (guarda) **SOLTO O CORPO, O C DUPLO VOLTA A VALER**: o mesmo pacote, mandado quando o servidor solta o corpo, sobe pro "
				  + "Super Saiyajin 2 em menos de um segundo -- e e a prova de que o pacote do C duplo chega la",
				  limpo && soltou && antesDoC == ssj1.Id && subiu && cEm - soltoEm < 800,
				  $"palco limpo {limpo}; solto {soltou}; antes do C o servidor em '{antesDoC}'; o C saiu {cEm - soltoEm} ms depois de o servidor soltar o "
				  + $"corpo (faltavam {faltava:0.00} s pra virada na tela); depois em '{NoServidor()}'");
			await Ate(() => aCurta == null || !IsInstanceValid(aCurta) || aCurta.FaltaPraVirada <= 0, 3);
			await Quadros(3);
			string vesteDepoisDaVirada = Veste();
			bool acabaram = await Ate(() => Vivas().Count == 0 && !srv.EmCenaDeTeste(eu), curta1.Segundos + curta2.Segundos + 10);
			await Segundos(0.5);
			await Foto("c-duplo-depois-da-cena-no-fim");
			Checa("C16c. (guarda) **A CENA QUE JA IA VIRAR NAO E CORTADA**: o Super Saiyajin 2 pedido no instante em que o servidor solta o corpo "
				  + "chega um instante antes da virada na tela, e a cena do Super Saiyajin vira assim mesmo (o boneco veste o Super Saiyajin, de "
				  + "onde a cena nova parte) e acaba sozinha",
				  subiu && vesteDepoisDaVirada == "ssj1" && acabaram && fimDaCurta() == Transformacao.FimDaCena.Sozinha,
				  $"depois da virada o boneco veste '{vesteDepoisDaVirada}'; a cena do Super Saiyajin acabou '{fimDaCurta()}'");
			Checa("C16d. ...e NO FIM AS DUAS PONTAS CONTAM A MESMA HISTORIA: o servidor no Super Saiyajin 2, e o boneco com o cabelo e as faiscas dele",
				  acabaram && NoServidor() == ssj2.Id && Veste() == "ssj2" && Faisca() > 0 && Transformacao.PresosDeTeste == presosAntes
				  && !Transformacao.InterfaceForaDaTela,
				  $"acabaram {acabaram}; servidor '{NoServidor()}', o boneco veste '{Veste()}', faisca {Faisca()}, {Transformacao.PresosDeTeste} tranca(s) "
				  + $"(eram {presosAntes})");

			// ======================================================== C16e. a tecla de forma no meio da cena curta (a que entraria sem cena)
			limpo = await NaBase(10, 60);
			aCurta = await Abrir(() => cli.SendTransformar(true), ssj1, comCena: true);
			await AteOSegundo(1.5);
			cli.SendVerbo("forma", ssj2.Id);
			await Segundos(1.5);
			vivas = Vivas();
			Checa("C16e. **NO MEIO DA CENA DE TRANSFORMACAO A TECLA DE FORMA NAO FAZ NADA**: a tecla do Super Saiyajin 2 (que com 60% de maestria "
				  + "entraria sem cena), mandada a 1,5 s da cena curta do Super Saiyajin, nao muda a forma nem solta a tranca -- um segundo e meio "
				  + "depois o servidor continua no Super Saiyajin e em cena, e o boneco na mesma cena",
				  limpo && NoServidor() == ssj1.Id && srv.EmCenaDeTeste(eu) && vivas.Count == 1 && ReferenceEquals(vivas[0], aCurta),
				  $"palco limpo {limpo}; servidor '{NoServidor()}' (em cena {srv.EmCenaDeTeste(eu)}), {vivas.Count} cena(s) no boneco");

			// ======================================================== C16f. a tecla de uma forma de BAIXO, na cena curta do Super Saiyajin 2
			limpo = await NaBase(60, 10);
			await Abrir(() => cli.SendTransformar(true), ssj1, comCena: false);
			bool noSsj1SemCena = NoServidor() == ssj1.Id && !srv.EmCenaDeTeste(eu) && Vivas().Count == 0;
			Transformacao? aDoSsj2 = await Abrir(() => cli.SendVerbo("forma", ssj2.Id), ssj2, comCena: true);
			await AteOSegundo(2.0);
			ditas.Clear();
			cli.SendVerbo("forma", ssj1.Id);
			await Segundos(1.5);
			vivas = Vivas();
			Checa("C16f. **A TECLA DE UMA FORMA DE BAIXO TAMBEM**: na cena curta do Super Saiyajin 2, a tecla do Super Saiyajin (que desceria a "
				  + "forma sem passar pela tecla X) nao faz nada -- um segundo e meio depois o servidor continua no Super Saiyajin 2 e em cena",
				  limpo && noSsj1SemCena && aDoSsj2 != null && NoServidor() == ssj2.Id && srv.EmCenaDeTeste(eu) && vivas.Count == 1
				  && ReferenceEquals(vivas[0], aDoSsj2),
				  $"palco limpo {limpo}; o Super Saiyajin entrou sem cena {noSsj1SemCena}; servidor '{NoServidor()}' (em cena {srv.EmCenaDeTeste(eu)}), "
				  + $"{vivas.Count} cena(s) | {string.Join(" | ", ditas.TakeLast(2))}");

			// ======================================================== C16g. o X no instante em que o servidor solta o corpo: a cena nao veste a forma que caiu
			limpo = await NaBase(60, 10);
			await Abrir(() => cli.SendTransformar(true), ssj1, comCena: false);
			aDoSsj2 = await Abrir(() => cli.SendVerbo("forma", ssj2.Id), ssj2, comCena: true);
			Func<Transformacao.FimDaCena> fimDoSsj2 = FimDe(aDoSsj2);
			soltou = await Ate(() => !srv.EmCenaDeTeste(eu), curta2.SegundosPreso + 10);
			faltava = aDoSsj2 != null && IsInstanceValid(aDoSsj2) ? aDoSsj2.FaltaPraVirada : -1;
			cli.SendTransformar(false);
			bool desceu = await Ate(() => NoServidor() == ssj1.Id, 1.0);
			await Segundos(2.0);   // (o raio da cauda da cena curta do Super Saiyajin 2 cai 0,8 s depois da virada: no jogo de antes religava a faisca)
			await Foto("x-na-soltura-do-ssj2");
			Checa("C16g. **A CENA NAO DEIXA NO BONECO A FORMA QUE O SERVIDOR JA TROCOU**: o X mandado no instante em que o servidor solta o corpo, "
				  + "na cena curta do Super Saiyajin 2, desce pro Super Saiyajin -- e a cena acaba ali: dois segundos depois o boneco veste o Super "
				  + "Saiyajin, sem faisca, sem cena e com o corpo solto",
				  limpo && soltou && desceu && NoServidor() == ssj1.Id && Veste() == "ssj1" && Faisca() == 0 && Vivas().Count == 0
				  && fimDoSsj2() == Transformacao.FimDaCena.FormaMudou && Transformacao.PresosDeTeste == presosAntes,
				  $"palco limpo {limpo}; solto {soltou} (faltavam {faltava:0.00} s pra virada na tela); desceu {desceu}: servidor '{NoServidor()}', o "
				  + $"boneco veste '{Veste()}', faisca {Faisca()}, {Vivas().Count} cena(s) (a do Super Saiyajin 2 acabou '{fimDoSsj2()}'), "
				  + $"{Transformacao.PresosDeTeste} tranca(s) (eram {presosAntes})");

			// ---- o X DEPOIS da virada, antes do raio da cauda (o roteiro curto do Super Saiyajin 2 vira aos 6 s e solta o raio aos 6,8 s)
			limpo = await NaBase(60, 10);
			await Abrir(() => cli.SendTransformar(true), ssj1, comCena: false);
			aDoSsj2 = await Abrir(() => cli.SendVerbo("forma", ssj2.Id), ssj2, comCena: true);
			fimDoSsj2 = FimDe(aDoSsj2);
			await AteOSegundo(curta2.SegundosAteAVirada + 0.3);
			bool jaTinhaVirado = aDoSsj2 != null && IsInstanceValid(aDoSsj2) && aDoSsj2.Rodando && aDoSsj2.FaltaPraVirada <= 0 && Veste() == "ssj2";
			cli.SendTransformar(false);
			desceu = await Ate(() => NoServidor() == ssj1.Id, 1.0);
			await Segundos(1.5);
			Checa("C16g2. **NEM O RAIO DA CAUDA**: o X mandado 0,3 s depois da virada da cena curta do Super Saiyajin 2 (o boneco ja vestia a "
				  + "forma, e a cena ainda soltaria o raio da cauda) desce pro Super Saiyajin -- e a cena acaba ali: um segundo e meio depois o "
				  + "boneco veste o Super Saiyajin, SEM FAISCA, sem cena",
				  limpo && jaTinhaVirado && desceu && NoServidor() == ssj1.Id && Veste() == "ssj1" && Faisca() == 0 && Vivas().Count == 0
				  && fimDoSsj2() == Transformacao.FimDaCena.FormaMudou,
				  $"palco limpo {limpo}; ja tinha virado {jaTinhaVirado}; desceu {desceu}: servidor '{NoServidor()}', o boneco veste '{Veste()}', faisca "
				  + $"{Faisca()}, {Vivas().Count} cena(s) (a do Super Saiyajin 2 acabou '{fimDoSsj2()}')");

			// ======================================================== C16h. a forma que cai no meio da ESTREIA (o admin): a cena acaba, e a tela e o corpo voltam
			limpo = await NaBase(10, 10);
			srv.EstreiaDeNovoNoTrailer(eu, Catalogo.IdSsj1);
			Transformacao? aEstreia = await Abrir(() => cli.SendVerbo("admin_forma", Catalogo.IdSsj1), ssj1, comCena: true);
			Func<Transformacao.FimDaCena> fimDaEstreia = FimDe(aEstreia);
			bool comCutscene = aEstreia is { CutsceneDeTeste: true } && Transformacao.InterfaceForaDaTela && Transformacao.PresosDeTeste == presosAntes + 1;
			await AteOSegundo(4.0);
			cli.SendVerbo("admin_forma", Catalogo.IdBase);
			bool caiu = await Ate(() => NoServidor() == Catalogo.IdBase, 1.5);
			await Segundos(1.0);
			await Foto("forma-que-cai-no-meio-da-estreia");
			Checa("C16h. **A FORMA QUE CAI NO MEIO DA ESTREIA ENCERRA A CENA**: devolvida a base pelo servidor aos 4 s da cutscene do Super "
				  + "Saiyajin, um segundo depois nao ha cena no boneco, a interface esta de volta na tela, o corpo solto e o cabelo e o da base",
				  limpo && comCutscene && caiu && Vivas().Count == 0 && fimDaEstreia() == Transformacao.FimDaCena.FormaMudou
				  && !Transformacao.InterfaceForaDaTela && !Fora(hud) && !Fora(chat) && Transformacao.PresosDeTeste == presosAntes && Veste() == "base",
				  $"palco limpo {limpo}; a estreia com cutscene {comCutscene}; caiu {caiu}: {Vivas().Count} cena(s) (a estreia acabou '{fimDaEstreia()}'), "
				  + $"interface fora {Transformacao.InterfaceForaDaTela}, {Transformacao.PresosDeTeste} tranca(s) (eram {presosAntes}), o boneco veste "
				  + $"'{Veste()}'");

			// ======================================================== C16i. a forma trocada por outra COM cena: so a cena nova fica, e a pose e dela
			limpo = await NaBase(10, 10);
			aCurta = await Abrir(() => cli.SendVerbo("admin_forma", Catalogo.IdSsj1), ssj1, comCena: true);
			fimDaCurta = FimDe(aCurta);
			await AteOSegundo(2.0);
			aDoSsj2 = await Abrir(() => cli.SendVerbo("admin_forma", ssj2.Id), ssj2, comCena: true);
			await Quadros(4);
			vivas = Vivas();
			int donosComANova = boneco.DonosDaPoseDeTeste, presosComANova = Transformacao.PresosDeTeste;
			bool poseTravada = boneco.PoseTravadaDeTeste;
			Checa("C16i. **A CENA QUE VIRARIA DEPOIS ACABA QUANDO A FORMA E TROCADA POR OUTRA COM CENA**: o Super Saiyajin 2 posto pelo servidor aos "
				  + "2 s da cena curta do Super Saiyajin (que ainda levaria 8 s pra virar, contra os 6 s da nova) deixa UMA cena no boneco -- a do "
				  + "Super Saiyajin 2",
				  limpo && aDoSsj2 != null && vivas.Count == 1 && ReferenceEquals(vivas[0], aDoSsj2) && fimDaCurta() == Transformacao.FimDaCena.FormaMudou
				  && presosComANova == presosAntes + 1,
				  $"palco limpo {limpo}; {vivas.Count} cena(s) no boneco; a do Super Saiyajin acabou '{fimDaCurta()}'; {presosComANova} tranca(s) (eram "
				  + $"{presosAntes})");
			Checa("C16j. ...e A TRAVA DA POSE FICA COM A CENA NOVA: a cena que acabou so devolve a trava que ela mesma pegou -- quatro quadros "
				  + "depois (ela ja saiu da arvore) a pose continua travada, com um dono",
				  poseTravada && donosComANova == donosAntes + 1,
				  $"pose travada {poseTravada}, {donosComANova} dono(s) da pose (eram {donosAntes})");
			acabaram = await Ate(() => Vivas().Count == 0 && !srv.EmCenaDeTeste(eu), curta2.Segundos + 10);
			await Segundos(0.5);
			Checa("C16k. ...e NO FIM o servidor esta no Super Saiyajin 2 e o boneco com o cabelo e as faiscas dele, o corpo e a pose soltos",
				  acabaram && NoServidor() == ssj2.Id && Veste() == "ssj2" && Faisca() > 0 && Transformacao.PresosDeTeste == presosAntes
				  && boneco.DonosDaPoseDeTeste == donosAntes,
				  $"acabaram {acabaram}; servidor '{NoServidor()}', o boneco veste '{Veste()}', faisca {Faisca()}, {Transformacao.PresosDeTeste} tranca(s) "
				  + $"(eram {presosAntes}), {boneco.DonosDaPoseDeTeste} dono(s) da pose (eram {donosAntes})");

			// ======================================================== C16l. a forma trocada por outra SEM cena, com o cabelo da cena piscando
			limpo = await NaBase(10, 60);
			aCurta = await Abrir(() => cli.SendVerbo("admin_forma", Catalogo.IdSsj1), ssj1, comCena: true);
			await AteOSegundo(3.0);
			await Abrir(() => cli.SendVerbo("admin_forma", ssj2.Id), ssj2, comCena: false);
			await Segundos(0.6);
			string vesteLogo = Veste();
			await Segundos(1.0);
			await Foto("forma-sem-cena-no-meio-da-cena");
			Checa("C16l. **A SAIDA DA CENA VEM ANTES DE A FORMA NOVA SER VESTIDA**: o Super Saiyajin 2 posto pelo servidor sem cena (60% de "
				  + "maestria) aos 3 s da cena curta do Super Saiyajin, que PISCA o cabelo -- o boneco veste o Super Saiyajin 2 na hora e continua "
				  + "com ele, com as faiscas, sem cena (devolvido depois, o cabelo da piscada passaria por cima do da forma nova)",
				  limpo && NoServidor() == ssj2.Id && vesteLogo == "ssj2" && Veste() == "ssj2" && Faisca() > 0 && Vivas().Count == 0
				  && Transformacao.PresosDeTeste == presosAntes,
				  $"palco limpo {limpo}; servidor '{NoServidor()}'; o boneco veste '{vesteLogo}' 0,6 s depois e '{Veste()}' 1,6 s depois, faisca {Faisca()}, "
				  + $"{Vivas().Count} cena(s), {Transformacao.PresosDeTeste} tranca(s) (eram {presosAntes})");

			// ======================================================== C16m. as guardas, montadas a mao (o relogio da cena na mao, sem servidor)
			limpo = await NaBase(10, 10);
			// a cena que viraria ANTES da nova fica; a que viraria DEPOIS acaba -- a mesma troca (o Super Saiyajin 2, com a cena curta dele)
			Transformacao cedo = Transformacao.Rodar(atores, corpo, ssj1, curta1, souEu: false);
			Bombear(cedo, curta1.SegundosAteAVirada - curta2.SegundosAteAVirada + 1.0);
			double faltaDaCedo = cedo.FaltaPraVirada;
			mundo.AoMudarForma(eu, ssj1.IdRede, ssj2.IdRede, DegrauDeCena.Curta);
			bool aCedoFica = cedo.Rodando && Vivas().Count == 2;
			foreach (Transformacao t in Vivas()) Descartar(t);
			mundo.AoMudarForma(eu, ssj2.IdRede, b, DegrauDeCena.Nenhuma);
			Transformacao tarde = Transformacao.Rodar(atores, corpo, ssj1, curta1, souEu: false);
			Bombear(tarde, curta1.SegundosAteAVirada - curta2.SegundosAteAVirada - 1.0);
			double faltaDaTarde = tarde.FaltaPraVirada;
			mundo.AoMudarForma(eu, ssj1.IdRede, ssj2.IdRede, DegrauDeCena.Curta);
			bool aTardeAcaba = !tarde.Rodando && tarde.FimDeTeste == Transformacao.FimDaCena.FormaMudou && Vivas().Count == 1;
			foreach (Transformacao t in Vivas()) Descartar(t);
			Descartar(tarde);
			mundo.AoMudarForma(eu, ssj2.IdRede, b, DegrauDeCena.Nenhuma);
			Checa("C16m. (guarda) **SO ACABA A CENA QUE VIRARIA DEPOIS DE A FORMA NOVA ESTAR VESTIDA**: com a cena curta do Super Saiyajin 2 "
				  + "chegando (ela veste a forma dela em 6 s), a cena do Super Saiyajin a que faltam 5 s pra virar FICA -- duas cenas no boneco, "
				  + "a velha veste primeiro e a nova por cima -- e aquela a que faltam 7 s ACABA",
				  limpo && Math.Abs(faltaDaCedo - (curta2.SegundosAteAVirada - 1.0)) < 0.06 && aCedoFica
				  && Math.Abs(faltaDaTarde - (curta2.SegundosAteAVirada + 1.0)) < 0.06 && aTardeAcaba,
				  $"palco limpo {limpo}; a nova veste em {curta2.SegundosAteAVirada:0.##} s; faltando {faltaDaCedo:0.##} s a velha fica {aCedoFica}; "
				  + $"faltando {faltaDaTarde:0.##} s ela acaba {aTardeAcaba}");

			// A TRAVA DA POSE NA CENA QUE FICA: a velha, ja virada e na cauda, acaba SOZINHA com a nova correndo -- e nao leva a trava dela
			// (a cena devolvia a pose duas vezes -- no prazo e na saida --, e a segunda descontava o dono da outra)
			Transformacao naCauda = Transformacao.Rodar(atores, corpo, ssj1, curta1, souEu: false);
			Bombear(naCauda, curta1.SegundosAteAVirada + 0.5);
			mundo.AoMudarForma(eu, ssj1.IdRede, ssj2.IdRede, DegrauDeCena.Curta);
			int donosComAsDuas = boneco.DonosDaPoseDeTeste, cenasComAsDuas = Vivas().Count;
			Bombear(naCauda, curta1.Segundos + 1.0);
			await Quadros(3);
			bool aDaCaudaSaiu = !IsInstanceValid(naCauda);
			int donosSoComANova = boneco.DonosDaPoseDeTeste;
			bool travadaSoComANova = boneco.PoseTravadaDeTeste;
			foreach (Transformacao t in Vivas()) Descartar(t);
			mundo.AoMudarForma(eu, ssj2.IdRede, b, DegrauDeCena.Nenhuma);
			Checa("C16n. (guarda) **A CENA QUE ACABA SOZINHA NAO LEVA A TRAVA DA POSE DA QUE FICA**: a cena do Super Saiyajin ja virada (na cauda, "
				  + "a pose ja devolvida no prazo) fica quando a do Super Saiyajin 2 chega, e ao sair da arvore a pose continua travada, com um "
				  + "dono -- a cena nova",
				  cenasComAsDuas == 2 && donosComAsDuas == donosAntes + 1 && aDaCaudaSaiu && donosSoComANova == donosAntes + 1 && travadaSoComANova,
				  $"{cenasComAsDuas} cena(s) e {donosComAsDuas} dono(s) da pose com as duas (eram {donosAntes}); a da cauda saiu {aDaCaudaSaiu}: "
				  + $"{donosSoComANova} dono(s), pose travada {travadaSoComANova}");

			// a cena da MESMA forma nao acaba (o pacote de estado: quem domina a forma, quem entra na zona)
			Transformacao mesma = Transformacao.Rodar(atores, corpo, ssj1, curta1, souEu: false);
			Bombear(mesma, 1.0);
			mundo.AoMudarForma(eu, ssj1.IdRede, ssj1.IdRede, DegrauDeCena.Nenhuma);
			bool aMesmaFica = mesma.Rodando;
			Descartar(mesma);
			mundo.AoMudarForma(eu, ssj1.IdRede, b, DegrauDeCena.Nenhuma);
			// a cena do OOZARU nao e degrau da escada: a forma da escada trocada nao a encerra
			Transformacao fera = Transformacao.Rodar(atores, corpo, Catalogo.Def("oozaru")!, Cinematicas.Oozaru, souEu: false);
			Bombear(fera, 0.5);
			mundo.AoMudarForma(eu, b, ssj1.IdRede, DegrauDeCena.Nenhuma);
			bool aFeraFica = fera.Rodando;
			Descartar(fera);
			mundo.AoMudarForma(eu, ssj1.IdRede, b, DegrauDeCena.Nenhuma);
			// a cena SEM forma (a furia) nao acaba, e a pergunta nao estoura nela
			Transformacao furia = Transformacao.Rodar(atores, corpo, forma: null, Cinematicas.Furia, souEu: false);
			Bombear(furia, 0.5);
			string estouro = "";
			try { mundo.AoMudarForma(eu, b, ssj1.IdRede, DegrauDeCena.Nenhuma); }
			catch (Exception e) { estouro = e.GetType().Name; }
			bool aFuriaFica = estouro.Length == 0 && furia.Rodando;
			Descartar(furia);
			mundo.AoMudarForma(eu, ssj1.IdRede, b, DegrauDeCena.Nenhuma);
			// a cena de OUTRO corpo nao acaba quando a MINHA forma muda
			var vizinho = new Node2D { Name = "OutroCorpoDaC16", Position = corpo.Position + new Vector2(3 * T, 0) };
			atores.AddChild(vizinho);
			Transformacao noVizinho = Transformacao.Rodar(atores, vizinho, ssj1, curta1, souEu: false);
			Bombear(noVizinho, 1.0);
			mundo.AoMudarForma(eu, b, ssj2.IdRede, DegrauDeCena.Nenhuma);
			bool aDoVizinhoFica = noVizinho.Rodando;
			Descartar(noVizinho);
			vizinho.Free();
			mundo.AoMudarForma(eu, ssj2.IdRede, b, DegrauDeCena.Nenhuma);
			// a cena que JA ACABOU (o fim marcado, a saida da arvore so no fim do quadro) nao muda de fim com a troca que chega no mesmo quadro
			Transformacao acabada = Transformacao.Rodar(atores, corpo, ssj1, curta1, souEu: false);
			Bombear(acabada, curta1.Segundos + 1.0);
			Transformacao.FimDaCena fimAntesDaTroca = acabada.FimDeTeste;
			mundo.AoMudarForma(eu, ssj1.IdRede, b, DegrauDeCena.Nenhuma);
			Transformacao.FimDaCena fimDepoisDaTroca = IsInstanceValid(acabada) ? acabada.FimDeTeste : Transformacao.FimDaCena.Rodando;
			await Quadros(3);
			Checa("C16s. (guarda) A CENA QUE JA ACABOU NAO MUDA DE FIM: a troca de forma que chega no quadro em que ela acabou sozinha nao a "
				  + "encerra de novo",
				  fimAntesDaTroca == Transformacao.FimDaCena.Sozinha && fimDepoisDaTroca == Transformacao.FimDaCena.Sozinha,
				  $"acabou '{fimAntesDaTroca}'; depois da troca '{fimDepoisDaTroca}'");
			Checa("C16t. (guarda) A CENA DE OUTRO CORPO NAO ACABA: a troca da MINHA forma nao encerra a cena que corre no corpo ao lado",
				  aDoVizinhoFica, $"a cena do outro corpo continua {aDoVizinhoFica}");
			Checa("C16o. (guarda) A CENA DA MESMA FORMA NAO ACABA: o pacote de estado (a mesma forma de novo) deixa a cena correndo",
				  aMesmaFica, $"a cena da mesma forma continua {aMesmaFica}");
			Checa("C16p. (guarda) A CENA DO OOZARU NAO ACABA com a troca de forma da escada: ele nao e degrau dela",
				  aFeraFica, $"a cena do Oozaru continua {aFeraFica}");
			Checa("C16q. (guarda) A CENA SEM FORMA (a da furia) NAO ACABA com a troca de forma, e a pergunta nao estoura nela",
				  aFuriaFica, $"a cena da furia continua {aFuriaFica}" + (estouro.Length > 0 ? $"; estourou: {estouro}" : ""));
			Checa("C16r. depois de tudo o boneco esta como comecou: a base, sem faisca, sem cena, o corpo e a pose soltos",
				  Veste() == "base" && Faisca() == 0 && Vivas().Count == 0 && Transformacao.PresosDeTeste == presosAntes
				  && boneco.DonosDaPoseDeTeste == donosAntes && !Transformacao.InterfaceForaDaTela,
				  $"o boneco veste '{Veste()}', faisca {Faisca()}, {Vivas().Count} cena(s), {Transformacao.PresosDeTeste} tranca(s) (eram {presosAntes}), "
				  + $"{boneco.DonosDaPoseDeTeste} dono(s) da pose (eram {donosAntes})");
		}
		finally
		{
			// A SAIDA DEVOLVE O CORPO como o achou, venha o roteiro como vier: as cenas saem, o servidor volta a base e o cliente veste a base
			cli.Falou -= ouvir;
			est.GradesLigados = gradesDeAntes;
			foreach (Transformacao t in Vivas()) Descartar(t);
			_cena = null;
			if (NoServidor() != Catalogo.IdBase) cli.SendVerbo("admin_forma", Catalogo.IdBase);
			mundo.AoMudarForma(eu, b, b, DegrauDeCena.Nenhuma);
		}
		await Ate(() => NoServidor() == Catalogo.IdBase && !srv.EmCenaDeTeste(eu), 6);
		await Segundos(0.5);
	}
	// =====================================================================
	// C17. A FRASE DO GESTO IGNORADO NA CENA: EM INGLES, E NO PRELUDIO DO SSJ2
	// =====================================================================
	/// <summary>
	/// (2026-11-30, o pedido 269) O dono, perguntado o que fazer com a frase do gesto ignorado na cutscene de estreia, onde o chat esta fora
	/// da tela: *"Mostrar na cena"*. A familia C15 mede a frase na faixa de baixo em portugues; aqui, PELO SERVIDOR E NO RELOGIO DE VERDADE
	/// como la: (a) com o jogo em ingles a faixa mostra a frase inglesa -- a cena reconhece a frase como ela CHEGA nesta tela, ja
	/// traduzida; (b) na estreia do Super Saiyajin 2 o preludio apaga toda camada de tela, e a frase que chega nele espera o preludio
	/// acabar pra contar o tempo dela. CADA PASSO CORTA A CENA DELE no fim (a estreia inteira nao e o assunto) e devolve a base.
	/// </summary>
	private async Tarefa AFraseNaCenaEmInglesENoPreludio(World mundo, GameClient cli, int eu)
	{
		Nota("---- C17. a frase do gesto ignorado na cena: em ingles, e no preludio do SSJ2 ----");
		if (Jandirus.Server.GameServer.Instance is not { } srv)
		{
			Checa("C17. (premissa) o servidor esta neste processo", false);
			return;
		}
		FormaDef ssj1 = Catalogo.Def(Catalogo.IdSsj1)!, ssj2 = Catalogo.Def("ssj2")!;
		ushort b = Catalogo.Rede(Catalogo.IdBase);
		string linguaDeAntes = Idioma.Atual;
		// a forma do passo em curso: a saida de emergencia despe o boneco dela, como o corte de cada passo faz
		FormaDef? emCurso = null;
		var ditas = new List<string>();
		Action<Jandirus.Net.Protocol.Fala, string, string> ouvir = (_, _, texto) => ditas.Add(texto);
		cli.Falou += ouvir;

		// UMA ESTREIA PELO SERVIDOR (o `admin_forma`, com a estreia da forma por acontecer), e a cena dela no boneco -- com cutscene
		async System.Threading.Tasks.Task<Transformacao?> Estrear(FormaDef forma)
		{
			emCurso = forma;
			srv.EstreiaDeNovoNoTrailer(eu, forma.Id);
			await Segundos(0.3);
			cli.SendVerbo("admin_forma", forma.Id);
			await Ate(() => cli.Atributos.FormaAtual == forma.IdRede && mundo.CenaEmCursoDeTeste(eu) is { Rodando: true, CutsceneDeTeste: true }, 12);
			_cena = mundo.CenaEmCursoDeTeste(eu);
			return _cena;
		}
		// O CORTE: a cena sai, o servidor volta a base (o `admin_forma` nao tem portao) e o cliente veste a base
		async Tarefa Cortar(FormaDef forma)
		{
			Descartar(_cena);
			_cena = null;
			FundoDaEstreia.Ativo?.Fechar();
			if (srv.FormaDoCorpoDeTeste(eu) != Catalogo.IdBase) cli.SendVerbo("admin_forma", Catalogo.IdBase);
			mundo.AoMudarForma(eu, forma.IdRede, b, DegrauDeCena.Nenhuma);
			emCurso = null;
			await Ate(() => srv.FormaDoCorpoDeTeste(eu) == Catalogo.IdBase && !srv.EmCenaDeTeste(eu) && mundo.CenaEmCursoDeTeste(eu) == null
							&& !Transformacao.InterfaceForaDaTela, 8);
			await Segundos(0.5);
		}

		try
		{
			// ---- C17a. em ingles: a linha chega traduzida, e e a traduzida que a cena reconhece e escreve
			Idioma.Aplicar(Idioma.Ingles);
			await Quadros(3);
			string inglesa = Idioma.Tradutor.Traduzir(Cutscene.AvisoDoGestoIgnorado);
			Transformacao? emIngles = await Estrear(ssj1);
			await AteOSegundo(2.0);
			ditas.Clear();
			cli.SendTransformar(false);
			await Segundos(1.0);
			var aviso = Aviso(emIngles);
			await Foto("a-frase-em-ingles-na-faixa");
			int linhasInglesas = ditas.Count(d => d == inglesa);
			Checa("C17a. (o pedido 269) **EM INGLES A FAIXA MOSTRA A FRASE INGLESA**: com o jogo em ingles, o X ignorado aos 2 s da estreia do Super "
				  + "Saiyajin deixa no chat a linha ja traduzida (uma), e a cutscene a escreve inteira na faixa de baixo -- a cena reconhece a "
				  + "frase como ela chega nesta tela, e a letra fica FORA da traducao automatica do Godot (guarda de estrutura: a porta le o "
				  + "modo da letra; hoje a frase inglesa passaria pela traducao sem mudar)",
				  emIngles != null && inglesa.Length > 0 && inglesa != Cutscene.AvisoDoGestoIgnorado && linhasInglesas == 1
				  && aviso.NaTela && aviso.Texto == inglesa && aviso.Opacidade == 1f && aviso.JaTraduzida,
				  $"a inglesa e '{inglesa}'; {linhasInglesas} linha(s) dela no chat; na faixa {aviso.NaTela}: '{aviso.Texto}' (opacidade "
				  + $"{aviso.Opacidade:0.00}), fora da traducao automatica {aviso.JaTraduzida}");
			Idioma.Aplicar(linguaDeAntes);
			await Cortar(ssj1);

			// ---- C17b. no preludio do SSJ2: o fundo dele apaga toda camada de tela por 4 s, e o tempo da frase so conta com a tela acesa.
			// Com o relogio andando no escuro, a frase do 1 s teria acabado aos 5 s: a regua le aos 6 s (2 s depois de o preludio fechar)
			Transformacao? doSsj2 = await Estrear(ssj2);
			await AteOSegundo(1.0);
			ditas.Clear();
			cli.SendTransformar(false);
			bool chegou = await Ate(() => ditas.Contains(Cutscene.AvisoDoGestoIgnorado), 2);
			await Quadros(3);
			var noPreludio = Aviso(doSsj2);
			// (a camada das faixas APAGADA pelo fundo do preludio: a faixa de altura zero nao prova isso, a camada sim)
			bool comOFundo = FundoDaEstreia.Ativo != null && doSsj2 != null && IsInstanceValid(doSsj2)
							 && doSsj2.GetNodeOrNull<CanvasLayer>("FaixasDeCinema") is { Visible: false };
			bool fechou = await Ate(() => FundoDaEstreia.Ativo == null, Cinematicas.SegundosDoPreludio + 3);
			await Segundos(2.0);
			var depois = Aviso(doSsj2);
			double aosQuantos = doSsj2 != null && IsInstanceValid(doSsj2) ? doSsj2.TempoDeTeste : -1;
			await Foto("a-frase-depois-do-preludio-do-ssj2");
			Checa("C17b. (o pedido 269) **A FRASE QUE CHEGA NO PRELUDIO DO SSJ2 ESPERA O PRELUDIO**: o X ignorado ao 1 s da estreia do Super "
				  + "Saiyajin 2 chega com o fundo do preludio aberto (toda camada de tela apagada: a frase nao esta a vista); dois segundos "
				  + "depois de o preludio fechar ela esta inteira na faixa de baixo -- o tempo dela so conta com a tela acesa",
				  chegou && comOFundo && !noPreludio.NaTela && fechou && depois.NaTela && depois.Opacidade == 1f
				  && depois.Texto == Cutscene.AvisoDoGestoIgnorado,
				  $"chegou {chegou} com o fundo aberto {comOFundo}, a vista no preludio {noPreludio.NaTela}; o preludio fechou {fechou}; 2 s depois: na "
				  + $"tela {depois.NaTela}, opacidade {depois.Opacidade:0.00} (aos {aosQuantos:0.0} s da cena)");
			await Cortar(ssj2);
		}
		finally
		{
			// A SAIDA DEVOLVE O CORPO E A LINGUA como os achou, venha o roteiro como vier
			cli.Falou -= ouvir;
			Idioma.Aplicar(linguaDeAntes);
			Descartar(_cena);
			_cena = null;
			FundoDaEstreia.Ativo?.Fechar();
			if (srv.FormaDoCorpoDeTeste(eu) != Catalogo.IdBase) cli.SendVerbo("admin_forma", Catalogo.IdBase);
			mundo.AoMudarForma(eu, emCurso?.IdRede ?? b, b, DegrauDeCena.Nenhuma);
		}
		await Ate(() => srv.FormaDoCorpoDeTeste(eu) == Catalogo.IdBase && !srv.EmCenaDeTeste(eu) && mundo.CenaEmCursoDeTeste(eu) == null
						&& !Transformacao.InterfaceForaDaTela, 8);
		await Segundos(0.5);
	}
	// =====================================================================
	// C0. O CORE
	// =====================================================================
	private void OCore()
	{
		Nota("---- C0. o Core: o roteiro, o relogio da esfera, os planos de camera ----");
		const Efeito Esfera = Efeito.EsferaInvertida;
		string[] pedidas =
		[
			"wrathful", "c_type", "legendary", "primal_c_type", "primal_legendary", "primal_legendary2", "primal_legendary3", "primal_legendary4",
			"primal_legendary4_full_power", "primal_legendary4_limit_breaker",
		];
		FormaDef[] lendarias = [.. Catalogo.Todas.Where(d => d.Linha is LinhaDeForma.Legendary or LinhaDeForma.LegendaryPrimal)];
		Checa("C0. (premissa) as linhas Legendary e Legendary Primal do catalogo sao as dez formas da resposta do dono",
			  lendarias.Length == pedidas.Length && pedidas.All(id => lendarias.Any(d => d.Id == id)), string.Join(", ", lendarias.Select(d => d.Id)));

		// ---- so as dez estreias
		int comAEsfera = 0, foraDoLugar = 0;
		string exemplo = "";
		foreach (FormaDef d in Catalogo.Todas)
			foreach (DegrauDeCena g in new[] { DegrauDeCena.Curta, DegrauDeCena.Estreia })
			{
				if (Cinematicas.NoDegrau(d, g) is not { } c) continue;
				bool tem = c.Beats.Any(x => x.Faz.HasFlag(Esfera));
				bool devia = g == DegrauDeCena.Estreia && lendarias.Contains(d);
				if (tem && devia) comAEsfera++;
				if (tem != devia) { foraDoLugar++; if (exemplo.Length == 0) exemplo = $"{d.Id}/{g}: {(tem ? "tem" : "nao tem")}"; }
			}
		bool asOutras = !Cinematicas.Fusao.Beats.Any(x => x.Faz.HasFlag(Esfera)) && !Cinematicas.Furia.Beats.Any(x => x.Faz.HasFlag(Esfera))
						&& !Cinematicas.FrostDescontrole.Beats.Any(x => x.Faz.HasFlag(Esfera))
						&& lendarias.All(d => Cinematicas.Para(d) is { } dm && !dm.Beats.Any(x => x.Faz.HasFlag(Esfera)));
		Checa("C0a. **A ESFERA E SO DA PRIMEIRA VEZ, E SO DAS DEZ LENDARIAS**: a bandeira `EsferaInvertida` esta na ESTREIA de cada uma das dez, e em "
			  + "mais nenhuma cena de forma -- nem na encurtada delas, nem na cena do DM de onde a encurtada sai, nem na fusao, na furia ou no descontrole",
			  comAEsfera == 10 && foraDoLugar == 0 && asOutras, $"{comAEsfera} estreias com ela, {foraDoLugar} fora do lugar {exemplo}; as outras limpas {asOutras}");

		// ---- cada estreia e a cena do DM com a bandeira no primeiro anel
		int tortas = 0;
		string torta = "";
		foreach (FormaDef d in lendarias)
		{
			Cinematica e = Cinematicas.NoDegrau(d, DegrauDeCena.Estreia)!, dm = Cinematicas.Para(d)!;
			int anel = Array.FindIndex(dm.Beats, x => x.Faz.HasFlag(Efeito.AnelDeChoque) && x.Em < dm.SegundosAteAVirada);
			bool certa = !ReferenceEquals(e, dm) && ReferenceEquals(e, Cinematicas.NoDegrau(d, DegrauDeCena.Estreia)) && e.Forma == dm.Forma && e.Musica == dm.Musica
						 && e.SegundosPreso == dm.SegundosPreso && e.Segundos == dm.Segundos && e.SegundosAteAVirada == dm.SegundosAteAVirada
						 && e.Beats.Length == dm.Beats.Length && anel >= 0
						 && Enumerable.Range(0, dm.Beats.Length).All(i => e.Beats[i].Em == dm.Beats[i].Em && e.Beats[i].Fala == dm.Beats[i].Fala
																		 && e.Beats[i].Narra == dm.Beats[i].Narra && e.Beats[i].Som == dm.Beats[i].Som
																		 && e.Beats[i].Faz == (i == anel ? dm.Beats[i].Faz | Esfera : dm.Beats[i].Faz));
			if (!certa) { tortas++; if (torta.Length == 0) torta = d.Id; }
		}
		Checa("C0b. **CADA ESTREIA LENDARIA E A CENA DO DM, SEM TIRAR NEM POR BEAT**: o mesmo relogio, o mesmo corpo preso, a mesma musica, a "
			  + "mesma virada e os mesmos beats -- e a bandeira a mais num so, o PRIMEIRO ANEL DE CHOQUE antes da virada; a mesma instancia em toda pergunta",
			  tortas == 0, $"{tortas} torta(s) {torta}; no Wrathful a esfera nasce aos {Nasce(Cinematicas.NoDegrau(Catalogo.Def("wrathful")!, DegrauDeCena.Estreia)!):0.0} s");
		Cinematicas.EstreiasLendariasDeAntesDeTeste = true;
		try
		{
			Checa("   (defeito injetado: `Cinematicas.EstreiasLendariasDeAntesDeTeste`, o jogo de antes) as dez estreias voltam a ser as cenas do DM, "
				  + "sem a esfera -- as reguas do C0a e do C0b REPROVAM",
				  lendarias.All(d => ReferenceEquals(Cinematicas.NoDegrau(d, DegrauDeCena.Estreia), Cinematicas.Para(d))));
		}
		finally { Cinematicas.EstreiasLendariasDeAntesDeTeste = false; }

		// ---- os ciclos, nas estreias que TEM a esfera: quatro regras, cada uma com a sua linha
		int comCiclos = 0;
		int[] ciclosTortos = new int[4];
		string[] cicloTorto = ["", "", "", ""];
		foreach (FormaDef d in lendarias)
		{
			Cinematica e = Cinematicas.NoDegrau(d, DegrauDeCena.Estreia)!;
			double nasce = Nasce(e), virada = e.SegundosAteAVirada, fim = e.Segundos;
			if (nasce < 0) continue;
			comCiclos++;
			EsferaInvertida.Ciclo[] cs = EsferaInvertida.Ciclos(nasce, virada, fim);
			string lista = $"{d.Id}: {string.Join(" | ", cs.Select(k => $"{k.Comeca:0.00}-{k.Acaba:0.00}"))}";
			bool[] certo =
			[
				cs.Length >= 2 && Math.Abs(cs[0].Comeca - nasce) < 1e-9 && cs.All(k => k.Expande > 0 && k.Pulsa > 0 && k.Volta >= k.Comeca + k.Expande - 1e-9)
				&& Enumerable.Range(1, cs.Length - 1).All(i => cs[i].Comeca >= cs[i - 1].Acaba - 1e-9),
				cs.Any(k => Math.Abs(k.Comeca - virada) < 1e-9),
				cs.Length > 0 && Math.Abs(cs[^1].Acaba - (fim - EsferaInvertida.FolgaDoFim)) < 1e-9,
				cs.Length > 0 && !EsferaInvertida.Em(cs, cs[^1].Acaba).Acesa && !EsferaInvertida.Em(cs, nasce - 0.01).Acesa && cs.All(k => NoMeioDoCiclo(cs, k)),
			];
			for (int r = 0; r < 4; r++)
				if (!certo[r]) { ciclosTortos[r]++; if (cicloTorto[r].Length == 0) cicloTorto[r] = lista; }
		}
		EsferaInvertida.Ciclo[] doWr = EsferaInvertida.Ciclos(6.0, 28.0, 31.0);
		Checa("C0c1. **O RELOGIO DA ESFERA, NAS DEZ**: o primeiro ciclo nasce no beat da bandeira, e os ciclos NAO SE CRUZAM -- a segunda esfera so "
			  + "pulsa depois de a primeira chegar ao raio cheio, e a proxima so nasce depois de as duas sumirem (na cena grande da lenda sao 7)",
			  comCiclos == 10 && ciclosTortos[0] == 0 && doWr.Length == 7, $"{comCiclos} cenas, {ciclosTortos[0]} torta(s) {cicloTorto[0]}; na cena grande {doWr.Length} ciclos");
		Checa("C0c2. **UM CICLO NASCE NA VIRADA** -- a ultima esfera e o estouro da transformacao", ciclosTortos[1] == 0, $"{ciclosTortos[1]} torta(s) {cicloTorto[1]}");
		Checa("C0c3. **E A ULTIMA VOLTA FECHA 0,25 s ANTES DO FIM DA CENA** -- 'ate o fim da cinematica ao qual as cores ficam normais'",
			  ciclosTortos[2] == 0 && Math.Abs(doWr[^1].Acaba - 30.75) < 1e-9, $"{ciclosTortos[2]} torta(s) {cicloTorto[2]}; na cena grande, aos {doWr[^1].Acaba:0.00} s");
		Checa("C0c4. **AS FASES DE CADA CICLO**: crescendo (a frente de fora a caminho, sem a de dentro), cheia e parada, a segunda pulsando por "
			  + "dentro -- e NENHUMA esfera antes do primeiro ciclo nem depois do ultimo", ciclosTortos[3] == 0, $"{ciclosTortos[3]} torta(s) {cicloTorto[3]}");
		// as bordas da conta, que nenhuma cena de hoje pisa: sem virada pela frente, sem espaco pra um ciclo antes dela, sem espaco pras duas
		// esferas, e sem tempo nenhum
		EsferaInvertida.Ciclo[] semVirada = EsferaInvertida.Ciclos(0, -1, 10), semSubida = EsferaInvertida.Ciclos(26.5, 28, 31);
		EsferaInvertida.Ciclo[] espremido = EsferaInvertida.Ciclos(0, -1, 1.25), semTempo = EsferaInvertida.Ciclos(10, 5, 10.1);
		Checa("C0c5. **AS BORDAS DA CONTA**: sem virada, os ciclos enchem a janela e o ultimo fecha no fim dela; sem espaco pra um ciclo antes da "
			  + "virada, uma esfera so, do nascimento ao fim; numa janela menor que as duas esferas, as duas encolhem juntas; e sem tempo, nenhuma",
			  semVirada.Length == 2 && Math.Abs(semVirada[^1].Acaba - 9.75) < 1e-9 && semVirada[1].Comeca >= semVirada[0].Acaba
			  && semSubida.Length == 1 && semSubida[0].Comeca == 26.5 && Math.Abs(semSubida[0].Acaba - 30.75) < 1e-9
			  && espremido.Length == 1 && Math.Abs(espremido[0].Acaba - 1.0) < 1e-9 && Math.Abs(espremido[0].Volta - espremido[0].Expande) < 1e-9
			  && espremido[0].Expande > 0 && espremido[0].Expande < EsferaInvertida.Expande && semTempo.Length == 0,
			  $"sem virada {semVirada.Length} ciclo(s); sem subida {semSubida.Length}; espremido {espremido.Length}; sem tempo {semTempo.Length}");

		// ---- os planos de camera de toda estreia: quatro regras, cada uma com a sua linha
		int cenas = 0;
		int[] tortos = new int[4];
		string[] exemplos = ["", "", "", ""];
		foreach (FormaDef d in Catalogo.Todas)
		{
			if (Cinematicas.DaEstreia(d) is not { } c) continue;
			cenas++;
			string[] porques = OQueHaDeTortoNoPlano(c);
			for (int r = 0; r < 4; r++)
				if (porques[r].Length > 0) { tortos[r]++; if (exemplos[r].Length == 0) exemplos[r] = $"{d.Id}: {porques[r]}"; }
		}
		Cutscene.Plano[] doSsj2 = Cutscene.Planos(Cinematicas.EstreiaDoSsj2);
		Checa("C0d1. **O PLANO DE CAMERA DE TODA ESTREIA DO CATALOGO COMECA COM A CUTSCENE E ACABA NO NORMAL**: o primeiro plano e o segundo zero "
			  + "(no SSJ2, o fim do preludio), e o ultimo e o enquadre NORMAL -- a camera do jogador --, o unico normal da cena",
			  cenas > 40 && tortos[0] == 0 && doSsj2.Length > 0 && doSsj2[0].Em == Cinematicas.SegundosDoPreludio,
			  $"{cenas} estreias, {tortos[0]} torta(s) {exemplos[0]}; o SSJ2 comeca aos {(doSsj2.Length > 0 ? doSsj2[0].Em : -1):0.0} s");
		Checa("C0d2. **CADA CORTE MUDA O ENQUADRE**: nenhum plano repete o enquadre do plano de antes", tortos[1] == 0, $"{tortos[1]} torta(s) {exemplos[1]}");
		// o VAO COMPRIDO entre dois beats (o maior das estreias de hoje tem 7,0 s, e cabe num plano: um roteiro de bancada, com 20 s sem beat)
		var comVao = new Cinematica { Forma = "", Beats = [new Beat(0.0, Efeito.Tremor), new Beat(20.0, Efeito.Tremor), new Beat(30.0, Efeito.Assumir)] };
		string doVao = OQueHaDeTortoNoPlano(comVao)[2];
		Checa("C0d3. **NEM ESTROBO, NEM PLANO PARADO**: nenhum plano dura menos de 0,8 s nem mais de 7,1 s, e nenhum deslize passa de 4 s -- nas "
			  + "estreias do catalogo e num roteiro de bancada com 20 s sem beat, onde a camera corta sozinha no meio do vao",
			  tortos[2] == 0 && doVao.Length == 0 && Cutscene.Planos(comVao).Length == 8,
			  $"{tortos[2]} torta(s) {exemplos[2]}; no vao de 20 s: {Cutscene.Planos(comVao).Length} planos {doVao}");
		Checa("C0d4. **FECHA NO ROSTO E ABRE NA VIRADA**: a cena comprida abre PERTO (o surto, no ROSTO) e fecha COLADA 1,4 s antes da virada; a "
			  + "VIRADA ABRE; e o normal entra quando as faixas comecam a sair",
			  tortos[3] == 0, $"{tortos[3]} torta(s) {exemplos[3]}");
		// a cena que ACABA LOGO DEPOIS DA VIRADA (nenhuma estreia de hoje e assim: um roteiro de bancada, com a virada a um segundo do fim)
		var cauda = new Cinematica { Forma = "", Beats = [new Beat(0.0, Efeito.Tremor), new Beat(1.5, Efeito.Tremor), new Beat(3.0, Efeito.Assumir)] };
		Cutscene.Plano[] daCauda = Cutscene.Planos(cauda);
		Checa("C0d5. **CENA QUE ACABA LOGO DEPOIS DA VIRADA**: sem tempo pro plano aberto (0,8 s) antes de as faixas sairem, a camera volta ao "
			  + "normal na propria virada -- o rosto, e o normal",
			  cauda.Segundos == 4.0 && daCauda.Length == 2 && daCauda[0].Enquadre == Cutscene.Enquadre.Rosto && daCauda[0].Em == 0
			  && daCauda[1].Enquadre == Cutscene.Enquadre.Normal && daCauda[1].Em == 3.0,
			  string.Join(" | ", daCauda.Select(p => $"{p.Em:0.00} {p.Enquadre}")));

		// o que cada beat pede: os cortes que caem em cima de um beat, em todas as estreias (o primeiro plano, o colado, a virada e o
		// normal tem regra propria e ficam de fora)
		const Efeito DoMundo = Efeito.AnelDeChoque | Efeito.FeixesNoChao | Efeito.DescargaNoCeu | Efeito.AuraGrande | Efeito.ColunaDeLuz
							   | Efeito.SombraNoBranco | Efeito.Galaxia | Efeito.FogoEmVolta | Efeito.LuzDaFusao;
		const Efeito DoCorpo = Efeito.PiscaCabelo | Efeito.VesteDegrau | Efeito.Passagem | Efeito.SilhuetaDoCorpo | Efeito.BanhoDeCor;
		int doMundo = 0, doCorpo = 0, pedidoErrado = 0;
		string exemploDoPedido = "";
		foreach (FormaDef d in Catalogo.Todas)
		{
			if (Cinematicas.DaEstreia(d) is not { } c) continue;
			Cutscene.Plano[] ps = Cutscene.Planos(c);
			for (int i = 1; i < ps.Length; i++)
			{
				if (ps[i].Enquadre is Cutscene.Enquadre.Colado or Cutscene.Enquadre.Normal || ps[i].Em >= c.SegundosAteAVirada) continue;
				Beat? beat = c.Beats.Select(x => (Beat?)x).FirstOrDefault(x => Math.Abs(x!.Value.Em - ps[i].Em) < 1e-9);
				if (beat is not { } bt) continue;   // corte de vao comprido, sem beat
				Cutscene.Enquadre antes = ps[i - 1].Enquadre, pedido;
				if ((bt.Faz & DoMundo) != 0) { pedido = Cutscene.Enquadre.Aberto; doMundo++; }
				else if ((bt.Faz & DoCorpo) != 0) { pedido = Cutscene.Enquadre.Rosto; doCorpo++; }
				else continue;
				Cutscene.Enquadre esperado = pedido != antes ? pedido : antes == Cutscene.Enquadre.Perto ? Cutscene.Enquadre.Rosto : Cutscene.Enquadre.Perto;
				if (ps[i].Enquadre != esperado) { pedidoErrado++; if (exemploDoPedido.Length == 0) exemploDoPedido = $"{d.Id} aos {ps[i].Em:0.00} s: {ps[i].Enquadre}"; }
			}
		}
		Checa("C0d6. **O BEAT DIZ O ENQUADRE**: o corte que cai num beat do MUNDO (o anel de choque, os feixes, o raio, a chama) ABRE a camera, e o "
			  + "que cai num beat do CORPO (o cabelo, o degrau, o banho de cor) fecha no ROSTO -- salvo quando repetiria o plano de antes",
			  doMundo > 20 && pedidoErrado == 0, $"{doMundo} corte(s) em beat do mundo, {doCorpo} em beat do corpo, {pedidoErrado} errado(s) {exemploDoPedido}");

		// ---- a tabela de zoom
		bool tabela = true;
		for (int cheio = 2; cheio <= 6; cheio++)
			tabela &= Cutscene.Zoom(Cutscene.Enquadre.Normal, cheio, 2) == cheio && Cutscene.Zoom(Cutscene.Enquadre.Perto, cheio, 2) == cheio + 1
					  && Cutscene.Zoom(Cutscene.Enquadre.Rosto, cheio, 2) == cheio + 2 && Cutscene.Zoom(Cutscene.Enquadre.Colado, cheio, 2) == Math.Min(cheio + 3, Cutscene.TetoDoZoom)
					  && Cutscene.Zoom(Cutscene.Enquadre.Aberto, cheio, 2) == Math.Max(2, cheio - 1);
		Checa("C0e. **CORTES EM DEGRAUS INTEIROS** (o dono: 'Cortes secos, em degraus'): do zoom 2 ao 6 do jogador, perto e +1, rosto +2, colado +3 "
			  + "(ate o teto de 8x) e aberto -1 SEM PASSAR DO PISO de 2x do menu", tabela,
			  $"no zoom 2: aberto {Cutscene.Zoom(Cutscene.Enquadre.Aberto, 2, 2)}x; no 6: colado {Cutscene.Zoom(Cutscene.Enquadre.Colado, 6, 2)}x");

		// ---- quem tem cutscene
		FormaDef ssj1 = Catalogo.Def(Catalogo.IdSsj1)!;
		FormaDef? macaco = Catalogo.Todas.FirstOrDefault(d => d.Linha == LinhaDeForma.Oozaru);
		Checa("C0f. **SO A PRIMEIRA VEZ TEM CUTSCENE**: o degrau `Estreia` de uma forma sim; a encurtada e a instantanea nao; e a linha do Oozaru nao "
			  + "(a cena dela toca igual toda vez, e o degrau dela e sempre `Estreia`)",
			  Cutscene.Vale(ssj1, DegrauDeCena.Estreia) && !Cutscene.Vale(ssj1, DegrauDeCena.Curta) && !Cutscene.Vale(ssj1, DegrauDeCena.Nenhuma)
			  && !Cutscene.Vale(null, DegrauDeCena.Estreia) && macaco != null && !Cutscene.Vale(macaco, DegrauDeCena.Estreia),
			  $"o macaco e `{macaco?.Id}`");

		// ---- as faixas no relogio
		float f0 = Cutscene.Faixas(-0.1, 0, 31), f03 = Cutscene.Faixas(0.3, 0, 31), f10 = Cutscene.Faixas(10, 0, 31), f3055 = Cutscene.Faixas(30.55, 0, 31);
		float f31 = Cutscene.Faixas(31, 0, 31), f40 = Cutscene.Faixas(40, 0, 31), preludio = Cutscene.Faixas(3.9, 4, 22);
		Checa("C0g. **AS FAIXAS NO RELOGIO DA CENA**: entram em 0,6 s (meio caminho aos 0,3 s), ficam inteiras, saem nos ultimos 0,9 s e acabam com "
			  + "a cena (e nao voltam depois dela); antes do fim do preludio do SSJ2 nao ha faixa",
			  f0 == 0f && Math.Abs(f03 - 0.5f) < 0.01f && f10 == 1f && Math.Abs(f3055 - 0.5f) < 0.01f && f31 == 0f && f40 == 0f && preludio == 0f,
			  $"{f0:0.00} {f03:0.00} {f10:0.00} {f3055:0.00} {f31:0.00} {f40:0.00}; no preludio {preludio:0.00}");

		// ---- (2026-11-30, o pedido 269) a frase do gesto ignorado no relogio dela
		float a0 = Cutscene.OpacidadeDoAviso(0), a01 = Cutscene.OpacidadeDoAviso(0.1), a02 = Cutscene.OpacidadeDoAviso(0.2), a2 = Cutscene.OpacidadeDoAviso(2);
		float a37 = Cutscene.OpacidadeDoAviso(3.7), a4 = Cutscene.OpacidadeDoAviso(4), a9 = Cutscene.OpacidadeDoAviso(9);
		Checa("C0h. (o pedido 269) **A FRASE NA CENA, NO RELOGIO DELA**: entra em 0,2 s (meio caminho aos 0,1 s), fica inteira, sai nos ultimos 0,6 s "
			  + "e acaba aos 4 s de tela acesa (e nao volta depois)",
			  a0 == 0f && Math.Abs(a01 - 0.5f) < 0.01f && a02 == 1f && a2 == 1f && Math.Abs(a37 - 0.5f) < 0.01f && a4 == 0f && a9 == 0f,
			  $"{a0:0.00} {a01:0.00} {a02:0.00} {a2:0.00} {a37:0.00} {a4:0.00} {a9:0.00}");
	}

	/// <summary>Toda camada de tela que esta na arvore agora.</summary>
	private IEnumerable<CanvasLayer> Camadas() => GetTree().Root.FindChildren("*", nameof(CanvasLayer), true, false).OfType<CanvasLayer>();

	/// <summary>Quantas camadas de INTERFACE estao NA TELA agora: no lugar e mostrando alguma coisa (a pergunta que a cutscene faz a cada tela).</summary>
	private int InterfaceAVista() => Camadas().Count(c => Transformacao.EhDeInterface(c) && !Fora(c) && Transformacao.MostraAlgo(c));

	/// <summary>Esta camada esta FORA da tela -- deslocada pela cutscene (cem mil px pra baixo)?</summary>
	private static bool Fora(CanvasLayer c) => c.Offset.Y > 50_000f;

	/// <summary>Uma tecla apertada e solta, pelo caminho do teclado (o `Input` do motor).</summary>
	private static void Tecla(Key k)
	{
		Input.ParseInputEvent(new InputEventKey { Keycode = k, PhysicalKeycode = k, Pressed = true });
		Input.ParseInputEvent(new InputEventKey { Keycode = k, PhysicalKeycode = k, Pressed = false });
	}

	/// <summary>O veu de uma tela escureceu este ponto do mundo entre as duas fotos: era claro, e ficou a menos de 55% do que era.</summary>
	private static bool Escureceu(Image antes, Image depois, Vector2 uv) =>
		Lum(Media(antes, uv, 20)) > 0.10f && Lum(Media(depois, uv, 20)) < Lum(Media(antes, uv, 20)) * 0.55f;

	/// <summary>O magenta da tela de bancada (nenhum chao e nenhum efeito do jogo tem essa cor).</summary>
	private static bool EMagenta(Color c) => c.R > 0.8f && c.G < 0.2f && c.B > 0.8f;

	/// <summary>Quem e de interface e quem nao e, em camadas conhecidas: o painel e o chat; o clima, o tempo parado, a camada zero e as da cena.</summary>
	private bool OQueEDeInterface(Hud hud, Chat chat, Transformacao cena)
	{
		var todas = GetTree().Root.FindChildren("*", nameof(CanvasLayer), true, false).OfType<CanvasLayer>().ToList();
		CanvasLayer? doClima = todas.FirstOrDefault(c => c.GetParent() is ClimaNaTela), doTempo = todas.FirstOrDefault(c => c.GetParent() is FiltroDoTempoParado);
		CanvasLayer? daCena = todas.FirstOrDefault(c => c.GetParent() == cena && c.Layer > 0);
		var zero = new CanvasLayer { Name = "FiltroDeBancada", Layer = 0 };
		AddChild(zero);
		bool certo = Transformacao.EhDeInterface(hud) && Transformacao.EhDeInterface(chat) && doClima != null && !Transformacao.EhDeInterface(doClima)
					 && doTempo != null && !Transformacao.EhDeInterface(doTempo) && daCena != null && !Transformacao.EhDeInterface(daCena)
					 && !Transformacao.EhDeInterface(zero);
		if (!certo)
			Nota($"  (interface: painel {Transformacao.EhDeInterface(hud)}, chat {Transformacao.EhDeInterface(chat)}, clima {(doClima == null ? "sem camada" : Transformacao.EhDeInterface(doClima))}, "
				 + $"tempo parado {(doTempo == null ? "sem camada" : Transformacao.EhDeInterface(doTempo))}, da cena {(daCena == null ? "sem camada" : Transformacao.EhDeInterface(daCena))}, "
				 + $"zero {Transformacao.EhDeInterface(zero)})");
		zero.Free();
		return certo;
	}

	/// <summary>O segundo do beat que arma a esfera, ou -1.</summary>
	private static double Nasce(Cinematica c)
	{
		foreach (Beat x in c.Beats) if (x.Faz.HasFlag(Efeito.EsferaInvertida)) return x.Em;
		return -1;
	}

	/// <summary>As tres fases de um ciclo, pelas frentes: crescendo, cheia e parada, e a segunda pulsando por dentro.</summary>
	private static bool NoMeioDoCiclo(EsferaInvertida.Ciclo[] cs, EsferaInvertida.Ciclo k)
	{
		EsferaInvertida.Frentes cresce = EsferaInvertida.Em(cs, k.Comeca + k.Expande * 0.5);
		EsferaInvertida.Frentes pulsa = EsferaInvertida.Em(cs, k.Volta + k.Pulsa * 0.5);
		bool fases = cresce.DeFora > 0f && cresce.DeFora < 1f && cresce.DeDentro == 0f && pulsa.DeFora == 1f && pulsa.DeDentro > 0f && pulsa.DeDentro < 1f;
		if (k.Volta - (k.Comeca + k.Expande) < 0.05) return fases;   // o ciclo espremido nao tem parada
		EsferaInvertida.Frentes parada = EsferaInvertida.Em(cs, (k.Comeca + k.Expande + k.Volta) / 2);
		return fases && parada.DeFora == 1f && parada.DeDentro == 0f;
	}

	/// <summary>
	/// O que ha de torto no plano de camera desta cena, uma resposta por regra (vazio = certa): [0] comeca com a cutscene e acaba no normal;
	/// [1] cada corte muda o enquadre; [2] as duracoes; [3] abre perto, fecha colado, a virada abre.
	/// </summary>
	private static string[] OQueHaDeTortoNoPlano(Cinematica c)
	{
		string[] torto = ["", "", "", ""];
		Cutscene.Plano[] ps = Cutscene.Planos(c);
		double comeca = c.PreludioNaFrente, fim = c.Segundos, virada = c.SegundosAteAVirada;
		double volta = fim - Cutscene.FaixasSaem;
		if (ps.Length < 2) { torto[0] = $"{ps.Length} plano(s)"; return torto; }
		if (ps[0].Em != comeca) torto[0] = $"comeca aos {ps[0].Em}";
		else if (ps[^1].Enquadre != Cutscene.Enquadre.Normal) torto[0] = "o ultimo nao e o normal";
		for (int i = 0; i < ps.Length; i++)
		{
			double dura = (i + 1 < ps.Length ? ps[i + 1].Em : fim) - ps[i].Em;
			if (i + 1 < ps.Length && ps[i].Enquadre == Cutscene.Enquadre.Normal && torto[0].Length == 0) torto[0] = $"normal no meio, aos {ps[i].Em:0.00} s";
			if (i > 0 && ps[i].Enquadre == ps[i - 1].Enquadre && torto[1].Length == 0) torto[1] = $"o corte dos {ps[i].Em:0.00} s nao muda o enquadre";
			if (torto[2].Length > 0) continue;
			if (dura < Cutscene.MinimoDoEstouro - 1e-9 || dura > Cutscene.PlanoMaximo + Cutscene.PlanoMinimo + 1e-9)
				torto[2] = $"o plano dos {ps[i].Em:0.00} s dura {dura:0.00} s";
			else if (ps[i].Desliza < 0 || ps[i].Desliza > Cutscene.DeslizeMaximo + 1e-9) torto[2] = $"deslize de {ps[i].Desliza:0.00} s";
		}
		bool comprida = virada - comeca >= Cutscene.CenaComprida;
		if (ps[0].Enquadre != (comprida ? Cutscene.Enquadre.Perto : Cutscene.Enquadre.Rosto)) torto[3] = $"abre em {ps[0].Enquadre}";
		else if (volta - virada >= Cutscene.MinimoDoEstouro)
		{
			int v = Array.FindIndex(ps, p => Math.Abs(p.Em - virada) < 1e-9);
			if (v < 1 || ps[v].Enquadre != Cutscene.Enquadre.Aberto) torto[3] = "a virada nao abre";
			else if (comprida && (ps[v - 1].Enquadre != Cutscene.Enquadre.Colado || Math.Abs(ps[v - 1].Em - (virada - Cutscene.TensaoAntesDaVirada)) > 1e-9))
				torto[3] = "nao fecha colado antes da virada";
			else if (Math.Abs(ps[^1].Em - volta) > 1e-9) torto[3] = $"o normal entra aos {ps[^1].Em:0.00} s, e as faixas saem aos {volta:0.00}";
		}
		return torto;
	}

	// =====================================================================
	// OS AUXILIARES
	// =====================================================================
	/// <summary>A cena viva no palco dos atores (a ultima que nasceu).</summary>
	private static Transformacao? CenaViva(Node atores) => atores.GetChildren().OfType<Transformacao>().LastOrDefault(t => t.Rodando);

	/// <summary>Uma transformacao do MEU corpo pelo caminho do pacote, partindo da base: devolve a cena que nasceu, com o relogio na mao.</summary>
	private static Transformacao? MudarNoMeuCorpo(World mundo, Node atores, int eu, FormaDef d, DegrauDeCena degrau)
	{
		ushort b = Catalogo.Rede(Catalogo.IdBase);
		mundo.AoMudarForma(eu, b, b, DegrauDeCena.Nenhuma);
		mundo.AoMudarForma(eu, b, d.IdRede, degrau);
		Transformacao? t = CenaViva(atores);
		t?.SetProcess(false);
		return t;
	}

	/// <summary>Mata a cena em curso e devolve o meu corpo a base (a cena interrompida entrega a forma que estava pendurada).</summary>
	private void DescartarEVoltarPraBase(World mundo, int eu, FormaDef d)
	{
		Descartar(_cena);
		_cena = null;
		mundo.AoMudarForma(eu, d.IdRede, Catalogo.Rede(Catalogo.IdBase), DegrauDeCena.Nenhuma);
	}

	/// <summary>O RELOGIO DA CENA NA MAO: para o `_Process` dela e a leva ate este segundo em passos de 50 ms -- o mundo continua no relogio dele.</summary>
	private static void Bombear(Transformacao? cena, double ate)
	{
		if (cena == null || !IsInstanceValid(cena)) return;
		cena.SetProcess(false);
		while (IsInstanceValid(cena) && cena.Rodando && cena.TempoDeTeste < ate - 1e-6)
			cena._Process(Math.Min(0.05, ate - cena.TempoDeTeste));
	}

	/// <summary>Quantas camadas de faixa ou de esfera ha na arvore agora (as de cena ja liberada nao contam).</summary>
	private int CamadasDaCutsceneNaArvore() =>
		GetTree().Root.FindChildren("*", nameof(CanvasLayer), true, false)
			.Count(n => n.Name.ToString() is "FaixasDeCinema" or "EsferaInvertida" && !n.IsQueuedForDeletion() && n.GetParent() is { } p && !p.IsQueuedForDeletion());

	/// <summary>Espera a cena em curso chegar a este segundo (ou acabar).</summary>
	private async Tarefa AteOSegundo(double s) =>
		await Ate(() => _cena == null || !IsInstanceValid(_cena) || !_cena.Rodando || _cena.TempoDeTeste >= s, s + 8);

	/// <summary>Onde na foto (em fracao da tela) fica o ponto a <paramref name="d"/> px do mundo do meio deste corpo.</summary>
	private Vector2 Tela(Node2D corpo, Vector2 d)
	{
		Vector2 naTela = corpo.GetGlobalTransformWithCanvas() * d;
		Vector2 visivel = GetViewport().GetVisibleRect().Size;
		return new Vector2(naTela.X / visivel.X, naTela.Y / visivel.Y);
	}

	/// <summary>A media de um quadradinho da foto (9x9 por padrao): o chao tem textura.</summary>
	private static Color Media(Image img, Vector2 uv, int r = 4)
	{
		int cx = (int)(uv.X * img.GetWidth()), cy = (int)(uv.Y * img.GetHeight());
		return Media(img, new Rect2I(cx - r, cy - r, 2 * r + 1, 2 * r + 1));
	}

	private static Color Media(Image img, Rect2I r)
	{
		float sr = 0, sg = 0, sb = 0;
		int n = 0;
		for (int y = r.Position.Y; y < r.End.Y; y++)
			for (int x = r.Position.X; x < r.End.X; x++)
			{
				if (x < 0 || y < 0 || x >= img.GetWidth() || y >= img.GetHeight()) continue;
				Color c = img.GetPixel(x, y);
				sr += c.R; sg += c.G; sb += c.B; n++;
			}
		return n == 0 ? Colors.Black : new Color(sr / n, sg / n, sb / n);
	}

	/// <summary>
	/// A cor da barra de Ki do HUD (o trecho da regua do tempo parado), em pixels desta foto, NO LUGAR DELA COM O PAINEL NA TELA -- mesmo
	/// quando a cena ja empurrou o painel pra fora (a C1r2 compara aquele lugar antes e depois).
	///
	/// (2026-12-01, o pedido 277) Era a ponta esquerda do no da barra (x+4, 6 px acima do pe, 36 x 4), que era o trilho cheio de azul. A
	/// barra virou cinco gomos amarelos com um halo que PULSA por fora a 100%: o trecho agora e o MIOLO do primeiro gomo
	/// (`MioloDoGomoNaTelaDeTeste(0)`), uma cor so (`Tema.KiDeLutaFundo`) com o Ki acima de um quinto, que o halo nao alcanca. A porta e em
	/// pixel da tela COM a camada do HUD (a `Offset` que a cena desloca); tirar a `Offset` devolve o lugar do painel na tela.
	/// </summary>
	private Rect2I TrechoDaBarraDeKi(Hud hud, Image img)
	{
		Rect2 r = hud.BarraDeKi.MioloDoGomoNaTelaDeTeste(0);
		r.Position -= hud.Offset;
		Vector2 visivel = GetViewport().GetVisibleRect().Size;
		float kx = img.GetWidth() / visivel.X, ky = img.GetHeight() / visivel.Y;
		return new Rect2I((int)(r.Position.X * kx), (int)(r.Position.Y * ky), Math.Max(1, (int)(r.Size.X * kx)), Math.Max(1, (int)(r.Size.Y * ky)));
	}

	/// <summary>
	/// (2026-12-01, o pedido 277) Um trecho CHEIO da barra de NUTRICAO do HUD (de 10% a 30% do comprimento, as duas linhas do meio), em
	/// pixels desta foto, NO LUGAR DELA COM O PAINEL NA TELA -- como o <see cref="TrechoDaBarraDeKi"/>, sem a `Offset` da camada. E a barra
	/// do painel de luta que fica ABAIXO da faixa preta de cima da cena: e nela que a C1r2 ve se o painel saiu.
	/// </summary>
	private Rect2I TrechoDaBarraDeNutricao(Hud hud, Image img)
	{
		Rect2 t = hud.BarraDeNutricao.TrilhoNaTelaDeTeste;
		var r = new Rect2(t.Position.X + t.Size.X * 0.1f, t.Position.Y + t.Size.Y / 2 - 1, t.Size.X * 0.2f, 2);
		r.Position -= hud.Offset;
		Vector2 visivel = GetViewport().GetVisibleRect().Size;
		float kx = img.GetWidth() / visivel.X, ky = img.GetHeight() / visivel.Y;
		return new Rect2I((int)(r.Position.X * kx), (int)(r.Position.Y * ky), Math.Max(1, (int)(r.Size.X * kx)), Math.Max(1, (int)(r.Size.Y * ky)));
	}

	/// <summary>A luminancia do pixel mais claro de um trecho da foto (em fracao da tela).</summary>
	private static float MaisClaro(Image img, Rect2 trecho)
	{
		float melhor = 0;
		Varrer(img, trecho, c => melhor = Math.Max(melhor, Lum(c)));
		return melhor;
	}

	/// <summary>Quantos pixels de um trecho da foto (em fracao da tela) passam desta luminancia.</summary>
	private static int Claros(Image img, Rect2 trecho, float limiar)
	{
		int n = 0;
		Varrer(img, trecho, c => { if (Lum(c) > limiar) n++; });
		return n;
	}

	/// <summary>Quantos pixels de um trecho da foto (em fracao da tela) sao desta cor, com 0,12 de folga por canal.</summary>
	private static int DaCor(Image img, Rect2 trecho, Color cor)
	{
		int n = 0;
		Varrer(img, trecho, c => { if (Distancia(c, cor) < 0.12f) n++; });
		return n;
	}

	private static void Varrer(Image img, Rect2 trecho, Action<Color> cada)
	{
		int x0 = (int)(trecho.Position.X * img.GetWidth()), y0 = (int)(trecho.Position.Y * img.GetHeight());
		int x1 = (int)(trecho.End.X * img.GetWidth()), y1 = (int)(trecho.End.Y * img.GetHeight());
		for (int y = Math.Max(0, y0); y < Math.Min(img.GetHeight(), y1); y++)
			for (int x = Math.Max(0, x0); x < Math.Min(img.GetWidth(), x1); x++)
				cada(img.GetPixel(x, y));
	}

	/// <summary>(2026-11-30, o pedido 269) A frase do gesto ignorado nesta cena (`Transformacao.AvisoDeTeste`); a cena que ja saiu nao tem.</summary>
	private static (bool NaTela, string Texto, Rect2 Onde, float Opacidade, bool JaTraduzida) Aviso(Transformacao? t) =>
		t != null && IsInstanceValid(t) ? t.AvisoDeTeste : (false, "", default, 0f, false);

	/// <summary>
	/// (2026-11-30, o pedido 269) A LINHA DA FRASE na foto, em fracao da tela: a tira de 28 px no meio da faixa de baixo (a letra tem 16
	/// px), nos 40% do meio da largura -- a frase, centrada, cabe ali com folga.
	/// </summary>
	private static Rect2 LinhaDaFrase(Vector2 visivel) =>
		new(0.30f, (visivel.Y - Cutscene.AlturaDaFaixa / 2f - 14f) / visivel.Y, 0.40f, 28f / visivel.Y);

	/// <summary>
	/// (2026-11-30, o pedido 269) O minimo de pixels claros que a frase deixa na linha dela (o contorno preto nao conta). Medido na
	/// rodada `ab1`: 1070 na foto de 1280x720, nas duas linguas -- o piso e metade.
	/// </summary>
	private const int LetrasDaFrase = 500;

	/// <summary>(2026-11-30, o pedido 269) O quadro mais longo dos proximos <paramref name="n"/>, em ms: o tempo de cada quadro e lido no seguinte.</summary>
	private async System.Threading.Tasks.Task<double> QuadroMaisLongo(int n)
	{
		double pior = 0;
		for (int i = 0; i < n; i++)
		{
			await Quadros(1);
			pior = Math.Max(pior, GetProcessDeltaTime() * 1000.0);
		}
		return pior;
	}

	/// <summary>
	/// (2026-11-30, o pedido 269) Os pixels claros das duas faixas FORA da linha da frase: a de cima, e a de baixo menos a tira da linha
	/// (por cima, por baixo e dos dois lados dela). As bordas das faixas ficam de fora por 2 px: a conta de fracao pra pixel nao pode
	/// pegar a ultima linha do quadro, que e mundo.
	/// </summary>
	private static int ForaDaLinhaDaFrase(Image img, Vector2 visivel)
	{
		float faixa = (Cutscene.AlturaDaFaixa - 2f) / visivel.Y;
		Rect2 linha = LinhaDaFrase(visivel);
		return Claros(img, new Rect2(0f, 0f, 1f, faixa), 0.5f)
			   + Claros(img, new Rect2(0f, 1f - faixa, 1f, linha.Position.Y - (1f - faixa)), 0.5f)
			   + Claros(img, new Rect2(0f, linha.End.Y, 1f, 1f - linha.End.Y), 0.5f)
			   + Claros(img, new Rect2(0f, linha.Position.Y, linha.Position.X, linha.Size.Y), 0.5f)
			   + Claros(img, new Rect2(linha.End.X, linha.Position.Y, 1f - linha.End.X, linha.Size.Y), 0.5f);
	}
	/// <summary>O canto de baixo da DIREITA: o unico canto da tela sem painel.</summary>
	private static readonly Vector2 CantoLivre = new(0.95f, 0.80f);

	/// <summary>A conta do `EsferaInvertida.gdshader`: 1 - a cor, canal a canal.</summary>
	private static Color Negativo(Color c) => new(1f - c.R, 1f - c.G, 1f - c.B);

	/// <summary>A maior diferenca entre os canais de duas cores.</summary>
	private static float Distancia(Color a, Color b) => Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));

	/// <summary>O deslocamento cai num ponto da grade da tela deste zoom (um pixel de tela = 1/zoom px do mundo)?</summary>
	private static bool NaGrade(Vector2 d, int zoom) =>
		Math.Abs(d.X * zoom - MathF.Round(d.X * zoom)) < 1e-3f && Math.Abs(d.Y * zoom - MathF.Round(d.Y * zoom)) < 1e-3f;

	private static float Lum(Color c) => 0.299f * c.R + 0.587f * c.G + 0.114f * c.B;
	private static string Txt(Color c) => $"({c.R8},{c.G8},{c.B8})";

	private static void Descartar(Transformacao? t)
	{
		if (t != null && IsInstanceValid(t)) t.Free();
	}

	/// <summary>A tela inteira em `user://cutscene-NN-nome.png`, e a imagem pra medir. SO COM JANELA.</summary>
	private async System.Threading.Tasks.Task<Image?> Foto(string nome)
	{
		if (SemJanela) return null;
		await Quadros(1);
		try
		{
			Image? img = GetViewport()?.GetTexture()?.GetImage();
			if (img == null || img.IsEmpty()) return null;
			string caminho = ProjectSettings.GlobalizePath($"user://cutscene-{++_fotos:00}-{nome}.png");
			img.SavePng(caminho);
			Nota($"  foto: {caminho}");
			return img;
		}
		catch (Exception e) { Nota($"  (sem foto de '{nome}': {e.Message})"); return null; }
	}

	private async Tarefa Quadros(int n)
	{
		for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
	}

	private async Tarefa Segundos(double segundos)
	{
		double fim = Time.GetTicksMsec() / 1000.0 + segundos;
		while (Time.GetTicksMsec() / 1000.0 < fim) await Quadros(1);
	}

	private async System.Threading.Tasks.Task<bool> Ate(Func<bool> cond, double segundos)
	{
		double fim = Time.GetTicksMsec() / 1000.0 + segundos;
		while (Time.GetTicksMsec() / 1000.0 < fim)
		{
			if (cond()) return true;
			await Quadros(1);
		}
		return cond();
	}
}
