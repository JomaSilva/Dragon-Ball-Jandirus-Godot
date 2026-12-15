using Godot;
using Jandirus.Core.Verbos;
using Jandirus.Net;

namespace Jandirus.Client;

/// <summary>
/// BANCADA DE ADMIN (`--diagadmin`). Prova, sem janela, que quem hospeda E administrador -- e
/// continua sendo depois de aprender uma skill.
///
/// ============================ POR QUE ESTA BANCADA PRECISA EXISTIR ============================
/// O defeito que ela persegue era invisivel de todas as maneiras que costumam funcionar:
///
///   * O SERVIDOR IMPRIMIA "entra como administrador" -- e era verdade, por doze linhas. O login
///     acendia `Poder.Admin` e logo depois chamava `AplicarPoderes`, que refaz `Poderes` do zero
///     a partir das skills e apagava a marca. Ler o log era ler a metade certa.
///   * NENHUMA DAS DUAS LINHAS ESTAVA ERRADA sozinha. So a ORDEM entre elas estava.
///   * A bancada do menu (`--diagmenu`) percorria as abas FIXAS, e a de admin nao e fixa: e a
///     unica que depende de um bit vindo do servidor. Justamente a que ninguem exercitava.
///
/// Por isso o teste nao pergunta ao servidor se ele acendeu o bit -- pergunta ao CLIENTE se o
/// bit chegou, que e onde a aba nasce. E depois manda aprender uma skill e pergunta de novo,
/// porque aprender e o gatilho que apagava tudo.
/// =============================================================================================
///
/// COMO RODAR (a mesma maquina, que e o que "host" quer dizer):
///     Godot --headless --path . --host --diagadmin --nome Admin --conta admteste
/// </summary>
public partial class RoboDeAdmin : Node
{
	private double _t;
	private int _passo;
	private bool _acabou;

	private readonly List<string> _falhas = [];
	private readonly List<string> _passos = [];

	/// <summary>O bit de admin ANTES de aprender uma skill. Ver o passo da regressao.</summary>
	private bool _tinhaAdminAntes;

	/// <summary>Quantas celulas de cenario estavam quebradas antes de mandar refazer.</summary>
	private int _quebradas;

	/// <summary>Quantas voltas de 0,6 s esperar por um estrago antes de dizer que nao houve.</summary>
	private const int EsperasPorEstrago = 50;
	private int _esperas;
	// (pedido 250) a minha conta, e quantas contas a lista tinha antes de a copia dela entrar na pasta
	private string _minhaConta = "";
	private int _contasSemACopia;
	// (pedido 253) o que o servidor avisou enquanto o robo mexia no clima (a escuta de bancada do `Avisar`)
	private readonly List<string> _ouvidoDoCeu = [];

	/// <summary>O verb que tem passo proprio e por isso fica de fora do disparo em massa.</summary>
	private const string RefazerCenario = "Restore Scenery";

	/// <summary>(2026-11-25, o pedido 254) ...e este tambem: o ceu limpo que ele crava (forca 1, 20 min) ficaria no ceu enquanto os
	/// verbs seguintes do mesmo passo rodam, e o passo deixaria de exercitar o que exercitava. Os passos 54 a 59 o apertam. (Quando
	/// entrou, o ceu limpo ainda segurava o ceu da destruicao do "Destroy This Planet"; desde o pedido 255 a destruicao passa por cima.)</summary>
	private const string LimparOCeu = "Clear Weather";

	/// <summary>(2026-11-26, o pedido 257, as ferramentas de teste) ...e o que liga o MODO DEUS: disparado no passo 4, o corpo do robo ficaria
	/// blindado pro resto da bancada (o nocaute, a destruicao de planeta). Os passos 104 e 105 o apertam e o desligam.</summary>
	private const string ModoDeus = "God Mode";

	// (pedido 257, as ferramentas de teste) o que um passo mede e o seguinte confere
	private int _senzuAntes, _deusAntes, _saiuDoDeusAntes;
	private double _zeniAntes;

	/// <summary>A chave do mundo de mentira que o palco destruiu. Ver os passos da restauracao pela lista.</summary>
	private string _chaveDoMorto = "";

	/// <summary>O nome que a bancada da ao planeta em que esta, e o que o lugar se chamava antes. Ver os passos do batismo.</summary>
	private const string NomeDeBancada = "Mundo da Bancada";
	private string _lugarAntes = "";
	/// <summary>(2026-11-27, o pedido 260) A aba World ja rolou ate o cartao "Nome deste planeta": a rolagem so assenta no quadro seguinte.</summary>
	private bool _rolouAteONome;

	/// <summary>Os dois arquivos de conta que nao abrem, postos pelo palco do servidor. Ver os passos da lista (2026-11-24, o pedido 246).</summary>
	private const string ArquivoDoPalco = Jandirus.Server.GameServer.ContaIlegivelDoPalco, OutroDoPalco = Jandirus.Server.GameServer.OutraIlegivelDoPalco;

	/// <summary>A lingua da tela antes de a bancada fotografar o cartao em ingles. Nula enquanto a bancada nao a trocou: o relatorio so devolve o que ela mexeu.</summary>
	private string? _linguaDeAntes;

	/// <summary>A bancada parou o ceu (o clima entra na assinatura da aba Admin): o relatorio o devolve ao natural.</summary>
	private bool _parouOCeu;

	// (pedido 257) o que o cliente tentou mandar enquanto o robo digitava no chat (o espiao de verbos do `GameClient`)
	private readonly List<(string Cmd, string Arg)> _mandados = [];

	/// <summary>(pedido 257) O espiao ENGOLE o que o cliente manda (os ids da lista de mentira de quem esta online nao sao de ninguem).</summary>
	private bool _engole;

	/// <summary>(pedido 257) O robo tirou o bit de admin do registro de verbs (o chat de quem NAO e admin): o relatorio o devolve.</summary>
	private bool _tireiOAdmin;

	/// <summary>(pedido 257) Quantas vezes cada resposta do servidor ja estava no chat antes de o robo digitar os comandos.</summary>
	private int[] _respostasAntes = [];

	// (pedido 257) o que um passo mede e o seguinte confere: as teclas so chegam no quadro depois do passo que as mandou
	private int _sagasAntes, _desconhecidosAntes, _saidosAntes, _consumidasAntes, _refeitasFechada, _refeitasAberta;
	private bool _sugeria, _adiou, _viaAsSugestoes;

	/// <summary>
	/// (pedido 257) TODAS as linhas que o chat recebeu desde que o robo comecou a contar, sem teto: o historico do chat guarda so as
	/// ultimas 300, e a conta por diferenca ("esta frase apareceu mais uma vez") erraria quando a linha que sai pelo teto e igual a medida.
	/// </summary>
	private readonly List<string> _linhasDoChat = [];
	private long _linhasColhidas = -1;

	/// <summary>O passo que nao existe: cai no relatorio. (Era 99: os passos do pedido 257 passam dele.)</summary>
	private const int Relatorio = 999;

	// =====================================================================
	// (2026-12-11, o pedido 373) O ANUNCIO DO ADMIN NO MEIO DA TELA: os quatro textos, e o que a vigia de cada quadro anotou
	// =====================================================================
	private const string AnuncioUm = "regua do pedido 373 um", AnuncioDois = "regua do pedido 373 dois", AnuncioTres = "regua do pedido 373 tres";
	private const string AnuncioDoTerminal = "regua do pedido 373 terminal";
	/// <summary>Os acesos da tela antes do anuncio que o passo mandou (`AnuncioNaTela.AcesosDeTeste`), e os que a vigia ja viu.</summary>
	private int _acesosAntes, _acesosVistos;
	/// <summary>
	/// O RELOGIO DO ANUNCIO, na conta da tela: o `delta` somado desde o quadro em que ela abriu (ou recomecou). Negativo: nenhuma abertura
	/// vista. E o relogio no ultimo quadro com a tela aberta, e no primeiro com ela fechada (negativo: ainda nao fechou).
	/// </summary>
	private double _relogioDoAnuncio = -1, _abertoNoUltimoQuadro, _fechouAos = -1;
	/// <summary>A posicao do video no quadro anterior, as voltas dele (a posicao que volta pra tras) e se ele parou com a tela aberta.</summary>
	private double _posicaoDoVideo;
	private int _voltasDoVideo;
	private bool _videoParouAberto;
	/// <summary>No quadro em que a tela fechou: o video e o som ainda tocavam?</summary>
	private bool _videoNoFechar, _somNoFechar;
	/// <summary>A frase da tela em cada abertura que a vigia viu, na ordem.</summary>
	private readonly List<string> _anunciosAbertos = [];

	private static GameClient? C => GameClient.Instance;

	private void Conferir(bool ok, string oque)
	{
		_passos.Add((ok ? "  ok   " : "  FALHA") + "  " + oque);
		if (!ok) _falhas.Add(oque);
	}

	/// <summary>
	/// (2026-12-11, o pedido 373) A VIGIA DO ANUNCIO, em TODO quadro e antes da cadencia dos passos: soma o `delta` desde o quadro em que a
	/// tela abriu (ou recomecou), o da abertura incluso -- a fala chega no `PollEvents` do `GameClient` (o primeiro autoload), e a tela,
	/// montada no `Boot` antes deste robo, soma o mesmo `delta` antes da vigia --, e anota a volta do video e o que tocava no quadro em que
	/// a tela fechou. So o relogio do jogo: nada de parede.
	/// </summary>
	private void VigiarOAnuncio(double delta)
	{
		if (AnuncioNaTela.Instancia is not { } telaDoAnuncio) return;
		if (telaDoAnuncio.AcesosDeTeste != _acesosVistos)
		{
			_acesosVistos = telaDoAnuncio.AcesosDeTeste;
			_relogioDoAnuncio = 0;
			_fechouAos = -1;
			_voltasDoVideo = 0;
			_videoParouAberto = false;
			_posicaoDoVideo = telaDoAnuncio.VideoDeTeste.StreamPosition;
			_anunciosAbertos.Add(telaDoAnuncio.TextoDesenhado);
		}
		if (_relogioDoAnuncio < 0 || _fechouAos >= 0) return;
		_relogioDoAnuncio += delta;
		if (telaDoAnuncio.NaTela)
		{
			_abertoNoUltimoQuadro = _relogioDoAnuncio;
			double posicaoAgora = telaDoAnuncio.VideoDeTeste.StreamPosition;
			if (posicaoAgora < _posicaoDoVideo) _voltasDoVideo++;
			_posicaoDoVideo = posicaoAgora;
			if (!telaDoAnuncio.VideoDeTeste.IsPlaying()) _videoParouAberto = true;
			return;
		}
		_fechouAos = _relogioDoAnuncio;
		_videoNoFechar = telaDoAnuncio.VideoDeTeste.IsPlaying();
		_somNoFechar = telaDoAnuncio.SomDeTeste.Playing;
	}

	/// <summary>(2026-12-11, o pedido 373) A linha que o anuncio deste texto vira na tela, na lingua dela: o servidor manda "[aviso] texto", e o
	/// `GameClient` a traduz (`Idioma.DoServidor`) antes do chat e da tela.</summary>
	private static string NoTomDoAnuncio(string texto) => Idioma.DoServidor(Protocol.Fala.AnuncioDoAdmin, $"[aviso] {texto}", automatica: false);

	public override void _Process(double delta)
	{
		if (_acabou) return;
		VigiarOAnuncio(delta);   // (2026-12-11, o pedido 373) TODO quadro, antes da cadencia dos passos: o tempo da tela no relogio do jogo
		if (C is not { Connected: true } cli || MenuJogo.Instancia is not { } menu) return;

		_t += delta;
		if (_t < 0.6) return;   // um passo a cada 0,6 s: da tempo de a resposta do servidor chegar
		_t = 0;

		switch (_passo++)
		{
			// -------------------------------------------------------------- o bit chegou?
			case 0:
				// A ficha LENTA e quem carrega os bits de poder. Se ela ainda nao chegou, espera.
				if (cli.Atributos.Raca is not { Length: > 0 }) { _passo = 0; return; }
				Conferir(cli.Atributos.Tem(Protocol.Poder.Admin),
					"o bit Poder.Admin chega ao cliente (host = admin)");
				_tinhaAdminAntes = cli.Atributos.Tem(Protocol.Poder.Admin);
				break;

			case 1:
				Conferir(Array.IndexOf(menu.AbasDeTeste, Verbos.Admin) >= 0,
					"a aba \"Admin\" existe na lista de abas do menu");
				// A PORTA DO LOGIN DO BATISMO: nenhum verbo saiu ainda e este corpo nao trocou de zona, entao o
				// unico pacote que pode ter trazido o direito e o que o login manda (`AoPisarNoMundo`). Sem ele
				// o admin so veria a caixa de texto do cartao depois de mudar de planeta.
				Conferir(cli.DireitoDeBatismo == Jandirus.Core.World.Batismo.Direito.Admin,
					$"o direito de batizar o chao em que estou chega NO LOGIN, antes de qualquer verbo (admin: {cli.DireitoDeBatismo})");
				break;

			// -------------------------------------------------------------- a aba desenha?
			case 2:
				menu.Abrir();
				menu.IrPara(Verbos.Admin);
				Conferir(true, "a aba Admin monta sem quebrar (painel + lista de verbs)");
				break;

			case 3:
			{
				int n = Verbos.Da(Verbos.Admin).Count();
				Conferir(n >= 20, $"a aba tem verbs de sobra ({n} registrados)");
				break;
			}

			// -------------------------------------------------------------- os verbs respondem?
			case 4:
			{
				// TODOS de uma vez. O que se testa aqui e a CADEIA -- pacote, `switch` do servidor,
				// resposta -- e nao o efeito de cada um: um verb que nao existisse no `switch`
				// devolveria "esse comando de administrador nao existe", e um que quebrasse
				// derrubaria o servidor, que e o que o `--diagadmin` acusaria no fim.
				//
				// MENOS UM: o que REFAZ O CENARIO tem passo proprio la embaixo, e disparado aqui ele
				// consumia o estrago antes de o passo dedicado poder medi-lo -- o teste dizia "nao
				// houve estrago" justamente porque ele mesmo ja tinha limpado. Custou uma rodada.
				// SEM ACAO FICA DE FORA -- ver `Verbo.Acionar`. Nenhum verb de admin nasce assim
				// hoje, e o filtro existe pra que o primeiro que nascer nao derrube a bancada.
				// (pedido 254) MENOS O "Clear Weather", pelo mesmo motivo de ter passo proprio: ver `LimparOCeu`.
				// (pedido 257) MENOS O "God Mode": ligado aqui, o corpo ficaria blindado pro resto da bancada -- ver `ModoDeus`.
				var disparados = Verbos.Da(Verbos.Admin)
					.Where(v => v.Nome != RefazerCenario && v.Nome != LimparOCeu && v.Nome != ModoDeus && v.Acionar != null).ToList();
				foreach (Verbo v in disparados) v.Acionar!();
				Conferir(true, $"os {disparados.Count} verbs de admin foram disparados");
				break;
			}

			case 5:
				cli.SendVerbo("admin_contas");
				break;

			case 6:
				Conferir(cli.Contas.Count > 0, $"a lista de contas volta do servidor ({cli.Contas.Count})");
				Conferir(cli.Contas.All(a => a.Conta.Length > 0), "toda conta da lista tem nome");
				break;

			// -------------------------------------------------------------- promover e rebaixar
			case 7:
				cli.SendVerbo("admin_promover", "NaoExisteEstaConta");
				Conferir(true, "promover conta inexistente nao derruba o servidor");
				break;

			case 8:
				// PROMOVE PELO NOME DO PERSONAGEM, nao pelo da conta -- de proposito. E o caminho
				// que o admin usa de verdade (ele ve o nome andando na tela, nao o login), e e o
				// unico que exercita o `AccountStore.Achar` traduzindo personagem -> conta.
				cli.SendVerbo("admin_promover", cli.LocalName);
				break;

			case 9:
				cli.SendVerbo("admin_contas");
				break;

			case 10:
				// A MINHA conta, achada pelo personagem que esta nela. Conferir "alguma conta e
				// admin" passaria de graca numa pasta que ja tem admins de rodadas anteriores.
				Conferir(MinhaConta(cli) is { Admin: true },
					$"promover pelo nome do personagem ('{cli.LocalName}') marca a conta certa");
				break;

			// -------------------------------------------------------------- A REGRESSAO
			case 11:
				// Um marco pra ter o que gastar. E o proprio verb de admin que da.
				cli.SendVerbo("admin_marco", $"{0}|1");
				break;

			case 12:
			{
				// APRENDER E O GATILHO. `Aprender` chama `AplicarPoderes`, que era quem apagava o
				// bit. Se o conserto nao estivesse de pe, a aba sumiria exatamente aqui.
				string? alvo = PrimeiraRaiz(cli);
				if (alvo == null) { Conferir(false, "achei uma skill pra aprender (regressao nao testada)"); break; }
				cli.SendAprender(alvo);
				_passos.Add($"         (aprendendo '{alvo}' pra forcar o recalculo de poderes)");
				break;
			}

			case 13:
				Conferir(!_tinhaAdminAntes || cli.Atributos.Tem(Protocol.Poder.Admin),
					"REGRESSAO: aprender uma skill NAO apaga o bit de admin");
				Conferir(!_tinhaAdminAntes || Array.IndexOf(menu.AbasDeTeste, Verbos.Admin) >= 0,
					"REGRESSAO: a aba Admin continua na lista depois de aprender");
				break;

			// -------------------------------------------------------------- o clima
			// O PAINEL DE CLIMA E FERRAMENTA DE DEPURACAO, e por isso ele tem que funcionar mesmo
			// quando o resto esta quebrado -- se ele falhar calado, o proximo defeito de clima vai
			// ser investigado com uma ferramenta que nao responde.
			case 14:
				// NEVASCA de proposito: a Terra tem nevasca na lista do DM, mas sortea-la pelo
				// ciclo natural pode levar meia hora. E exatamente o caso de uso do painel.
				cli.SendVerbo("admin_clima", "Nevasca|1.00");
				break;

			case 15:
			{
				Jandirus.Core.World.EstadoDoClima agora = World.Instancia?.TempoQueFaz ?? default;
				Conferir(agora.Tipo == Jandirus.Core.World.TipoDeClima.Nevasca,
					$"o painel FORCA o clima pedido (pedi nevasca, veio {Jandirus.Core.World.Clima.Nome(agora.Tipo)})");
				Conferir(agora.Forcado, "e o cliente sabe que ele foi forcado (nao confundiu com o natural)");
				break;
			}

			case 16:
				// FORCAR UM CLIMA QUE NAO CAI AQUI TEM QUE FUNCIONAR. Recusar tiraria justamente o
				// caso pra que a ferramenta existe: olhar o desenho da chuva de sangue sem ter de
				// viajar cinco dias in-game ate Vegeta.
				cli.SendVerbo("admin_clima", "ChuvaDeSangue|0.50");
				break;

			case 17:
			{
				Jandirus.Core.World.EstadoDoClima agora = World.Instancia?.TempoQueFaz ?? default;
				Conferir(agora.Tipo == Jandirus.Core.World.TipoDeClima.ChuvaDeSangue,
					"forcar um clima que NAO cai neste planeta funciona (e o ponto da ferramenta)");
				cli.SendVerbo("admin_clima_natural");
				break;
			}

			case 18:
				Conferir(!(World.Instancia?.TempoQueFaz?.Forcado ?? false),
					"'voltar ao natural' solta o ceu de volta pro ciclo do relogio");
				cli.SendVerbo("admin_clima", "NaoExisteEsteClima");
				Conferir(true, "clima inexistente nao derruba o servidor");
				break;

			// -------------------------------------------------------------- refazer o cenario
			// So vale quando ha estrago -- e ha quando esta bancada roda junto do `--socar --mente`,
			// que produz knockback contra parede. Sem estrago o verb nao tem o que provar, e dizer
			// "ok" ali seria mentir: o passo se declara NAO TESTADO.
			case 19:
				_quebradas = cli.CenarioCaido.Count;
				if (_quebradas == 0)
				{
					// ESPERA O ESTRAGO CHEGAR. Quebrar cenario depende de alguem levar um golpe
					// pesado contra parede, e isso nao acontece no primeiro segundo -- se o outro
					// processo (`--socar`) ainda esta se aproximando, desistir aqui seria declarar
					// "nada a testar" sem ter esperado nada.
					if (++_esperas < EsperasPorEstrago) { _passo = 19; return; }
					_passos.Add("  --     refazer cenario: nao houve estrago em "
							  + $"{EsperasPorEstrago * 0.6:0}s (rode com --quebrarteste 12)");
					// PULA SO O PASSO DO CENARIO, e nao o resto da bancada. Aqui estava um
					// `_passo = 99`, que caia direto no relatorio -- e enquanto o cenario era a
					// ultima coisa medida isso era inofensivo. Deixou de ser no minuto em que uma
					// familia nova (a previa da limpeza) entrou depois dele: sem estrago -- o caso
					// COMUM de rodar o `--diagadmin` sozinho --, os passos novos nunca rodariam, e
					// a bancada diria "TUDO OK" sem ter medido dois tercos do que ela agora mede.
					_passo = 21;
					break;
				}
				Conferir(true, $"o estrago do servidor chega ao cliente ({_quebradas} celula(s))");
				cli.SendVerbo("admin_consertar_cenario");
				break;

			case 20:
				Conferir(cli.CenarioCaido.Count == 0,
					$"refazer o cenario zera o estrago da zona ({_quebradas} celula(s) antes)");
				break;

			// -------------------------------------------------------------- a previa da limpeza total
			// ============================ SO O PASSO 1, E NUNCA O PASSO 2 ============================
			// O segundo verb (`admin_limpar_ja`) APAGA O SERVIDOR, e ele nao entra em bancada nenhuma
			// que rode contra a pasta de verdade -- quem exercita a limpeza inteira e a `--wipeteste`,
			// que faz isso numa pasta de mentira. Aqui se prova a UNICA parte que so existe no fio: a
			// previa sai do servidor, atravessa o `S2C.Limpeza` e chega inteira no cliente.
			//
			// E POR QUE ISSO PRECISA DE ROBO: a `--wipeteste` roda dentro do servidor e nunca ve um
			// pacote. Se o leitor do outro lado errasse a ORDEM dos campos (codigo, segundos, linhas),
			// o painel de perigo desenharia a lista vazia e o botao nunca acenderia -- e nada, em lugar
			// nenhum, ficaria vermelho. E o mesmo cego que este projeto ja registrou: "uniform escrito
			// nao e pixel desenhado".
			//
			// A PREVIA NAO APAGA NADA (a `--wipeteste` afirma exatamente isso), entao rodar aqui,
			// contra o mundo de verdade, e seguro.
			// ====================================================================================
			case 21:
				_esperas = 0;   // o contador vem usado do passo do cenario
				cli.SendVerbo("admin_limpar");
				break;

			case 22:
			{
				GameClient.PreviaDeLimpeza p = cli.Limpeza;
				// A resposta pode nao ter chegado ainda: o pacote sai por caminho confiavel, mas o
				// robo anda a cada 0,6 s e a varredura da pasta de contas leva o tempo que leva.
				if (p.Codigo.Length == 0 && ++_esperas < 10) { _passo = 22; return; }

				Conferir(p.Codigo.Length == 4, $"a previa da limpeza chega ao cliente com codigo ('{p.Codigo}')");
				Conferir(p.Segundos > 0, $"...com o prazo de validade ({p.Segundos}s)");
				Conferir(p.Linhas.Count > 0, $"...e com o inventario do que sumiria ({p.Linhas.Count} linha(s))");
				// AS LINHAS TEM QUE TER CONTEUDO. Um `GetString` com teto curto devolve VAZIO (e nao
				// truncado) -- foi assim que a lista de personagens do painel de contas virou uma
				// linha em branco uma vez. Uma lista de oito strings vazias passaria na conferencia
				// de cima e nao diria nada a quem vai apagar o servidor.
				Conferir(p.Linhas.All(l => l.Trim().Length > 0), "...e nenhuma linha veio vazia (teto do GetString)");
				Conferir(p.Linhas.Any(l => l.Contains("conta")), "...com a contagem de contas dentro");

				// O PAINEL DE PERIGO DESENHA. `Redesenhar` monta a aba inteira; se o painel quebrasse
				// (uma `LineEdit` sem pai, um `Tema` faltando), seria aqui.
				menu.IrPara(Verbos.Admin);
				Conferir(true, "a aba Admin remonta com o painel de perigo aberto");
				break;
			}

			// -------------------------------------------------------------- restaurar planeta PELA LISTA
			// O dono (2026-10-10): "queria q fosse possivel eu ver a lista de planetas destruidos e
			// selecionar os q quero restaurar" -- sem ir ate o planeta. A REGRA do servidor esta na
			// `--planetateste` (familia 16); aqui se prova o que so existe PELO FIO e NA TELA: o planeta
			// destruido chega pelo `S2C.Mortos`, vira uma linha do cartao, o botao devolve a CHAVE certa, o
			// servidor restaura um planeta em que o admin NAO esta, e o cartao esvazia sozinho.
			//
			// O PLANETA E DE MENTIRA (um gerado de seed escolhida a mao) e nasce dentro do `PalcoDeMortes`
			// do servidor: nada disto encosta no `planetas-mortos.json` de quem roda a bancada.
			case 23:
			{
				_esperas = 0;
				if (Jandirus.Server.GameServer.Instance is not { } srv)
				{
					// O palco e montado NO SERVIDOR; discando pra outro processo nao ha como monta-lo daqui.
					_passos.Add("  --     restaurar planeta pela lista: NAO TESTADO (rode hospedando: --host)");
					_passo = 27;
					break;
				}
				_chaveDoMorto = srv.DestruirPlanetaDeMentira();
				break;
			}

			case 24:
			{
				Jandirus.Server.GameServer srv = Jandirus.Server.GameServer.Instance!;
				bool chegou = cli.Mortos.Todos.Any(e => e.Chave == _chaveDoMorto);
				if (!chegou && ++_esperas < 10) { _passo = 24; return; }

				Conferir(chegou, "o planeta destruido chega ao cliente pelo S2C.Mortos");
				Conferir(MenuJogo.PlanetasDestruidos(cli.Mortos).Count(e => e.Chave == _chaveDoMorto) == 1,
					"REGRA PURA: a lista do cartao traz o destruido (uma vez)");
				Button? restaurar = BotaoDeRestaurar(menu, _chaveDoMorto);
				Conferir(restaurar != null,
					"o cartao \"Planetas destruídos\" da aba Admin lista o planeta com o botao 'restaurar' -- e o admin esta em OUTRO lugar");

				// A CONTRAPROVA PRIMEIRO: com o defeito injetado, o MESMO clique nao restaura nada.
				srv.RestauraSoOndeEstaDeTeste = true;
				restaurar?.EmitSignal(BaseButton.SignalName.Pressed);
				break;
			}

			case 25:
			{
				Jandirus.Server.GameServer srv = Jandirus.Server.GameServer.Instance!;
				Conferir(srv.PlanetaDeMentiraEstaMorto(),
					"(defeito injetado: o servidor so restaura onde o admin esta) o clique na lista NAO restaura -- a regua sabe reprovar");
				srv.RestauraSoOndeEstaDeTeste = false;

				_esperas = 0;
				BotaoDeRestaurar(menu, _chaveDoMorto)?.EmitSignal(BaseButton.SignalName.Pressed);
				break;
			}

			case 26:
			{
				Jandirus.Server.GameServer srv = Jandirus.Server.GameServer.Instance!;
				bool saiu = !cli.Mortos.Todos.Any(e => e.Chave == _chaveDoMorto);
				if (!saiu && ++_esperas < 10) { _passo = 26; return; }

				Conferir(!srv.PlanetaDeMentiraEstaMorto(),
					"apertar 'restaurar' na lista RESTAURA o planeta no servidor -- de onde o admin esta");
				Conferir(saiu, "...a lista do cliente esvazia (o S2C.Mortos voltou)");
				Conferir(BotaoDeRestaurar(menu, _chaveDoMorto) == null,
					"...e o cartao deixa de oferecer o planeta (a aba se redesenhou sozinha)");
				break;
			}

			// -------------------------------------------------------------- o batismo, pelo FIO e na TELA
			// O dono (2026-10-10): "adicione tb a opçao de nomear o planeta". As REGRAS (descobridor, dono,
			// nomes que servem) estao na `--batismoteste`; aqui se prova o que so existe pelo fio: o admin
			// batiza o planeta em que esta pelo verbo do cartao, o nome chega pelo `S2C.NomesDePlanetas`, a
			// faixa "Lugar" da aba World passa a dize-lo, e tirar o nome desfaz tudo.
			//
			// SO NA MEMORIA: o palco do servidor impede que o `planetas-nomes.json` de quem roda seja escrito.
			case 27:
			{
				if (Jandirus.Server.GameServer.Instance is not { } srv)
				{
					_passos.Add("  --     batismo pelo fio: NAO TESTADO (rode hospedando: --host)");
					_passo = 31;
					break;
				}
				srv.BatismosSoNaMemoriaDeTeste = true;
				_lugarAntes = cli.NomeDoLugar;
				_esperas = 0;
				_rolouAteONome = false;
				menu.IrPara("World");
				cli.SendVerbo("planeta_nomear", NomeDeBancada);
				break;
			}

			case 28:
			{
				if (cli.NomeDoLugar != NomeDeBancada && ++_esperas < 10) { _passo = 28; return; }
				// (2026-11-27, o pedido 260) a nota do cartao "Nome deste planeta" e a foto dele pedem o cartao NA TELA: a aba rola ate ele, e
				// o passo volta aqui com a rolagem assentada.
				if (!_rolouAteONome)
				{
					_rolouAteONome = true;
					if (CartaoDoNome(menu) is { } oCartao) RolarAte(oCartao);
					_passo = 28;
					return;
				}
				Conferir(cli.DireitoDeBatismo == Jandirus.Core.World.Batismo.Direito.Admin,
					$"o DIREITO de batizar chega ao cliente no cabecalho do pacote (admin: {cli.DireitoDeBatismo})");
				Conferir(cli.NomeDoLugar == NomeDeBancada && cli.Zone.Name != NomeDeBancada,
					$"o planeta BATIZADO chega pelo S2C.NomesDePlanetas: '{_lugarAntes}' agora se mostra '{cli.NomeDoLugar}' (a zona continua '{cli.Zone.Name}' por dentro)");
				string? faixa = menu.ValorDesenhado("World", "Lugar");
				Conferir(faixa != null && faixa.StartsWith(NomeDeBancada, StringComparison.Ordinal),
					$"...e a faixa \"Lugar\" da aba World se redesenhou sozinha com o nome novo ('{faixa}')");
				// (2026-11-27, o pedido 260) O CARTAO NAO DIZ QUEM BATIZOU: o batismo deste passo e pelo direito de admin, e o dono, perguntado
				// se os atos de admin creditados ao personagem do admin passam a sair sem o nome: *"Sim, sem o nome"*. O servidor manda o "por
				// quem" vazio (a regra esta na `--batismoteste`), e o que se prova aqui e a TELA. O JOGO DE ANTES, medido aqui em 2026-11-27
				// (a rodada `nc4`: esta regua sobre o jogo intocado, duas vezes): o cartao dizia "Batizado por Admin. Antes: Earth.".
				List<string> noCartao = TextosDoCartaoDoNome(menu);
				Conferir(noCartao.Contains($"Nome original: {cli.Zone.Name}.") && !noCartao.Exists(t => t.StartsWith("Batizado por", StringComparison.Ordinal)),
					"**O CARTAO \"Nome deste planeta\" NAO DIZ QUEM BATIZOU** quando o batismo e pelo direito de admin: a nota diz so o nome original do planeta "
					+ $"(no cartao: {(noCartao.Count == 0 ? "(o cartao nao esta na tela)" : string.Join(" | ", noCartao))})");
				Fotografar("admin-cartao-do-nome");
				_esperas = 0;
				cli.SendVerbo("planeta_desnomear");
				break;
			}

			case 29:
			{
				if (cli.NomeDoLugar == NomeDeBancada && ++_esperas < 10) { _passo = 29; return; }
				string? faixa = menu.ValorDesenhado("World", "Lugar");
				Conferir(cli.NomeDoLugar == _lugarAntes && faixa != null && faixa.StartsWith(_lugarAntes, StringComparison.Ordinal),
					$"TIRAR O NOME desfaz: o lugar volta a se mostrar '{_lugarAntes}' no cliente e na faixa ('{faixa}')");
				break;
			}

			case 30:
				menu.IrPara(Verbos.Admin);
				// (2026-11-24, o pedido 246) O CEU PARADO ate o relatorio. O clima entra na assinatura da aba Admin, e uma virada do
				// natural no meio dos passos da lista redesenharia a aba por outra razao: a regua do "se redesenha sozinha" passaria
				// sem medir. Um passo ANTES da lista chegar, pra remontagem do clima acontecer aqui e nao la. (Nublado, e nao o ceu
				// limpo: e ESTE nublado que os passos do "ceu limpo", no fim da bancada, limpam pelo cartao -- o pedido 253.)
				cli.SendVerbo("admin_clima", "Nublado|1.00");
				_parouOCeu = true;
				break;

			// -------------------------------------------------------------- os arquivos de conta que nao abrem, NA LISTA
			// (2026-11-24, o pedido 246) O dono: "Sim, mostrar" -- as listas de contas passam a mostrar a conta de arquivo ilegivel,
			// marcada. A REGRA do servidor (o que entra no pacote e o que vai pro log) esta na `--loginteste`, familia L4; aqui se prova
			// o que so existe PELO FIO e NA TELA: o pacote com a sobra depois da lista e lido inteiro (dois arquivos: um so nao prova a
			// ordem dos campos), o cartao desenha os ARQUIVOS marcados, primeiro e sem botao, nas duas linguas -- e com o defeito ligado
			// (o jogo de antes) eles somem do pacote e do cartao.
			//
			// OS ARQUIVOS SAO DE MENTIRA, e o palco so tira o que ele mesmo pos (`GameServer.PorAsContasIlegiveisDoPalco`).
			case 31:
			{
				if (Jandirus.Server.GameServer.Instance is not { } srv)
				{
					_passos.Add("  --     os arquivos de conta ilegiveis na lista: NAO TESTADO (rode hospedando: --host)");
					_passo = Relatorio;
					break;
				}
				if (!srv.PorAsContasIlegiveisDoPalco())
				{
					Conferir(false, "(montagem) o palco pos na pasta de saves dois arquivos de conta que nao abrem");
					_passo = Relatorio;
					break;
				}
				Jandirus.Core.World.EstadoDoClima ceu = World.Instancia?.TempoQueFaz ?? default;
				Conferir(ceu.Forcado && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Nublado,
					$"(montagem) o ceu esta parado (nublado, forcado) antes de a lista chegar: {Jandirus.Core.World.Clima.Nome(ceu.Tipo)}, forcado: {ceu.Forcado}");
				_esperas = 0;
				cli.SendVerbo("admin_contas");
				break;
			}

			case 32:
			{
				if (DoPalco(cli).Count < 2 && ++_esperas < 10) { _passo = 32; return; }

				Conferir(DoPalco(cli).SequenceEqual([new GameClient.ContaIlegivelInfo(ArquivoDoPalco, false), new GameClient.ContaIlegivelInfo(OutroDoPalco, false)]),
					$"os DOIS arquivos de conta que NAO ABREM chegam ao cliente pelo S2C.Contas, depois da lista, em ordem de nome e sem ninguem no mundo: {Ilegiveis(cli)}");
				Conferir(cli.Contas.Count > 0 && cli.Contas.All(a => a.Conta.Length > 0) && MinhaConta(cli) != null
						 && !cli.Contas.Any(a => a.Conta.StartsWith(ArquivoDoPalco, StringComparison.OrdinalIgnoreCase)),
					$"...e a lista de contas continua vindo inteira ({cli.Contas.Count}): a minha esta nela, e arquivo ilegivel nenhum virou conta");
				Conferir(cli.PacotesMalLidos(Protocol.S2C.Contas) == 0, "...sem pacote mal lido: o leitor nao lancou nem leu alem do fim");
				RolarAteOIlegivel(menu);
				break;
			}

			case 33:
			{
				(Label? marcada, Label? nota, int botoes) = LinhaDoIlegivel(menu, ArquivoDoPalco);
				Label? outra = LinhaDoIlegivel(menu, OutroDoPalco).Marcada;
				Conferir(marcada != null && marcada.Text == $"○ {ArquivoDoPalco}.json   [arquivo ilegível]"
						 && outra != null && outra.Text == $"○ {OutroDoPalco}.json   [arquivo ilegível]",
					$"o cartao \"Contas deste servidor\" desenha os ARQUIVOS, marcados: '{marcada?.Text ?? "(sem linha)"}' e '{outra?.Text ?? "(sem linha)"}'");
				// (cada arquivo ocupa duas linhas do cartao -- a marcada e a nota -- logo abaixo do titulo, na ordem em que a lista chegou)
				int ondeUm = 1 + 2 * cli.ContasIlegiveis.FindIndex(i => i.Arquivo == ArquivoDoPalco), ondeOutro = 1 + 2 * cli.ContasIlegiveis.FindIndex(i => i.Arquivo == OutroDoPalco);
				Conferir(ondeUm >= 1 && ondeOutro > ondeUm && marcada?.GetIndex() == ondeUm && outra?.GetIndex() == ondeOutro,
					$"...e eles sao as PRIMEIRAS linhas do cartao, logo abaixo do titulo e antes das contas, na ordem da lista (posicoes {marcada?.GetIndex() ?? -1} e {outra?.GetIndex() ?? -1}; esperadas {ondeUm} e {ondeOutro})");
				Conferir(nota != null && nota.Text.Contains("não abre como conta") && nota.Text.Contains("log do servidor"),
					$"...cada um com a nota do que ha com ele logo abaixo: '{nota?.Text.Trim() ?? "(sem nota)"}'");
				Conferir(marcada != null && botoes == cli.Contas.Count + 2,
					$"...e SEM botao: o cartao tem um promover/rebaixar por conta que abre e os dois da linha por nome ({botoes} pra {cli.Contas.Count} conta(s))");
				Conferir(marcada != null && marcada.GetThemeColor("font_color").IsEqualApprox(Tema.Perigo),
					$"...na cor de perigo do tema, a mesma da conta banida ({marcada?.GetThemeColor("font_color").ToHtml(false) ?? "sem linha"})");
				Fotografar("admin-conta-ilegivel");

				_linguaDeAntes = Idioma.Atual;
				Idioma.Aplicar(Idioma.Ingles);
				menu.ForcarRedesenho();
				break;
			}

			case 34:
				RolarAteOIlegivel(menu);
				break;

			case 35:
			{
				(Label? marcada, Label? nota, _) = LinhaDoIlegivel(menu, ArquivoDoPalco);
				Conferir(marcada != null && marcada.Text == $"○ {ArquivoDoPalco}.json   [unreadable file]"
						 && nota != null && nota.Text.Contains("can't be opened as an account") && !nota.Text.Contains("não abre"),
					$"com o jogo em INGLES a marca e a nota saem em ingles, e o nome do arquivo fica como e: '{marcada?.Text ?? "(sem linha)"}' / '{nota?.Text.Trim() ?? "(sem nota)"}'");
				Fotografar("admin-conta-ilegivel-en");

				Idioma.Aplicar(_linguaDeAntes ?? Idioma.Portugues);
				_linguaDeAntes = null;
				menu.ForcarRedesenho();
				break;
			}

			case 36:
				// O SERVIDOR QUE SO TEM ARQUIVO QUE NAO ABRE. PLANTADO no cliente, pelo mesmo evento do fio: pra chegar nisso pelo
				// servidor a bancada teria de estragar a conta de quem hospeda.
				cli.ContasDeTeste([], [new GameClient.ContaIlegivelInfo(ArquivoDoPalco, Online: false)]);
				break;

			case 37:
			{
				(Label? marcada, _, int botoes) = LinhaDoIlegivel(menu, ArquivoDoPalco);
				Conferir(marcada != null && marcada.Text.StartsWith("○ ") && botoes == 2
						 && !TemRotulo(menu, "sem contas pra mostrar.") && !TemRotulo(menu, "pedindo a lista ao servidor..."),
					$"sem conta nenhuma que abra (lista plantada no cliente), o cartao mostra o arquivo marcado e NAO diz \"sem contas pra mostrar\": "
					+ $"'{marcada?.Text ?? "(sem linha)"}'");
				// ...e so o "no mundo" dele muda: nenhuma conta mudou, nenhum arquivo entrou nem saiu.
				cli.ContasDeTeste([], [new GameClient.ContaIlegivelInfo(ArquivoDoPalco, Online: true)]);
				break;
			}

			case 38:
			{
				Label? marcada = LinhaDoIlegivel(menu, ArquivoDoPalco).Marcada;
				Conferir(marcada != null && marcada.Text.StartsWith("● "),
					$"...e quando o dono do arquivo entra no mundo a bolinha enche, sozinha (so isso mudou na lista): '{marcada?.Text ?? "(sem linha)"}'");

				// O JOGO DE ANTES: a lista do servidor so deixa de fora o arquivo que nao abre.
				Jandirus.Server.AccountStore.IlegivelSomeDasListasDeTeste = true;
				_esperas = 0;
				cli.SendVerbo("admin_contas");
				break;
			}

			case 39:
			{
				// (a lista de verdade chegou quando ha conta de novo -- a plantada nao tinha nenhuma)
				bool sumiram = cli.Contas.Count > 0 && cli.ContasIlegiveis.Count == 0;
				if (!sumiram && ++_esperas < 10) { _passo = 39; return; }

				Jandirus.Server.AccountStore.IlegivelSomeDasListasDeTeste = false;
				Conferir(sumiram && LinhaDoIlegivel(menu, ArquivoDoPalco).Marcada == null && LinhaDoIlegivel(menu, OutroDoPalco).Marcada == null,
					"CONTRA-EXEMPLO (defeito injetado: a lista so deixa de fora o arquivo que nao abre, o jogo de antes): os dois somem do pacote e do cartao, "
					+ "e as contas continuam la -- a regua sabe reprovar");
				_esperas = 0;
				cli.SendVerbo("admin_contas");
				break;
			}

			case 40:
			{
				if (DoPalco(cli).Count < 2 && ++_esperas < 10) { _passo = 40; return; }

				Conferir(DoPalco(cli).Count == 2 && LinhaDoIlegivel(menu, ArquivoDoPalco).Marcada != null && LinhaDoIlegivel(menu, OutroDoPalco).Marcada != null,
					"...e desfeito o defeito eles voltam na lista seguinte, e a aba se redesenha sozinha");
				Jandirus.Server.GameServer.Instance?.TirarAsContasIlegiveisDoPalco();
				_esperas = 0;
				cli.SendVerbo("admin_contas");
				break;
			}

			case 41:
			{
				if (DoPalco(cli).Count > 0 && ++_esperas < 10) { _passo = 41; return; }

				Conferir(DoPalco(cli).Count == 0 && LinhaDoIlegivel(menu, ArquivoDoPalco).Marcada == null && LinhaDoIlegivel(menu, OutroDoPalco).Marcada == null
						 && cli.PacotesMalLidos(Protocol.S2C.Contas) == 0,
					"tirados os arquivos, eles saem do pacote e do cartao (e nenhum pacote da lista foi mal lido na bancada inteira)");
				break;
			}

			// -------------------------------------------------------------- a copia saudavel NAO e conta na lista
			// (2026-11-25, o pedido 250) O dono: "Sim, tirar" -- o arquivo que traz dentro a conta de OUTRO arquivo (a copia que alguem
			// deixou na pasta de saves) saia na lista do painel como mais uma linha da conta, igual a de verdade. A REGRA do servidor esta
			// na `--loginteste`, familia L6; aqui se prova o que chega PELO FIO e o que o cartao DESENHA, com uma copia do arquivo da
			// MINHA conta posta na pasta -- primeiro com o defeito ligado (o jogo de antes: duas linhas iguais), depois sem ele (uma).
			case 42:
			{
				if (Jandirus.Server.GameServer.Instance is not { } srv || MinhaConta(cli) is not { } minha)
				{
					Conferir(false, "(montagem) hospedando, e com a minha conta na lista do painel");
					_passo = Relatorio;
					break;
				}
				_minhaConta = minha.Conta;
				_contasSemACopia = cli.Contas.Count;
				if (!srv.PorACopiaSaudavelDoPalco(_minhaConta))
				{
					Conferir(false, "(montagem) o palco pos na pasta de saves uma copia saudavel do arquivo da minha conta");
					_passo = Relatorio;
					break;
				}
				Jandirus.Server.AccountStore.CopiaSaudavelSaiComoContaDeTeste = true;
				_esperas = 0;
				cli.SendVerbo("admin_contas");
				break;
			}

			case 43:
			{
				int minhas = cli.Contas.Count(a => a.Conta == _minhaConta);
				if (minhas < 2 && ++_esperas < 10) { _passo = 43; return; }

				Jandirus.Server.AccountStore.CopiaSaudavelSaiComoContaDeTeste = false;
				Conferir(minhas == 2 && cli.Contas.Count == _contasSemACopia + 1,
					"CONTRA-EXEMPLO (defeito injetado: a copia saudavel sai como conta, o jogo de antes): com uma copia do arquivo da minha conta na "
					+ $"pasta de saves, a minha conta chega DUAS vezes na lista do painel ({minhas} de {cli.Contas.Count}) -- a regua sabe reprovar");
				RolarAteAConta(menu, _minhaConta);
				break;
			}

			case 44:
			{
				int desenhadas = RotulosDaConta(menu, _minhaConta).Count;
				Conferir(desenhadas == 2, $"...e o cartao \"Contas deste servidor\" desenha DUAS linhas iguais dela ({desenhadas})");
				Fotografar("admin-copia-antes");
				_esperas = 0;
				cli.SendVerbo("admin_contas");
				break;
			}

			case 45:
			{
				int minhas = cli.Contas.Count(a => a.Conta == _minhaConta);
				if (minhas != 1 && ++_esperas < 10) { _passo = 45; return; }

				Conferir(minhas == 1 && cli.Contas.Count == _contasSemACopia && cli.ContasIlegiveis.Count == 0
						 && cli.PacotesMalLidos(Protocol.S2C.Contas) == 0,
					"A COPIA SAUDAVEL NAO E CONTA: com ela na pasta de saves, a minha conta chega UMA vez na lista do painel "
					+ $"({minhas} de {cli.Contas.Count}), e a copia nao vira arquivo ilegivel ({Ilegiveis(cli)})");
				RolarAteAConta(menu, _minhaConta);
				break;
			}

			case 46:
			{
				int desenhadas = RotulosDaConta(menu, _minhaConta).Count;
				Conferir(desenhadas == 1, $"...e o cartao desenha UMA linha dela ({desenhadas}): a aba se redesenhou sozinha com a lista nova");
				Fotografar("admin-copia-depois");
				Jandirus.Server.GameServer.Instance?.TirarAsContasIlegiveisDoPalco();
				break;
			}

			// -------------------------------------------------------------- o "ceu limpo" do cartao do clima
			// (2026-11-25, o pedido 253) O dono: "o verb de adm de limpar o clima n ta funcionando". O seletor do cartao oferece o "ceu
			// limpo" e o Forcar manda "Limpo|forca" -- e o servidor respondia "nao conheco o clima 'Limpo'". Aqui o robo faz o GESTO do
			// admin (escolhe no seletor, aperta o botao) com o ceu NUBLADO que o passo 30 deixou forcado: primeiro com o defeito ligado
			// (o jogo de antes: o nublado fica), depois sem ele (o ceu limpa e fica cravado). A regua da forca vai a 50% de proposito:
			// o ceu limpo nao tem forca, e a resposta nao pode falar dela.
			case 47:
			{
				(OptionButton? escolha, HSlider? forca, Button? forcar, _) = ControlesDoClima(menu);
				Jandirus.Core.World.EstadoDoClima ceu = World.Instancia?.TempoQueFaz ?? default;
				bool montado = Jandirus.Server.GameServer.Instance != null && ceu.Forcado && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Nublado
							   && escolha != null && forca != null && forcar != null && ItemDoCeuLimpo(escolha) >= 0;
				Conferir(montado, "(montagem do ceu limpo) hospedando, com o ceu nublado e forcado, o cartao \"Clima deste planeta\" tem o seletor com o "
								  + $"\"ceu limpo\", a regua da forca e o botao Forcar (o ceu: {Jandirus.Core.World.Clima.Nome(ceu.Tipo)}, forcado: {ceu.Forcado})");
				if (!montado) { _passo = Relatorio; break; }
				RolarAteOClima(menu);
				// O NOME QUE NAO EXISTE continua recusado (a guarda): o ceu fica como esta.
				Jandirus.Server.GameServer.EscutaDeAvisos = _ouvidoDoCeu;
				cli.SendVerbo("admin_clima", "NaoExisteEsteClima|1.00");
				break;
			}

			case 48:
			{
				Jandirus.Core.World.EstadoDoClima ceu = World.Instancia?.TempoQueFaz ?? default;
				List<string> ouvi = DoCeu();
				Conferir(ouvi.Count == 1 && ouvi[0].StartsWith("nao conheco o clima 'NaoExisteEsteClima'", StringComparison.Ordinal)
						 && ceu.Forcado && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Nublado,
					$"(guarda) o nome de clima que NAO EXISTE continua recusado, e o ceu fica como estava: {Ouvido(ouvi)}");
				// ...e o nome do DM continua valendo ("overcast" e o nublado), a 60% pra resposta dizer a forca.
				_ouvidoDoCeu.Clear();
				cli.SendVerbo("admin_clima", "overcast|0.60");
				break;
			}

			case 49:
			{
				List<string> ouvi = DoCeu();
				Conferir(ouvi.Count == 1 && ouvi[0].StartsWith("nublado em ", StringComparison.Ordinal) && ouvi[0].Contains(" de forca"),
					$"(guarda) o nome do DM (\"overcast\") continua forcando o clima dele, com a forca pedida: {Ouvido(ouvi)}");
				// O GESTO DO ADMIN, com o DEFEITO LIGADO (o jogo de antes): a regua da forca em 50%, "ceu limpo" no seletor, Forcar.
				Jandirus.Server.GameServer.LimpoRecusadoDeTeste = true;
				_ouvidoDoCeu.Clear();
				Conferir(ForcarOCeuLimpoPeloCartao(menu), "(montagem) o robo pos a regua da forca em 50%, escolheu \"ceu limpo\" no seletor e apertou Forcar");
				break;
			}

			case 50:
			{
				Jandirus.Server.GameServer.LimpoRecusadoDeTeste = false;
				Jandirus.Core.World.EstadoDoClima ceu = World.Instancia?.TempoQueFaz ?? default;
				List<string> ouvi = DoCeu();
				Conferir(ouvi.Count == 1 && ouvi[0].StartsWith("nao conheco o clima 'Limpo'", StringComparison.Ordinal)
						 && ceu.Forcado && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Nublado,
					"CONTRA-EXEMPLO (defeito injetado: o verbo recusa o \"Limpo\", o jogo de antes): escolher \"ceu limpo\" e apertar Forcar responde que nao "
					+ $"conhece o clima 'Limpo', e o nublado continua no ceu -- a regua sabe reprovar: {Ouvido(ouvi)}");
				Fotografar("admin-clima-antes");
				// AGORA SEM O DEFEITO: o mesmo gesto.
				_ouvidoDoCeu.Clear();
				_esperas = 0;
				ForcarOCeuLimpoPeloCartao(menu);
				break;
			}

			case 51:
			{
				Jandirus.Core.World.EstadoDoClima ceu = World.Instancia?.TempoQueFaz ?? default;
				if (ceu.Tipo != Jandirus.Core.World.TipoDeClima.Limpo && ++_esperas < 10) { _passo = 51; return; }

				List<string> ouvi = DoCeu();
				Conferir(ceu.Forcado && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Limpo && !ceu.Ativo,
					"O CEU LIMPO DO PAINEL FUNCIONA: escolher \"ceu limpo\" e apertar Forcar tira o nublado -- o ceu do cliente fica limpo e FORCADO "
					+ $"(cravado, e nao devolvido ao sorteio): {Jandirus.Core.World.Clima.Nome(ceu.Tipo)}, forcado: {ceu.Forcado}");
				Conferir(ouvi.Count == 1 && ouvi[0].StartsWith("ceu limpo em ", StringComparison.Ordinal) && ouvi[0].Contains(" por 20 min"),
					$"...e o servidor responde que o ceu limpo fica por 20 min: {Ouvido(ouvi)}");
				Conferir(ouvi.Count == 1 && !ouvi[0].Contains(" de forca"),
					"...sem falar de FORCA (a regua do cartao estava em 50%: o ceu limpo nao tem forca)");
				Conferir(ouvi.Count == 1 && !ouvi[0].Contains("NAO cai aqui"),
					"...e sem dizer que o ceu limpo \"nao cai aqui naturalmente\"");
				RolarAteOClima(menu);
				break;
			}

			case 52:
			{
				string? agora = menu.ValorDesenhado(Verbos.Admin, "Agora");
				Button? soltar = ControlesDoClima(menu).Soltar;
				Conferir(agora == "ceu limpo (forcado)" && soltar is { Disabled: false },
					$"...e o cartao se redesenha sozinho: a linha \"Agora\" diz que o ceu limpo e forcado ('{agora}') e o \"Voltar ao natural\" acende");
				Fotografar("admin-clima-depois");
				Jandirus.Server.GameServer.EscutaDeAvisos = null;
				soltar?.EmitSignal(BaseButton.SignalName.Pressed);
				break;
			}

			case 53:
				Conferir(!(World.Instancia?.TempoQueFaz?.Forcado ?? false),
					"(guarda) o \"Voltar ao natural\" do cartao solta o ceu limpo forcado: o ceu volta ao sorteio do relogio");
				_parouOCeu = World.Instancia?.TempoQueFaz?.Forcado ?? false;
				break;

			// -------------------------------------------------------------- o verb "Clear Weather" da lista
			// (2026-11-25, o pedido 254) O dono: "Sim, por o verbo". O ceu limpo num clique, na lista de verbs da aba (o do cartao pede
			// escolher no seletor antes). O robo aperta o BOTAO do verb com o ceu nublado forcado, e depois o do "Release Weather", que
			// continua so soltando o ceu. O JOGO DE ANTES e a lista sem o verb: a montagem reprova, e o resto nao e medido.
			case 54:
			{
				Button? limpar = BotaoDoVerb(menu, LimparOCeu);
				Conferir(limpar is { Disabled: false }, "(montagem do Clear Weather) a lista de verbs da aba Admin tem o botao \"Clear Weather\", aceso");
				if (limpar is not { Disabled: false }) { _passo = Relatorio; break; }
				PanelContainer? cartao = CartaoDoVerb(limpar);
				string[] vizinhos = ["Weather Report", "Release Weather"];
				Conferir(GrupoDoCartao(cartao) == "Mundo e servidor" && vizinhos.All(v => BotaoDoVerb(menu, v) is { } b && CartaoDoVerb(b) == cartao),
					$"...no cartao \"Mundo e servidor\", o do \"Weather Report\" e do \"Release Weather\" (esta em \"{GrupoDoCartao(cartao)}\")");
				cli.SendVerbo("admin_clima", "Nublado|1.00");
				_parouOCeu = true;
				break;
			}

			case 55:
			{
				// (o ceu mudou: a aba se remontou, e o botao e outro node)
				Jandirus.Core.World.EstadoDoClima ceu = World.Instancia?.TempoQueFaz ?? default;
				Button? limpar = BotaoDoVerb(menu, LimparOCeu);
				bool pronto = ceu.Forcado && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Nublado && limpar != null;
				Conferir(pronto, $"(montagem) o ceu esta nublado e forcado antes do clique ({Jandirus.Core.World.Clima.Nome(ceu.Tipo)}, forcado: {ceu.Forcado})");
				if (!pronto) { _passo = Relatorio; break; }
				RolarAte(CartaoDoVerb(limpar!) ?? (Control)limpar!);
				break;
			}

			case 56:
				Fotografar("admin-clima-verbo-antes");
				_ouvidoDoCeu.Clear();
				Jandirus.Server.GameServer.EscutaDeAvisos = _ouvidoDoCeu;
				_esperas = 0;
				BotaoDoVerb(menu, LimparOCeu)?.EmitSignal(BaseButton.SignalName.Pressed);
				break;

			case 57:
			{
				Jandirus.Core.World.EstadoDoClima ceu = World.Instancia?.TempoQueFaz ?? default;
				if ((ceu.Tipo != Jandirus.Core.World.TipoDeClima.Limpo || !ceu.Forcado) && ++_esperas < 10) { _passo = 57; return; }

				List<string> ouvi = DoCeu();
				Conferir(ceu.Forcado && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Limpo && !ceu.Ativo,
					"O VERB \"Clear Weather\" LIMPA O CEU: apertar o botao dele na lista tira o nublado -- o ceu do cliente fica limpo e FORCADO "
					+ $"(cravado por 20 min, e nao devolvido ao sorteio): {Jandirus.Core.World.Clima.Nome(ceu.Tipo)}, forcado: {ceu.Forcado}");
				Conferir(ouvi.Count == 1 && ouvi[0].StartsWith("ceu limpo em ", StringComparison.Ordinal) && ouvi[0].EndsWith(" por 20 min.", StringComparison.Ordinal),
					$"...e a resposta do verb e a do ceu limpo por 20 min, sem mais nada: {Ouvido(ouvi)}");
				if (BotaoDoVerb(menu, LimparOCeu) is { } limpar) RolarAte(CartaoDoVerb(limpar) ?? (Control)limpar);
				break;
			}

			case 58:
				Fotografar("admin-clima-verbo-depois");
				Jandirus.Server.GameServer.EscutaDeAvisos = null;
				BotaoDoVerb(menu, "Release Weather")?.EmitSignal(BaseButton.SignalName.Pressed);
				break;

			case 59:
				Conferir(!(World.Instancia?.TempoQueFaz?.Forcado ?? false),
					"(guarda) o \"Release Weather\" da lista continua so SOLTANDO: o ceu limpo forcado volta ao sorteio do relogio");
				_parouOCeu = World.Instancia?.TempoQueFaz?.Forcado ?? false;
				break;

			// -------------------------------------------------------------- a destruicao de planeta e o clima forcado pelo admin
			// (2026-11-25, o pedido 255) O dono: "Sim, passa por cima". O ceu limpo do admin (forca 1, 20 min) recusava o ceu da
			// destruicao, e o planeta morria de ceu aberto. (2026-11-26, o pedido 256) E dos outros climas: "Sim, de qualquer um".
			// Aqui, com os verbs de verdade -- pela ACAO deles, com o menu FECHADO: a foto e do ceu --, o planeta da bancada agoniza
			// cinco vezes, e cada destruicao e abortada em seguida ("Abort Planet Death"): com o ceu LIMPO forcado, (1) o defeito ligado
			// (o jogo de antes) e (2) sem ele; com a NEVASCA forcada a 100%, (3) o defeito ligado e (4) sem ele -- e ai, com o ceu da
			// destruicao no ar, a guarda de que um pedido de destruicao mais fraco e mais curto nao o desfaz; (5) o que fica FORA dos
			// pedidos, so medido: o "Clear Weather" apertado com a destruicao em curso entra por cima do ceu dela.
			case 60:
				menu.Fechar();
				_esperas = 0;
				_parouOCeu = true;   // (se a montagem seguinte reprovar, o relatorio solta o ceu limpo que este passo crava)
				Conferir(Apertar(LimparOCeu), "(montagem da destruicao) o \"Clear Weather\" foi apertado, com o menu fechado");
				break;

			case 61:
			{
				Jandirus.Core.World.EstadoDoClima ceu = World.Instancia?.TempoQueFaz ?? default;
				if (!(ceu.Forcado && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Limpo) && ++_esperas < 10) { _passo = 61; return; }
				bool pronto = ceu.Forcado && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Limpo && !PlanetaAgonizando(cli) && Jandirus.Server.GameServer.Instance != null;
				Conferir(pronto, $"(montagem) hospedando, o ceu esta limpo e forcado e o planeta nao esta morrendo ({Jandirus.Core.World.Clima.Nome(ceu.Tipo)}, forcado: {ceu.Forcado})");
				if (!pronto) { _passo = Relatorio; break; }
				// Um clima MAIS FRACO E MAIS CURTO, direto no funil do servidor (em jogo so a destruicao pede assim): nao desfaz o ceu limpo.
				Jandirus.Server.GameServer.Instance!.ForcarClima(cli.Zone, Jandirus.Core.World.TipoDeClima.Chuva, 60, 0.5, "bancada do pedido 255");
				break;
			}

			case 62:
			{
				Jandirus.Core.World.EstadoDoClima ceu = World.Instancia?.TempoQueFaz ?? default;
				Conferir(ceu.Forcado && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Limpo,
					$"(guarda) um clima mais fraco e mais curto NAO desfaz o ceu limpo forcado: so a destruicao passa por cima ({Jandirus.Core.World.Clima.Nome(ceu.Tipo)})");
				// (1) O JOGO DE ANTES: o ceu limpo segura o ceu da destruicao.
				Jandirus.Server.GameServer.ClimaForcadoSeguraADestruicaoDeTeste = true;
				_esperas = 0;
				Apertar("Destroy This Planet");
				break;
			}

			case 63:
			{
				if (!PlanetaAgonizando(cli) && ++_esperas < 10) { _passo = 63; return; }
				Jandirus.Server.GameServer.ClimaForcadoSeguraADestruicaoDeTeste = false;
				Jandirus.Core.World.EstadoDoClima ceu = World.Instancia?.TempoQueFaz ?? default;
				Conferir(PlanetaAgonizando(cli) && ceu.Forcado && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Limpo,
					"CONTRA-EXEMPLO (defeito injetado: o ceu limpo forcado segura o ceu da destruicao, o jogo de antes): com o planeta AGONIZANDO o ceu do "
					+ $"cliente continua limpo -- a regua sabe reprovar (agonizando: {PlanetaAgonizando(cli)}; o ceu: {Jandirus.Core.World.Clima.Nome(ceu.Tipo)})");
				Fotografar("admin-ceu-destruicao-antes");
				_esperas = 0;
				Apertar("Abort Planet Death");
				break;
			}

			case 64:
				if (PlanetaAgonizando(cli) && ++_esperas < 10) { _passo = 64; return; }
				Conferir(!PlanetaAgonizando(cli), "(montagem) a destruicao foi abortada: o planeta nao esta mais morrendo");
				_esperas = 0;
				Apertar(LimparOCeu);
				break;

			case 65:
			{
				Jandirus.Core.World.EstadoDoClima ceu = World.Instancia?.TempoQueFaz ?? default;
				if (!(ceu.Forcado && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Limpo) && ++_esperas < 10) { _passo = 65; return; }
				Conferir(ceu.Forcado && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Limpo && !PlanetaAgonizando(cli), "(montagem) de novo o ceu limpo e forcado, com o planeta vivo");
				// (2) SEM O DEFEITO: a mesma destruicao.
				_esperas = 0;
				Apertar("Destroy This Planet");
				break;
			}

			case 66:
			{
				Jandirus.Core.World.EstadoDoClima ceu = World.Instancia?.TempoQueFaz ?? default;
				if (!(PlanetaAgonizando(cli) && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Destruicao) && ++_esperas < 10) { _passo = 66; return; }
				Conferir(PlanetaAgonizando(cli) && ceu.Forcado && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Destruicao,
					"A DESTRUICAO DE PLANETA PASSA POR CIMA DO CEU LIMPO FORCADO: com o ceu limpo cravado pelo \"Clear Weather\", o \"Destroy This Planet\" poe o "
					+ $"planeta a agonizar e o ceu do cliente vira o da destruicao (agonizando: {PlanetaAgonizando(cli)}; o ceu: {Jandirus.Core.World.Clima.Nome(ceu.Tipo)})");
				Fotografar("admin-ceu-destruicao-depois");
				_esperas = 0;
				Apertar("Abort Planet Death");
				break;
			}

			case 67:
				if (PlanetaAgonizando(cli) && ++_esperas < 10) { _passo = 67; return; }
				// (3) e (4) OUTRO clima forcado a 100% pelo admin (2026-11-26, o pedido 256: "Sim, de qualquer um"): a nevasca.
				_esperas = 0;
				cli.SendVerbo("admin_clima", "Nevasca|1.00");
				break;

			case 68:
			{
				Jandirus.Core.World.EstadoDoClima ceu = World.Instancia?.TempoQueFaz ?? default;
				if (!(ceu.Forcado && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Nevasca) && ++_esperas < 10) { _passo = 68; return; }
				bool pronto = ceu.Forcado && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Nevasca && !PlanetaAgonizando(cli);
				Conferir(pronto, "(montagem) a nevasca forcada a 100% pelo admin, com o planeta vivo");
				if (!pronto) { _passo = Relatorio; break; }
				// (3) O JOGO DE ANTES: o clima forcado mais forte e mais longo segura o ceu da destruicao.
				Jandirus.Server.GameServer.ClimaForcadoSeguraADestruicaoDeTeste = true;
				_esperas = 0;
				Apertar("Destroy This Planet");
				break;
			}

			case 69:
			{
				if (!PlanetaAgonizando(cli) && ++_esperas < 10) { _passo = 69; return; }
				Jandirus.Server.GameServer.ClimaForcadoSeguraADestruicaoDeTeste = false;
				Jandirus.Core.World.EstadoDoClima ceu = World.Instancia?.TempoQueFaz ?? default;
				Conferir(PlanetaAgonizando(cli) && ceu.Forcado && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Nevasca,
					"CONTRA-EXEMPLO (defeito injetado: a nevasca forcada a 100% pelo admin segura o ceu da destruicao, o jogo de antes): com o planeta "
					+ $"AGONIZANDO a nevasca continua no ceu do cliente -- a regua sabe reprovar (agonizando: {PlanetaAgonizando(cli)}; o ceu: {Jandirus.Core.World.Clima.Nome(ceu.Tipo)})");
				Fotografar("admin-ceu-nevasca-antes");
				_esperas = 0;
				Apertar("Abort Planet Death");
				break;
			}

			case 70:
				if (PlanetaAgonizando(cli) && ++_esperas < 10) { _passo = 70; return; }
				// O aborto SOLTA o ceu, e a nevasca vai junto: o admin a forca de novo.
				_esperas = 0;
				cli.SendVerbo("admin_clima", "Nevasca|1.00");
				break;

			case 71:
			{
				Jandirus.Core.World.EstadoDoClima ceu = World.Instancia?.TempoQueFaz ?? default;
				if (!(ceu.Forcado && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Nevasca) && ++_esperas < 10) { _passo = 71; return; }
				bool pronto = ceu.Forcado && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Nevasca && !PlanetaAgonizando(cli);
				Conferir(pronto, "(montagem) de novo a nevasca forcada a 100%, com o planeta vivo");
				if (!pronto) { _passo = Relatorio; break; }
				// (4) SEM O DEFEITO: a mesma destruicao.
				_esperas = 0;
				Apertar("Destroy This Planet");
				break;
			}

			case 72:
			{
				Jandirus.Core.World.EstadoDoClima ceu = World.Instancia?.TempoQueFaz ?? default;
				if (!(PlanetaAgonizando(cli) && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Destruicao) && ++_esperas < 10) { _passo = 72; return; }
				bool passou = PlanetaAgonizando(cli) && ceu.Forcado && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Destruicao;
				Conferir(passou,
					"A DESTRUICAO DE PLANETA PASSA POR CIMA DE QUALQUER CLIMA FORCADO PELO ADMIN: com a nevasca a 100% no ceu, o \"Destroy This Planet\" poe o "
					+ $"planeta a agonizar e o ceu do cliente vira o da destruicao (agonizando: {PlanetaAgonizando(cli)}; o ceu: {Jandirus.Core.World.Clima.Nome(ceu.Tipo)})");
				Fotografar("admin-ceu-nevasca-depois");
				if (!passou) { _passo = Relatorio; break; }   // (o relatorio aborta a agonia e solta o ceu)
				// Um pedido de DESTRUICAO mais fraco e mais curto, direto no funil do servidor (em jogo quem pede este ceu sao a explosao,
				// os estagios da morte lenta e o admin que force o tipo `Destruicao` pelo nome): entre dois ceus de destruicao a guarda de
				// sempre continua valendo.
				_esperas = 0;
				Jandirus.Server.GameServer.Instance!.ForcarClima(cli.Zone, Jandirus.Core.World.TipoDeClima.Destruicao, 60, 0.2, "bancada do pedido 256");
				break;
			}

			case 73:
			{
				// TRES VOLTAS (1,8 s) antes de ler: se o pedido fraco passasse, o pacote dele teria chegado com folga.
				if (++_esperas < 3) { _passo = 73; return; }
				Jandirus.Core.World.ClimaForcado noCeu = cli.ClimaForcado;
				Conferir(PlanetaAgonizando(cli) && noCeu.Tipo == Jandirus.Core.World.TipoDeClima.Destruicao && noCeu.Duracao > 300,
					"(guarda) um pedido de destruicao mais fraco e mais curto NAO desfaz o ceu da destruicao em curso: entre dois ceus de destruicao o mais "
					+ $"forte continua vencendo (o que esta no ceu: {Jandirus.Core.World.Clima.Nome(noCeu.Tipo)}, com prazo de {noCeu.Duracao:0} s)");
				_esperas = 0;
				Apertar("Abort Planet Death");
				break;
			}

			case 74:
				if (PlanetaAgonizando(cli) && ++_esperas < 10) { _passo = 74; return; }
				// (5) FORA DOS PEDIDOS, so medido: a ordem inversa -- a destruicao primeiro (o aborto soltou o ceu), o "Clear Weather" depois.
				_esperas = 0;
				Apertar("Destroy This Planet");
				break;

			case 75:
			{
				Jandirus.Core.World.EstadoDoClima ceu = World.Instancia?.TempoQueFaz ?? default;
				if (!(PlanetaAgonizando(cli) && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Destruicao) && ++_esperas < 10) { _passo = 75; return; }
				Conferir(PlanetaAgonizando(cli) && ceu.Forcado && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Destruicao, "(montagem) a destruicao em curso, com o ceu dela (nenhum clima forcado antes)");
				_esperas = 0;
				Apertar(LimparOCeu);
				break;
			}

			case 76:
			{
				Jandirus.Core.World.EstadoDoClima ceu = World.Instancia?.TempoQueFaz ?? default;
				if (ceu.Tipo == Jandirus.Core.World.TipoDeClima.Destruicao && ++_esperas < 10) { _passo = 76; return; }
				Conferir(PlanetaAgonizando(cli) && ceu.Forcado && ceu.Tipo == Jandirus.Core.World.TipoDeClima.Limpo,
					"(medido, fora dos pedidos 255 e 256) com a destruicao EM CURSO, o \"Clear Weather\" do admin entra por cima do ceu dela: o planeta segue "
					+ $"agonizando de ceu limpo (agonizando: {PlanetaAgonizando(cli)}; o ceu: {Jandirus.Core.World.Clima.Nome(ceu.Tipo)})");
				_esperas = 0;
				Apertar("Abort Planet Death");
				break;
			}

			case 77:
				if (PlanetaAgonizando(cli) && ++_esperas < 10) { _passo = 77; return; }
				Conferir(!PlanetaAgonizando(cli), "(desmontagem) a ultima destruicao foi abortada: o planeta da bancada continua vivo");
				_parouOCeu = World.Instancia?.TempoQueFaz?.Forcado ?? false;
				break;

			// -------------------------------------------------------------- os comandos de admin no chat
			// (2026-11-26, o pedido 257) O dono: "permita q adm possa usar os verbs via comandos no chat ... todos os verbs atuais e
			// futuros ... o jogo vai auto completar ... os jogadores n sabem e n devem saber". Aqui o robo usa o chat de verdade: a
			// tecla da barra, as letras, as setas, o Tab e o Enter pelo teclado -- e um espiao no `SendVerbo` ve o que SAIU do cliente.
			// Depois tira o bit de admin do registro de verbs e repete: o chat de quem nao e admin tem de ser o de sempre. (O aviso
			// que so os outros admins leem precisa de mais de um cliente: `--comandosteste`.)
			case 78:
			{
				menu.Fechar();
				_mandados.Clear();
				_engole = false;
				GameClient.EspiaoDeVerbos = (cmd, arg) => { _mandados.Add((cmd, arg)); return !_engole; };
				List<string> problemas = ComandosDoChat.ProblemasDeTeste();
				int verbs = Verbos.Da(Verbos.Admin).Count(v => v.Acionar != null), comandos = ComandosDoChat.Visiveis().Count;
				Conferir(problemas.Count == 0 && comandos > verbs,
					"**TODO VERB DA LISTA DA ABA ADMIN TEM O SEU COMANDO**, nenhum nome de comando e de dois, e nenhum e o de um canal do chat "
					+ $"({verbs} verbs, {comandos} comandos; problemas: {string.Join("; ", problemas)})");
				Verbos.Registrar(new Verbo("Summon", Verbos.Admin, "(bancada) um verb novo, com o apelido de um comando que ja existe", () => { }));
				List<string> comOSummon = ComandosDoChat.ProblemasDeTeste();
				Verbos.Esquecer("Summon");
				Verbos.Registrar(new Verbo("S", Verbos.Admin, "(bancada) um verb novo, com o nome de um canal do chat", () => { }));
				List<string> comOS = ComandosDoChat.ProblemasDeTeste();
				Verbos.Esquecer("S");
				Conferir(comOSummon.Exists(p => p.Contains("\"Summon\"", StringComparison.Ordinal) && p.Contains("SEM comando", StringComparison.Ordinal))
						 && comOS.Exists(p => p.StartsWith("/s ", StringComparison.Ordinal) && p.Contains("canal", StringComparison.Ordinal)),
					"(defeito injetado: um verb novo chamado \"Summon\", que e um apelido do /bring, e outro chamado \"S\", que e o canal de fala) a regua REPROVA os dois, e diz qual "
					+ $"({string.Join("; ", comOSummon.Concat(comOS))})");
				// (a lista de contas sai do cliente, como na sessao em que o admin ainda nao abriu a aba: a primeira barra tem de pedi-la.
				// A resposta do servidor a devolve inteira.)
				cli.ContasDeTeste([], cli.ContasIlegiveis);
				Tecla(Key.Slash);
				break;
			}

			case 79:
			{
				Chat? chat = Chat.Instancia;
				Rect2? painel = chat?.PainelDasSugestoesDeTeste;
				Rect2 linha = chat?.LinhaDeDigitarDeTeste ?? default;
				bool aberta = chat != null && Chat.Digitando && chat.LinhaAbertaDeTeste && chat.RascunhoDeTeste == "/";
				Conferir(aberta && chat!.SugestoesDeTeste.Count == 8 && chat.SugestoesDeTeste[0].Linha == "/abortplanet" && chat.MarcadaDeTeste == 0,
					"**A BARRA ABRE A LINHA COM AS SUGESTOES**: a tecla \"/\" abre a linha de digitar ja com a barra, e o chat de quem e admin sugere os comandos -- oito, em ordem, a primeira marcada "
					+ $"(linha aberta: {aberta}; sugestoes: {string.Join(" ", chat?.SugestoesDeTeste.Select(s => s.Linha.Trim()) ?? [])})");
				Conferir(painel is { } p && p.Size.Y > 40 && p.End.Y <= linha.Position.Y + 0.5f && Math.Abs(p.Position.X - linha.Position.X) < 1.5f,
					$"o painel das sugestoes fica EM CIMA da linha de digitar, alinhado com ela e sem cobri-la (painel: {painel}; linha: {linha})");
				Conferir(_mandados.Count(m => m.Cmd == "admin_online") == 1,
					$"...e a lista de quem esta online e pedida ao servidor UMA vez, na primeira barra da linha (pedidos: {_mandados.Count(m => m.Cmd == "admin_online")})");
				Conferir(_mandados.Count(m => m.Cmd == "admin_contas") == 1 && cli.Contas.Count > 0,
					"...e a lista de CONTAS, que este cliente nao tinha, e pedida junto -- e chega "
					+ $"(pedidos: {_mandados.Count(m => m.Cmd == "admin_contas")}; contas: {cli.Contas.Count})");
				if (!aberta) { _passo = Relatorio; break; }
				chat!.EscreverDeTeste("/t");
				break;
			}

			case 80:
			{
				Chat chat = Chat.Instancia!;
				string nomes = string.Join("|", chat.SugestoesDeTeste.Select(s => s.Linha));
				Conferir(nomes == "/takerank |/takerankfrom |/takeskill |/timechamber |/tournament |/tournamentcancel|/tournamentschedule |/tournamentskip",
					$"**O CHAT COMPLETA O QUE JA FOI DIGITADO**: com \"/t\" na linha, as sugestoes sao os comandos que comecam com t ({nomes})");
				List<string> naTela = chat.TextosDasSugestoesDeTeste();
				Conferir(naTela.Count == 17 && naTela[0] == "/takerank <cargo>" && naTela[1] == ComandosDeAdmin.Achar("takerank")!.Descricao
						 && naTela[2] == "/takerankfrom <jogador> <cargo>" && naTela[^1] == "Tab completa  ·  setas escolhem",
					"O PAINEL DOS NOMES escreve cada comando com os argumentos dele ao lado, a explicacao, e embaixo o rodape das teclas "
					+ $"(na tela: {string.Join(" | ", naTela.Take(4))} ... {naTela.LastOrDefault()})");
				Fotografar("admin-comandos-nomes");
				// AS SETAS, pelo teclado de verdade: uma pra baixo, a MESMA SEGURADA (a repeticao) e uma pra cima -- param na segunda.
				Tecla(Key.Down);
				Tecla(Key.Down, segurada: true);
				Tecla(Key.Up);
				break;
			}

			case 81:
			{
				Chat chat = Chat.Instancia!;
				Conferir(chat.MarcadaDeTeste == 1,
					$"**AS SETAS ESCOLHEM, E A SETA SEGURADA ANDA DE NOVO**: uma pra baixo, a repeticao dela e uma pra cima deixam a SEGUNDA sugestao marcada (marcada: {chat.MarcadaDeTeste})");
				Conferir(chat.CaixaPintadaDeTeste == chat.MarcadaDeTeste,
					$"...e a sugestao marcada e a que esta PINTADA na tela, e so ela (pintada: {chat.CaixaPintadaDeTeste}; marcada: {chat.MarcadaDeTeste})");
				// O TAB aceita a marcada; o Tab SEGURADO (a repeticao) e engolido, e nao aceita a seguinte.
				Tecla(Key.Tab);
				Tecla(Key.Tab, segurada: true);
				break;
			}

			case 82:
			{
				Chat chat = Chat.Instancia!;
				string valores = string.Join("|", chat.SugestoesDeTeste.Select(s => s.Linha));
				Conferir(Chat.Digitando && chat.RascunhoDeTeste == "/takerankfrom ",
					"**O TAB COMPLETA**: o Tab poe a sugestao marcada na linha -- com o espaco do argumento, e a linha continua aberta; a repeticao do Tab segurado nao completa de novo "
					+ $"(na linha: \"{chat.RascunhoDeTeste}\")");
				Conferir(chat.MarcadaDeTeste == 0,
					$"...e a lista nova (a dos valores do argumento) comeca com a PRIMEIRA marcada, e nao na posicao em que as setas deixaram a de antes (marcada: {chat.MarcadaDeTeste})");
				Conferir(valores == $"/takerankfrom eu |/takerankfrom alvo |/takerankfrom {cli.LocalName} ",
					$"...e depois do nome do comando as sugestoes sao as do ARGUMENTO: quem esta online, com \"eu\" e \"alvo\" na frente ({valores})");
				if (!Chat.Digitando)
				{
					_passos.Add("  --     a linha de digitar fechou no meio das teclas: o resto do chat de admin NAO FOI TESTADO");
					_passo = Relatorio;
					break;
				}
				// AS LETRAS, pelo teclado de verdade: a linha volta pra "/t" e o robo digita "p" e o espaco.
				chat.EscreverDeTeste("/t");
				Tecla(Key.P, letra: 'p');
				Tecla(Key.Space, letra: ' ');
				break;
			}

			case 83:
			{
				Chat chat = Chat.Instancia!;
				string jogadores = string.Join("|", chat.SugestoesDeTeste.Select(s => s.Linha));
				Conferir(chat.RascunhoDeTeste == "/tp " && jogadores == $"/tp eu|/tp alvo|/tp {cli.LocalName}",
					"**DIGITAR NO TECLADO REFAZ AS SUGESTOES**: com \"/t\" na linha, as teclas \"p\" e espaco escrevem \"/tp \", e as sugestoes passam a ser quem esta online "
					+ $"(na linha: \"{chat.RascunhoDeTeste}\"; sugestoes: {jogadores})");
				string naTela = string.Join(" | ", chat.TextosDasSugestoesDeTeste());
				string esperado = string.Join(" | ", NaTelaDoTp(cli, "/tp <jogador>  --  Vai até um jogador.", "eu", "(você)", "alvo", "(quem está marcado)", "Tab completa  ·  setas escolhem"));
				Conferir(naTela == esperado,
					"**O PAINEL ESCREVE O USO DO COMANDO EM CIMA, E CADA JOGADOR COM A ZONA EM QUE ESTA**: \"eu\" e \"alvo\" dizem o que sao, e embaixo o rodape das teclas "
					+ $"(na tela: {naTela})");
				Fotografar("admin-comandos-jogadores");
				if (!Chat.Digitando)
				{
					_passos.Add("  --     a linha de digitar fechou no meio das letras: o resto do chat de admin NAO FOI TESTADO");
					_passo = Relatorio;
					break;
				}
				// O ENTER, pelo teclado de verdade, com "/sa" na linha e as sugestoes ("/saganow"...) na tela.
				_saidosAntes = Mandados().Count;
				_desconhecidosAntes = Iguais("comando desconhecido: /sa");
				chat.EscreverDeTeste("/sa");
				_sugeria = chat.SugestoesDeTeste.Count > 0;
				Tecla(Key.Enter);
				break;
			}

			case 84:
			{
				Chat chat = Chat.Instancia!;
				Conferir(_sugeria && Iguais("comando desconhecido: /sa") == _desconhecidosAntes + 1 && Mandados().Count == _saidosAntes && !Chat.Digitando && chat.SugestoesDeTeste.Count == 0
						 && chat.PainelDasSugestoesDeTeste == null,
					"**O ENTER MANDA O QUE ESTA ESCRITO, SEM COMPLETAR**: com \"/sa\" na linha e as sugestoes na tela (\"/saganow\"...), a tecla ENTER responde \"comando desconhecido: /sa\", "
					+ $"nenhum comando sai, e a linha e as sugestoes fecham (sugeria: {_sugeria}; mandados a mais: {Mandados().Count - _saidosAntes})");
				chat.DigitarEEnviarDeTeste("/s oi");
				_mandados.Clear();
				_respostasAntes = [Iguais($"{cli.LocalName} curado."), Iguais($"{cli.LocalName} voltou a forma base.") + Iguais($"{cli.LocalName} ja estava na forma base."), Iguais($"-- {cli.LocalName} --"), NoChat("[admin] Bills:")];
				chat.DigitarEEnviarDeTeste("/heal");
				chat.DigitarEEnviarDeTeste("/form base eu");
				chat.DigitarEEnviarDeTeste($"/assess {cli.LocalName}");
				chat.DigitarEEnviarDeTeste($"/assess #{cli.LocalId}");
				chat.DigitarEEnviarDeTeste("/billsestado");
				string saiu = string.Join("; ", Mandados().Select(m => $"{m.Cmd} [{m.Arg}]"));
				Conferir(saiu == $"admin_curar []; admin_forma [{cli.LocalId}|base]; admin_ficha [{cli.LocalId}]; admin_ficha [{cli.LocalId}]; admin_bills [estado]",
					"**O COMANDO DIGITADO VIRA O VERBO DO BOTAO**: \"/heal\", \"/form base eu\", \"/assess <o meu nome>\", \"/assess #<o meu id>\" e \"/billsestado\" (o verb \"Bills: Estado\", que nao tem linha "
					+ $"na tabela) mandam o `cmd` e o `arg` de sempre -- e o NOME digitado viaja como o ID de quem esta online ({saiu})");
				break;
			}

			case 85:
			{
				Chat chat = Chat.Instancia!;
				Conferir(TodasAsLinhasDoChat().Contains("oi") && Chat.LinhasDeTeste().Any(l => l.Canal == Protocol.Fala.Diz && l.Texto == "oi"),
					"(guarda) o \"/s oi\" de quem e admin continua sendo FALA: nenhum comando de admin toma o lugar de um canal do chat");
				int[] agora = [Iguais($"{cli.LocalName} curado."), Iguais($"{cli.LocalName} voltou a forma base.") + Iguais($"{cli.LocalName} ja estava na forma base."), Iguais($"-- {cli.LocalName} --"), NoChat("[admin] Bills:")];
				Conferir(_respostasAntes.Length == 4 && agora[0] == _respostasAntes[0] + 1 && agora[1] == _respostasAntes[1] + 1 && agora[2] == _respostasAntes[2] + 2 && agora[3] == _respostasAntes[3] + 1,
					"...e o servidor responde a cada um como responde ao botao: a cura, a forma base, a ficha duas vezes e o estado do Bills "
					+ $"(a mais no chat: {string.Join(", ", agora.Select((n, i) => n - (i < _respostasAntes.Length ? _respostasAntes[i] : 0)))})");

				// O QUE NAO DA PRA MANDAR E DITO AQUI, E NADA SAI: uma regua por recusa -- a linha digitada, a frase do chat, e nenhum verbo a
				// mais. Daqui ate o fim do passo seguinte o espiao ENGOLE: o que escapasse (o "/destroyplanet Namek") nao chega ao servidor.
				_engole = true;
				ComandoDeAdmin tp = ComandosDeAdmin.Achar("tp")!, tempo = ComandosDeAdmin.Achar("weather")!;
				(string Linha, string Resposta, string Regua)[] recusas =
				[
					("/tp", $"uso: {ComandosDoChat.Uso(tp)} -- {tp.Descricao}", "FALTA O JOGADOR (\"/tp\" sozinho mostra o uso e a explicacao)"),
					("/destroyplanet Namek", "/destroyplanet nao leva argumento (sobrou: Namek).", "SOBRA TEXTO (\"/destroyplanet Namek\" NAO destroi o planeta de quem digitou)"),
					("/weather Nevasca forte", $"/weather: 'forte' nao e numero. Uso: {ComandosDoChat.Uso(tempo)}", "O NUMERO QUE NAO E NUMERO (\"/weather Nevasca forte\")"),
					("/assess alvo", "marque alguem antes (duplo clique nele).", "\"ALVO\" SEM NINGUEM MARCADO"),
					("/assess Ninguem", "nao ha ninguem online chamado 'Ninguem'.", "O NOME QUE NAO E DE NINGUEM ONLINE"),
					("/assess 12", "nao ha ninguem online chamado '12' (pra um id, escreva #12).", "O NOME QUE PARECE NUMERO (o \"12\" nao e lido como id, e a frase ensina o \"#12\")"),
					("/assess #abc", "/assess: '#abc' nao e um id (escreva # e o numero).", "O ID MAL ESCRITO (\"#abc\")"),
					("/assess #0", "/assess: '#0' nao e um id (escreva # e o numero).", "O ID ZERO (\"#0\": o zero e \"quem usa\" pro servidor, e nao se escreve)"),
				];
				foreach ((string digitada, string resposta, string regua) in recusas)
				{
					int antes = Iguais(resposta), verbos = Mandados().Count;
					chat.DigitarEEnviarDeTeste(digitada);
					Conferir(Iguais(resposta) == antes + 1 && Mandados().Count == verbos,
						$"**RECUSADO AQUI, E NADA SAI** -- {regua}: o chat diz a frase dela e nenhum verbo sai do cliente (frases a mais: {Iguais(resposta) - antes}; verbos a mais: {Mandados().Count - verbos})");
				}
				Conferir(cli.AlvoId == 0, $"(guarda) as recusas foram digitadas com ninguem marcado (alvo: {cli.AlvoId})");
				// (so o pedido da RECUSA: a linha ja esta aberta e escrita quando a conta comeca)
				chat.AbrirDeTeste("/");
				chat.EscreverDeTeste("/assess Fantasma");
				int pedidosDaLista = _mandados.Count(m => m.Cmd == "admin_online");
				chat.EnviarDeTeste();
				Conferir(_mandados.Count(m => m.Cmd == "admin_online") == pedidosDaLista + 1,
					"...e o nome que nao e de ninguem PEDE A LISTA DE NOVO: quem entrou neste instante aparece na proxima "
					+ $"(pedidos a mais: {_mandados.Count(m => m.Cmd == "admin_online") - pedidosDaLista})");

				int saidos = Mandados().Count, listas = NoChat("comandos de admin ("), explicados = Iguais($"uso: {ComandosDoChat.Uso(tp)} -- {tp.Descricao}");
				int outros = Iguais("tambem se digita: /ir, /goto, /gototarget"), semComando = Iguais("nao ha comando de admin chamado 'xyz'.");
				chat.DigitarEEnviarDeTeste("/help");
				chat.DigitarEEnviarDeTeste("/help tp");
				chat.DigitarEEnviarDeTeste("/help xyz");
				Conferir(NoChat("comandos de admin (") == listas + 1 && Iguais($"uso: {ComandosDoChat.Uso(tp)} -- {tp.Descricao}") == explicados + 1 && Mandados().Count == saidos,
					"O `/help` lista os comandos (so os nomes) e o `/help tp` explica um -- o uso e a explicacao --, tudo aqui no cliente "
					+ $"(listas a mais: {NoChat("comandos de admin (") - listas}; verbos a mais: {Mandados().Count - saidos})");
				Conferir(Iguais("tambem se digita: /ir, /goto, /gototarget") == outros + 1, "...o `/help tp` diz tambem os OUTROS NOMES do comando (\"tambem se digita: /ir, /goto, /gototarget\")");
				Conferir(Iguais("nao ha comando de admin chamado 'xyz'.") == semComando + 1, "...e o `/help xyz` diz que nao ha comando com esse nome");
				break;
			}

			// QUEM ESTA ONLINE, DE MENTIRA: dois com o mesmo nome, um que se chama "eu", um que se chama "12" e um de nome com espaco.
			// Os ids nao sao de ninguem, e por isso o espiao ENGOLE tudo o que o cliente manda neste passo -- a pergunta e so o que SAI.
			case 86:
			{
				Chat chat = Chat.Instancia!;
				ComandoDeAdmin clima = ComandosDeAdmin.Achar("weather")!;
				_engole = true;
				_mandados.Clear();
				// A LISTA QUE CHEGA COM A LINHA ABERTA REFAZ AS SUGESTOES: entre uma e outra, ninguem tecla nada.
				chat.AbrirDeTeste("/");
				chat.EscreverDeTeste("/tp ");
				int antesDaLista = chat.SugestoesDeTeste.Count;
				cli.OnlineDeTeste(
				[
					new GameClient.OnlineInfo(901, "Gemeo", "Terra"), new GameClient.OnlineInfo(902, "Gemeo", "Zzyzx"),
					new GameClient.OnlineInfo(903, "eu", "Vegeta"), new GameClient.OnlineInfo(904, "12", "Terra"),
					new GameClient.OnlineInfo(905, "Son Goku", "Terra"), new GameClient.OnlineInfo(cli.LocalId, cli.LocalName, "Terra"),
				]);
				Conferir(antesDaLista == 3 && chat.SugestoesDeTeste.Count == 7,
					"**A LISTA QUE CHEGA COM A LINHA ABERTA REFAZ AS SUGESTOES**: com \"/tp \" na linha, a lista nova de quem esta online (seis, de mentira) aparece sem ninguem teclar nada "
					+ $"(sugestoes: {antesDaLista} -> {chat.SugestoesDeTeste.Count})");
				string todos = string.Join("|", chat.SugestoesDeTeste.Select(s => $"{s.Texto}={s.Detalhe}"));
				Conferir(todos == $"me=(você)|alvo=(quem está marcado)|Gemeo=Terra|eu=Vegeta|12=Terra|Son Goku=Terra|{cli.LocalName}=Terra",
					"**A SUGESTAO NAO MENTE SOBRE QUEM E**: o nome repetido aparece uma vez, e com um jogador chamado \"eu\" online a palavra sugerida pra quem digita e \"me\" -- o \"eu\" da lista e ELE, com a zona dele "
					+ $"({todos})");
				chat.EscreverDeTeste("/tp zzy");
				string peloLugar = string.Join("|", chat.SugestoesDeTeste.Select(s => $"{s.Linha}={s.Detalhe}"));
				Conferir(peloLugar == "/tp Gemeo=Zzyzx", $"...e o que se digita tambem procura na ZONA: \"/tp zzy\" acha quem esta em Zzyzx -- o Gemeo de la, e nao o da Terra ({peloLugar})");

				// ...e a lista de CONTAS tambem: uma conta nova (de mentira) chega com "/promote zzbancada" na linha. A de verdade volta em seguida.
				string Sugere(string linha) { chat.EscreverDeTeste(linha); return string.Join("|", chat.SugestoesDeTeste.Select(s => s.Linha)); }
				string semAConta = Sugere("/promote zzbancada");
				List<GameClient.ContaInfo> contasDeVerdade = cli.Contas;
				List<GameClient.ContaIlegivelInfo> ilegiveisDeVerdade = cli.ContasIlegiveis;
				cli.ContasDeTeste([.. contasDeVerdade, new GameClient.ContaInfo("zzbancada_conta", false, false, false, "")], ilegiveisDeVerdade);
				string comAConta = string.Join("|", chat.SugestoesDeTeste.Select(s => s.Linha));
				cli.ContasDeTeste(contasDeVerdade, ilegiveisDeVerdade);
				Conferir(semAConta == "" && comAConta == "/promote zzbancada_conta",
					$"...e a lista de CONTAS que chega com a linha aberta tambem: com \"/promote zzbancada\" na linha, a conta nova aparece sem ninguem teclar nada (antes: \"{semAConta}\"; depois: \"{comAConta}\")");

				// OS JEITOS DE DIZER UM JOGADOR, um por regua. O que sai e o ID -- e so sai pro espiao, que engole.
				const string DoisGemeos = "ha 2 jogadores chamados 'Gemeo' online -- use o id: #901, #902.";
				int gemeos = Iguais(DoisGemeos);
				chat.DigitarEEnviarDeTeste("/assess Gemeo");
				Conferir(Iguais(DoisGemeos) == gemeos + 1 && Mandados().Count == 0,
					"**DOIS ONLINE COM O MESMO NOME: O COMANDO NAO ESCOLHE**: \"/assess Gemeo\" nao sai do cliente, e o chat mostra o id de cada um "
					+ $"(frases a mais: {Iguais(DoisGemeos) - gemeos}; verbos: {Mandados().Count})");
				string Sai(params string[] linhas)
				{
					_mandados.Clear();
					foreach (string l in linhas) chat.DigitarEEnviarDeTeste(l);
					return string.Join("; ", Mandados().Select(m => $"{m.Cmd} [{m.Arg}]"));
				}
				string peloNome = Sai("/assess EU", "/assess 12"), peloId = Sai("/assess #12"), euMesmo = Sai("/assess me"), entreAspas = Sai("/giveskill \"Son Goku\" Kamehameha");
				cli.SendAlvo(cli.LocalId);
				string oMarcado = Sai("/assess alvo", "/assess target");
				cli.SendAlvo(0);
				Conferir(peloNome == "admin_ficha [903]; admin_ficha [904]",
					"**O NOME DE QUEM ESTA ONLINE GANHA DA PALAVRA E DO NUMERO**: com um jogador chamado \"eu\" e outro chamado \"12\" online, \"/assess EU\" e o id DELE e \"/assess 12\" e o id de quem se chama 12 "
					+ $"({peloNome})");
				Conferir(peloId == "admin_ficha [12]", $"O \"#\" E SEMPRE O ID: \"/assess #12\" manda o id 12, mesmo com um jogador chamado \"12\" online ({peloId})");
				Conferir(euMesmo == $"admin_ficha [{cli.LocalId}]", $"A PALAVRA QUE SOBROU CONTINUA VALENDO: com o \"eu\" tomado por um jogador, \"/assess me\" e quem digita ({euMesmo})");
				Conferir(entreAspas == "admin_skill_dar [905|Kamehameha]", $"O NOME ENTRE ASPAS, fora do fim da linha, vira o id dele: o \"/giveskill\" com \"Son Goku\" entre aspas ({entreAspas})");
				Conferir(oMarcado == $"admin_ficha [{cli.LocalId}]; admin_ficha [{cli.LocalId}]" && cli.AlvoId == 0,
					$"\"ALVO\" E QUEM ESTA MARCADO: com alguem marcado, \"/assess alvo\" e \"/assess target\" mandam o id dele ({oMarcado})");
				// O JOGADOR-OU-CONTA (o `/mute`): quem esta online vai pelo id, como em todo comando; o que nao e de ninguem online e o nome de uma conta.
				string calados = Sai("/mute eu", "/mute me", "/mute #7", "/mute conta_de_fora");
				int gemeosNoMute = Iguais(DoisGemeos);
				string caladoRepetido = Sai("/mute Gemeo");
				Conferir(calados == $"admin_calar [903]; admin_calar [{cli.LocalId}]; admin_calar [7]; admin_calar [conta_de_fora]" && caladoRepetido == "" && Iguais(DoisGemeos) == gemeosNoMute + 1,
					"O JOGADOR-OU-CONTA DO `/mute`: o nome de quem esta online, a palavra e o \"#id\" viajam como o ID; o que nao e de ninguem online viaja como o nome da conta; e dois com o mesmo nome, o comando nao escolhe "
					+ $"({calados}; com dois Gemeos: \"{caladoRepetido}\")");

				// CADA TIPO DE ARGUMENTO TEM A SUA LISTA (as do jogador e a de contas que chega ja passaram): uma regua por tipo.
				chat.AbrirDeTeste("/");
				string skill = MenuJogo.CatalogoPublico()?.Todas.Select(s => s.Nome).FirstOrDefault(n => n.Length > 0) ?? "", cargo = Jandirus.Core.Ranks.Cargos.Todos[0].Chave, conta = MinhaConta(cli)?.Conta ?? "";
				string forma = Sugere("/form ssj2"), climas = Sugere("/weather nev"), opcao = Sugere("/bills "), ajuda = Sugere("/help tp");
				string daSkill = Sugere("/giveskill me " + skill), doCargo = Sugere("/takerank " + cargo), daConta = Sugere("/promote " + conta), contaPeloNome = Sugere("/promote Gemeo");
				string doMute = Sugere("/mute "), contaNoMute = Sugere("/mute " + conta);
				Conferir(forma.Split('|')[0] == "/form ssj2 ", $"AS FORMAS: \"/form ssj2\" completa com o id da forma, e o espaco do jogador que pode vir depois ({forma})");
				Conferir(climas == "/weather Neve |/weather Nevasca ", $"OS CLIMAS: \"/weather nev\" traz a Neve e a Nevasca ({climas})");
				Conferir(opcao == "/bills estado|/bills avancar|/bills casa|/bills aclimatar|/bills reiniciar", $"AS OPCOES DO PROPRIO COMANDO: \"/bills \" traz as cinco acoes ({opcao})");
				Conferir(ajuda.Split('|')[0] == "/help tp", $"OS COMANDOS: o `/help` completa o nome de um comando ({ajuda})");
				Conferir(skill.Length > 0 && daSkill.Split('|')[0] == "/giveskill me " + skill, $"AS SKILLS: o nome de uma skill do catalogo, no segundo argumento ({daSkill})");
				Conferir(doCargo.Split('|')[0] == "/takerank " + cargo, $"OS CARGOS: a chave de um cargo ({doCargo})");
				Conferir(conta.Length > 0 && daConta.Split('|').Contains("/promote " + conta) && contaPeloNome == "/promote Gemeo",
					$"AS CONTAS: a conta do servidor e tambem o nome de quem esta online, que o servidor acha pelo personagem ({daConta}; {contaPeloNome})");
				Conferir(doMute.StartsWith("/mute me|/mute alvo|/mute Gemeo|/mute eu|", StringComparison.Ordinal) && contaNoMute.Split('|').Contains("/mute " + conta),
					$"O JOGADOR OU A CONTA: o `/mute` sugere as palavras, quem esta online e as contas do servidor ({doMute}; {contaNoMute})");
				string semValores = Sugere("/announce ") + Sugere("/weather Nevasca ");
				List<string> soOUso = chat.TextosDasSugestoesDeTeste();
				Conferir(semValores == "" && soOUso.Count == 1 && soOUso[0] == $"{ComandosDoChat.Uso(clima)}  --  {clima.Descricao}",
					"**ONDE NAO HA O QUE SUGERIR, O PAINEL FICA SO COM O USO**: depois de \"/announce \" (texto livre) e de \"/weather Nevasca \" (numero) nao ha sugestao nem rodape, "
					+ $"mas o uso e a explicacao do comando continuam em cima da linha (na tela: {string.Join(" | ", soOUso)})");

				// O VERB QUE NASCE DEPOIS (o "futuros" do pedido): registrado agora, ja se digita e ja se completa; apagado, diz que nao da.
				int acionou = 0;
				bool pode = false;
				Verbos.Registrar(new Verbo("Bancada Do Futuro", Verbos.Admin, "(bancada) um verb registrado agora", () => acionou++, () => pode));
				string completou = Sugere("/bancadado");
				const string NaoDa = "/bancadadofuturo: nao da agora.";
				int recusasDoVerb = Iguais(NaoDa);
				chat.DigitarEEnviarDeTeste("/bancadadofuturo");
				bool recusou = acionou == 0 && Iguais(NaoDa) == recusasDoVerb + 1;
				pode = true;
				chat.DigitarEEnviarDeTeste("/bancadadofuturo");
				Verbos.Esquecer("Bancada Do Futuro");
				Conferir(completou == "/bancadadofuturo" && recusou && acionou == 1,
					"**O VERB QUE NASCE DEPOIS JA SE DIGITA**: um verb registrado agora na lista de admin (\"Bancada Do Futuro\") ja e completado (\"/bancadado\") e roda o que o botao roda -- "
					+ $"e, com o botao apagado, o chat diz \"nao da agora\" e nada roda (completou: {completou}; recusou apagado: {recusou}; rodou: {acionou})");

				// O TETO DO FIO: acima de 256 letras o servidor leria um argumento VAZIO (`Protocol.MaxArgDeVerbo`), e a mensagem sumiria.
				int saidosDoPm = Mandados().Count;
				string comprido = $"/pm: o comando ficou comprido demais ({cli.LocalId.ToString().Length + 301} letras; cabem {Protocol.MaxArgDeVerbo}).";
				int compridos = Iguais(comprido);
				chat.DigitarEEnviarDeTeste("/pm me " + new string('a', 300));
				Conferir(Iguais(comprido) == compridos + 1 && Mandados().Count == saidosDoPm,
					$"O COMANDO QUE NAO CABE NO FIO E RECUSADO AQUI, com a conta das letras: o \"/pm\" de 300 letras nao sai (frases a mais: {Iguais(comprido) - compridos}; verbos a mais: {Mandados().Count - saidosDoPm})");

				// ...e a lista de verdade volta, com o espiao deixando passar de novo. O `/sagas` e o planeta de mentira sao do passo seguinte.
				_engole = false;
				_esperas = 0;
				_sagasAntes = LinhasDeSaga();
				cli.SendVerbo("admin_online");
				chat.DigitarEEnviarDeTeste("/sagas");
				_chaveDoMorto = Jandirus.Server.GameServer.Instance?.DestruirPlanetaDeMentira() ?? "";
				break;
			}

			case 87:
			{
				Chat chat = Chat.Instancia!;
				bool voltou = cli.Online.Count > 0 && cli.Online.All(o => o.Id < 901 || o.Id > 905), temSagas = cli.Escolhas is { Verbo: "admin_sagas", Itens.Count: > 0 };
				bool chegou = _chaveDoMorto.Length == 0 || cli.Mortos.Todos.Any(e => e.Chave == _chaveDoMorto);
				if (!(voltou && temSagas && chegou) && ++_esperas < 10) { _passo = 87; return; }
				Conferir(voltou, $"(desmontagem) a lista de verdade de quem esta online voltou ({string.Join(", ", cli.Online.Select(o => $"{o.Nome}#{o.Id}"))})");

				// COM A LINHA FECHADA O PAINEL NAO VOLTA: o clique fora fecha a linha e guarda o rascunho ("/tp "), e a lista de quem esta
				// online que chega depois nao reabre nada.
				chat.AbrirDeTeste("/");
				chat.EscreverDeTeste("/tp ");
				bool via = chat.PainelDasSugestoesDeTeste != null;
				chat.SoltarOFocoDeTeste();
				bool guardou = !Chat.Digitando && chat.RascunhoDeTeste == "/tp ";
				cli.OnlineDeTeste(cli.Online);
				Conferir(via && guardou && chat.SugestoesDeTeste.Count == 0 && chat.PainelDasSugestoesDeTeste == null,
					"**COM A LINHA FECHADA O PAINEL NAO VOLTA**: o clique fora fecha a linha com o \"/tp \" guardado, e a lista de quem esta online que chega depois nao reabre as sugestoes "
					+ $"(via: {via}; fechou e guardou: {guardou}; sugestoes: {chat.SugestoesDeTeste.Count})");

				List<string> ids = [.. (cli.Escolhas?.Itens ?? []).Select(i => i.Split('|')[0])];
				chat.AbrirDeTeste("/");
				chat.EscreverDeTeste("/saganow ");
				string sagas = string.Join("|", chat.SugestoesDeTeste.Select(s => s.Linha));
				Conferir(temSagas && LinhasDeSaga() == _sagasAntes + ids.Count && sagas == string.Join("|", ids.Take(8).Select(id => "/saganow " + id)),
					"AS SAGAS: o \"/sagas\" escreve no chat o pe de cada uma, e com a lista que ele traz o \"/saganow \" completa com o id de cada saga "
					+ $"({ids.Count} sagas; linhas a mais no chat: {LinhasDeSaga() - _sagasAntes}; sugestoes: {sagas})");

				if (_chaveDoMorto.Length == 0)
				{
					_passos.Add("  --     restaurar planeta pelo comando do chat: NAO TESTADO (rode hospedando: --host)");
					break;
				}
				string nomeDoMorto = MenuJogo.PlanetasDestruidos(cli.Mortos).FirstOrDefault(e => e.Chave == _chaveDoMorto)?.Nome ?? "";
				chat.EscreverDeTeste("/restoreplanet ");
				string mortos = string.Join("|", chat.SugestoesDeTeste.Select(s => $"{s.Linha}={s.Detalhe}"));
				Conferir(chegou && nomeDoMorto.Length > 0 && mortos.Split('|').Contains($"/restoreplanet {_chaveDoMorto}={nomeDoMorto}"),
					"OS PLANETAS MORTOS: com um planeta destruido na lista, o \"/restoreplanet \" sugere a CHAVE dele (o que o servidor le) e mostra o NOME (o que o admin reconhece) "
					+ $"(sugestoes: {mortos})");
				_esperas = 0;
				chat.DigitarEEnviarDeTeste("/restoreplanet " + _chaveDoMorto);
				break;
			}

			case 88:
			{
				Chat chat = Chat.Instancia!;
				if (_chaveDoMorto.Length > 0 && Jandirus.Server.GameServer.Instance is { } srv)
				{
					bool saiu = !cli.Mortos.Todos.Any(e => e.Chave == _chaveDoMorto);
					if (!saiu && ++_esperas < 10) { _passo = 88; return; }
					Conferir(saiu && !srv.PlanetaDeMentiraEstaMorto(),
						"**O COMANDO COM A CHAVE SUGERIDA RESTAURA O PLANETA** de onde o admin esta: o \"/restoreplanet <chave>\" tira o planeta da lista de mortos do servidor, e a do cliente esvazia "
						+ $"(saiu da lista do cliente: {saiu}; morto no servidor: {srv.PlanetaDeMentiraEstaMorto()})");
				}
				// O TAB SO COMPLETA COM O CURSOR NO FIM DA LINHA: aqui ele esta depois da barra.
				chat.AbrirDeTeste("/");
				chat.EscreverDeTeste("/tp ");
				chat.CursorDeTeste(1);
				Tecla(Key.Tab);
				break;
			}

			case 89:
			{
				Chat chat = Chat.Instancia!;
				Conferir(Chat.Digitando && chat.RascunhoDeTeste == "/tp " && chat.SugestoesDeTeste.Count == 3,
					"**O TAB SO COMPLETA COM O CURSOR NO FIM DA LINHA**: com o cursor logo depois da barra (quem voltou pra corrigir o comeco), o Tab nao troca a linha -- o que vem depois do cursor nao se perde "
					+ $"(na linha: \"{chat.RascunhoDeTeste}\")");
				// A SETA PRA CIMA, da primeira, da a volta e marca a ULTIMA.
				chat.CursorDeTeste(chat.RascunhoDeTeste.Length);
				Tecla(Key.Up);
				Tecla(Key.Tab);
				break;
			}

			case 90:
			{
				Chat chat = Chat.Instancia!;
				Conferir(chat.RascunhoDeTeste == $"/tp {cli.LocalName}",
					$"AS SETAS DAO A VOLTA: da primeira sugestao, a seta pra cima marca a ULTIMA, e o Tab a poe na linha (na linha: \"{chat.RascunhoDeTeste}\")");
				// ...e a seta pra baixo, da ultima, volta a primeira: tres sugestoes, tres setas.
				chat.EscreverDeTeste("/tp ");
				Tecla(Key.Down);
				Tecla(Key.Down);
				Tecla(Key.Down);
				Tecla(Key.Tab);
				break;
			}

			case 91:
			{
				Chat chat = Chat.Instancia!;
				Conferir(chat.RascunhoDeTeste == "/tp eu", $"...e da ultima, a seta pra baixo volta a PRIMEIRA: tres setas em tres sugestoes, e o Tab poe a primeira (na linha: \"{chat.RascunhoDeTeste}\")");
				Tecla(Key.Escape);
				break;
			}

			// A RAJADA DO REGISTRO DE VERBS: o `Habilidades.Montar` registra o catalogo inteiro de novo a cada skill ganha, um aviso por
			// verb. Com a linha FECHADA nada se refaz (nem no fim do quadro: a conta e do passo seguinte); com ela ABERTA, a rajada
			// inteira vira um refazer so, no fim do quadro.
			case 92:
			{
				Chat chat = Chat.Instancia!;
				// (o espiao engole ate as duas contas fecharem: a resposta do pedido da lista de quem esta online tambem refaria o painel)
				_engole = true;
				_refeitasFechada = Chat.Digitando ? -1 : chat.RefeitasDeTeste;
				Verbos.Registrar(new Verbo("Bancada Um", Verbos.Admin, "(bancada) a rajada, com a linha fechada", () => { }));
				Verbos.Esquecer("Bancada Um");
				break;
			}

			case 93:
			{
				Chat chat = Chat.Instancia!;
				Conferir(_refeitasFechada >= 0 && chat.RefeitasDeTeste == _refeitasFechada,
					$"**COM A LINHA FECHADA O REGISTRO DE VERBS NAO REFAZ NADA**: um verb registrado e esquecido com o chat fechado nao mexe nas sugestoes, nem no fim do quadro (refeitas: {chat.RefeitasDeTeste - _refeitasFechada})");
				chat.AbrirDeTeste("/");
				chat.EscreverDeTeste("/tp ");
				_refeitasAberta = chat.RefeitasDeTeste;
				foreach (string nome in new[] { "Bancada Um", "Bancada Dois", "Bancada Tres" })
					Verbos.Registrar(new Verbo(nome, Verbos.Admin, "(bancada) a rajada, com a linha aberta", () => { }));
				_adiou = chat.RefeitasDeTeste == _refeitasAberta;
				break;
			}

			// EM INGLES (o jogo tem a lingua inglesa: `Idioma`): a explicacao de cada comando, o nome de cada argumento e as frases que o
			// chat diz tem a sua linha no dicionario.
			case 94:
			{
				Chat chat = Chat.Instancia!;
				Conferir(_adiou && chat.RefeitasDeTeste == _refeitasAberta + 1,
					"**A RAJADA DE VERBS VIRA UM REFAZER SO**: com a linha aberta, tres verbs registrados de uma vez (como o catalogo que se refaz a cada skill ganha) nao refazem o painel na hora -- "
					+ $"ele e refeito UMA vez, no fim do quadro (adiou: {_adiou}; refeitas depois da rajada: {chat.RefeitasDeTeste - _refeitasAberta})");
				_engole = false;
				foreach (string nome in new[] { "Bancada Um", "Bancada Dois", "Bancada Tres" }) Verbos.Esquecer(nome);
				_linguaDeAntes = Idioma.Atual;
				Idioma.Aplicar(Idioma.Ingles);
				List<string> semIngles = [.. ComandosDoChat.Visiveis().Where(c => !c.DoVerb && Idioma.T(c.Descricao) == c.Descricao).Select(c => "/" + c.Nome)];
				List<string> argumentosSemIngles = [.. ComandosDeAdmin.Todos.SelectMany(c => c.Argumentos).Select(a => a.Opcional ? $"[{a.Nome}]" : $"<{a.Nome}>").Distinct()
					.Where(a => a is not ("<skill>" or "<saga>" or "<item>" or "<x>" or "<y>" or "<npc>") && Idioma.T(a) == a)];
				(string Pt, string En)[] frases =
				[
					("uso: /tp <player> -- " + ComandosDeAdmin.Achar("tp")!.Descricao, "usage: /tp <player> -- Goes to a player."),
					("/destroyplanet nao leva argumento (sobrou: Namek).", "/destroyplanet takes no argument (left over: Namek)."),
					("/weather: 'forte' nao e numero. Uso: /weather <weather> [strength]", "/weather: 'forte' is not a number. Usage: /weather <weather> [strength]"),
					("/assess: '#abc' nao e um id (escreva # e o numero).", "/assess: '#abc' is not an id (type # and the number)."),
					("ha 2 jogadores chamados 'Goku' online -- use o id: #3, #9.", "there are 2 players named 'Goku' online -- use the id: #3, #9."),
					("nao ha ninguem online chamado 'Ninguem'.", "there is nobody online named 'Ninguem'."),
					("nao ha ninguem online chamado '12' (pra um id, escreva #12).", "there is nobody online named '12' (for an id, type #12)."),
					("/billsestado: nao da agora.", "/billsestado: not available right now."),
					("/pm: o comando ficou comprido demais (300 letras; cabem 256).", "/pm: the command got too long (300 characters; 256 fit)."),
					("comandos de admin (84) -- digite / e o comeco do nome, e Tab completa:", "admin commands (84) -- type / and the start of the name, and Tab completes:"),
					("no lugar de um jogador: o nome dele, eu, alvo (quem esta marcado) ou #id.", "in place of a player: their name, me, target (whoever is targeted) or #id."),
					("nao ha comando de admin chamado 'xyz'.", "there is no admin command named 'xyz'."),
					("tambem se digita: /ir, /goto, /gototarget", "also typed as: /ir, /goto, /gototarget"),
					("Tab completa  ·  setas escolhem", "Tab completes  ·  arrows choose"),
					("[admin] CmdAna usou /tp Maria", "[admin] CmdAna used /tp Maria"),
				];
				List<string> erradas = [.. frases.Where(f => Idioma.T(f.Pt) != f.En).Select(f => $"\"{f.Pt}\" -> \"{Idioma.T(f.Pt)}\"")];
				string usoDoTp = ComandosDoChat.Uso(ComandosDeAdmin.Achar("tp")!), usoDoClima = ComandosDoChat.Uso(ComandosDeAdmin.Achar("weather")!);
				Conferir(semIngles.Count == 0 && argumentosSemIngles.Count == 0 && erradas.Count == 0 && usoDoTp == "/tp <player>" && usoDoClima == "/weather <weather> [strength]",
					"**EM INGLES**: a explicacao de cada comando da tabela, o nome de cada argumento (o uso sai \"/tp <player>\") e as frases do chat (o uso, as recusas, a ajuda, o rodape das sugestoes e o aviso dos admins) "
					+ $"tem a sua linha no dicionario (comandos sem ingles: {string.Join(", ", semIngles)}; argumentos: {string.Join(", ", argumentosSemIngles)}; frases: {string.Join("; ", erradas)}; usos: {usoDoTp}, {usoDoClima})");
				chat.EscreverDeTeste("/tp");
				string nomesEmIngles = string.Join(" | ", chat.TextosDasSugestoesDeTeste());
				Conferir(nomesEmIngles == "/tp <player> | Goes to a player. | Tab completes  ·  arrows choose",
					$"O PAINEL DOS NOMES EM INGLES: os argumentos ao lado do nome e a explicacao saem na lingua da tela (na tela: {nomesEmIngles})");
				chat.EscreverDeTeste("/tp ");
				break;
			}

			case 95:
			{
				Chat chat = Chat.Instancia!;
				string naTela = string.Join(" | ", chat.TextosDasSugestoesDeTeste());
				string esperado = string.Join(" | ", NaTelaDoTp(cli, "/tp <player>  --  Goes to a player.", "me", "(you)", "target", "(whoever is targeted)", "Tab completes  ·  arrows choose"));
				Conferir(Idioma.EmIngles && Chat.Digitando && naTela == esperado,
					"**O PAINEL EM INGLES**: o uso e a explicacao em cima (\"/tp <player>  --  Goes to a player.\"), e as palavras sugeridas pra quem digita e pra quem esta marcado sao \"me\" e \"target\" "
					+ $"(na tela: {naTela})");
				Fotografar("admin-comandos-en");
				Idioma.Aplicar(_linguaDeAntes ?? Idioma.Portugues);
				_linguaDeAntes = null;
				// O TAB ONDE NAO HA O QUE COMPLETAR: a linha de comando de um admin sem sugestao nenhuma. (E uma seta junto: essa nao e daqui.)
				chat.EscreverDeTeste("/announce ");
				_consumidasAntes = chat.TeclasConsumidasDeTeste;
				Tecla(Key.Tab);
				Tecla(Key.Up);
				break;
			}

			case 96:
			{
				Chat chat = Chat.Instancia!;
				Conferir(chat.TeclasConsumidasDeTeste == _consumidasAntes + 1 && Chat.Digitando && chat.RascunhoDeTeste == "/announce ",
					"**O TAB NAO SAI DO CAMPO NA LINHA DE COMANDO DE UM ADMIN**, mesmo sem sugestao nenhuma (\"/announce \"): a tecla e engolida, e nao vai pro foco da interface -- que tiraria o foco do campo e fecharia a linha; a seta, que ali nao escolhe nada, segue pro campo "
					+ $"(teclas consumidas a mais: {chat.TeclasConsumidasDeTeste - _consumidasAntes}; linha aberta: {Chat.Digitando}; na linha: \"{chat.RascunhoDeTeste}\")");
				// ...e so nela: na frase comum o Tab e o de sempre.
				chat.AbrirDeTeste("");
				chat.EscreverDeTeste("oi");
				_consumidasAntes = chat.TeclasConsumidasDeTeste;
				Tecla(Key.Tab);
				break;
			}

			// O CHAT DE QUEM NAO E ADMIN. O bit sai do registro de verbs (e o que o cliente de um jogador comum tem), e tudo acontece
			// num passo so: a ficha lenta que chegasse no meio devolveria o bit.
			case 97:
			{
				Chat chat = Chat.Instancia!;
				Conferir(chat.TeclasConsumidasDeTeste == _consumidasAntes,
					$"...e so nela: com uma frase comum na linha (\"oi\") o Tab e o de sempre -- as sugestoes nao o consomem (teclas consumidas a mais: {chat.TeclasConsumidasDeTeste - _consumidasAntes})");
				_mandados.Clear();
				// (o espiao engole ate o robo devolver o bit: o cliente so o perdeu AQUI, e pro servidor a conta continua admin)
				_engole = true;
				Verbos.DefinirAdmin(false);
				_tireiOAdmin = true;
				chat.AbrirDeTeste("/");
				bool semNada = Chat.Digitando && chat.SugestoesDeTeste.Count == 0 && chat.PainelDasSugestoesDeTeste == null;
				chat.EscreverDeTeste("/t");
				semNada &= chat.SugestoesDeTeste.Count == 0 && chat.PainelDasSugestoesDeTeste == null && ComandosDoChat.Visiveis().Count == 0;
				chat.EscreverDeTeste("/tp ");
				semNada &= chat.SugestoesDeTeste.Count == 0 && chat.PainelDasSugestoesDeTeste == null;
				chat.EscreverDeTeste("/t");
				Conferir(semNada, "**QUEM NAO E ADMIN NAO VE SUGESTAO NENHUMA**: com a barra, com \"/t\" e com \"/tp \" na linha, o painel das sugestoes nao aparece -- nem o uso do comando: o chat e o de sempre");
				break;
			}

			case 98:
			{
				Chat chat = Chat.Instancia!;
				Conferir(!Verbos.SouAdmin && Chat.Digitando && chat.PainelDasSugestoesDeTeste == null, "(montagem da foto) o cliente continua sem o bit de admin, com \"/t\" na linha e nenhum painel");
				Fotografar("admin-comandos-jogador-comum");
				chat.EnviarDeTeste();
				string[] tentativas = ["/tp " + cli.LocalName, "/heal", "/help", "/gototarget " + cli.LocalName, "/billsestado", "/destroyplanet"];
				var respondeuOutraCoisa = new List<string>();
				foreach (string tentativa in tentativas)
				{
					string resposta = "comando desconhecido: " + tentativa.Split(' ')[0];
					int antes = Iguais(resposta), linhas = TodasAsLinhasDoChat().Count;
					chat.DigitarEEnviarDeTeste(tentativa);
					if (Iguais(resposta) != antes + 1 || TodasAsLinhasDoChat().Count != linhas + 1) respondeuOutraCoisa.Add(tentativa);
				}
				List<string> atendidos = [.. ComandosDeAdmin.Todos.SelectMany(c => c.Nomes).Where(n => ComandosDoChat.Executar("/" + n))];
				Conferir(Iguais("comando desconhecido: /t") >= 1 && respondeuOutraCoisa.Count == 0 && atendidos.Count == 0 && _mandados.Count == 0 && !PlanetaAgonizando(cli),
					"**PRA QUEM NAO E ADMIN OS COMANDOS NAO EXISTEM**: \"/tp\", \"/heal\", \"/help\", o apelido de um verb e o \"/destroyplanet\" respondem \"comando desconhecido\" -- uma linha so, como qualquer palavra inventada --, "
					+ "nenhum nome da tabela e atendido, e NENHUM pacote sai do cliente -- nem o pedido da lista de quem esta online "
					+ $"(responderam outra coisa: {string.Join(", ", respondeuOutraCoisa)}; atendidos: {atendidos.Count}; pacotes: {_mandados.Count})");
				// ...e o Tab de quem nao e admin, com uma barra na linha, e o de sempre.
				chat.AbrirDeTeste("/");
				chat.EscreverDeTeste("/t");
				_consumidasAntes = chat.TeclasConsumidasDeTeste;
				Tecla(Key.Tab);
				break;
			}

			case 99:
			{
				Chat chat = Chat.Instancia!;
				Conferir(chat.TeclasConsumidasDeTeste == _consumidasAntes && _mandados.Count == 0,
					"...e o TAB de quem nao e admin, com \"/t\" na linha, e o de sempre: as sugestoes nao o consomem e nada sai do cliente "
					+ $"(teclas consumidas a mais: {chat.TeclasConsumidasDeTeste - _consumidasAntes}; pacotes: {_mandados.Count})");
				Verbos.DefinirAdmin(true);
				_tireiOAdmin = false;
				_engole = false;
				chat.AbrirDeTeste("/");
				break;
			}

			case 100:
			{
				Chat chat = Chat.Instancia!;
				_viaAsSugestoes = Chat.Digitando && chat.SugestoesDeTeste.Count == 8 && chat.PainelDasSugestoesDeTeste != null;
				Verbos.DefinirAdmin(false);
				_tireiOAdmin = true;
				break;
			}

			case 101:
			{
				Chat chat = Chat.Instancia!;
				bool sumiu = chat.SugestoesDeTeste.Count == 0 && chat.PainelDasSugestoesDeTeste == null;
				Verbos.DefinirAdmin(true);
				_tireiOAdmin = false;
				Conferir(_viaAsSugestoes && sumiu,
					"**QUEM DEIXA DE SER ADMIN COM A LINHA ABERTA DEIXA DE VER**: as oito sugestoes estavam na tela (a linha aberta com a barra), e somem no quadro em que o bit sai "
					+ $"(via: {_viaAsSugestoes}; sumiu: {sumiu})");
				Tecla(Key.Escape);
				break;
			}

			case 102:
				Conferir(!Chat.Digitando && Chat.Instancia?.PainelDasSugestoesDeTeste == null && Verbos.SouAdmin,
					"(desmontagem) o ESC fecha a linha e as sugestoes, e o bit de admin esta de volta no registro de verbs");
				GameClient.EspiaoDeVerbos = null;
				break;

			// -------------------------------------------------------------- as ferramentas de teste
			// (2026-11-26, o pedido 257) O dono: "faca todas as opcoes de debug q sao bons ao qual adms tenham pra testar tudo do jogo e
			// editar oq quiser". Os quatro verbs sem digitacao na lista da aba, e as ferramentas de argumento pelo chat de verdade: o
			// que sai do cliente, o que o servidor responde e o que o cliente passa a ter. (As regras de cada uma, as recusas e o que o
			// alvo le: `--ferramentasteste`.)
			case 103:
				menu.Abrir();
				menu.IrPara(Verbos.Admin);
				break;

			case 104:
			{
				// AS FERRAMENTAS SEM DIGITACAO: cada botao na lista da aba, aceso, no cartao do tema dele
				foreach ((string nome, string tema) in new[] { (ModoDeus, "Corpo do alvo"), ("Revive Everyone", "Corpo do alvo"), ("Delete Target NPC", "Mundo e servidor"), ("Delete Admin NPCs", "Mundo e servidor") })
				{
					Button? botao = BotaoDoVerb(menu, nome);
					string onde = botao == null ? "(nao esta na lista)" : GrupoDoCartao(CartaoDoVerb(botao));
					Conferir(botao is { Disabled: false } && onde == tema, $"**O BOTAO \"{nome}\" ESTA NA LISTA DA ABA ADMIN**, aceso, no cartao \"{tema}\" (esta em: {onde})");
				}
				Button? deus = BotaoDoVerb(menu, ModoDeus);
				if (deus != null) RolarAte((Control?)CartaoDoVerb(deus) ?? deus);
				_deusAntes = NoChat($"[admin] {cli.LocalName} esta no modo deus:");
				Conferir(Apertar(ModoDeus), "(montagem) o \"God Mode\" foi apertado, com ninguem marcado");
				break;
			}

			case 105:
			{
				Chat chat = Chat.Instancia!;
				Conferir(NoChat($"[admin] {cli.LocalName} esta no modo deus:") == _deusAntes + 1,
					"**O BOTAO \"God Mode\" LIGA O MODO DEUS DE QUEM O APERTA** (com ninguem marcado): o servidor responde que o corpo esta no modo deus "
					+ $"(linhas a mais: {NoChat($"[admin] {cli.LocalName} esta no modo deus:") - _deusAntes})");
				Fotografar("admin-caixa-de-ferramentas-verbs");
				menu.Fechar();
				_saiuDoDeusAntes = Iguais($"[admin] {cli.LocalName} saiu do modo deus.");
				_respostasAntes = [NoChat($"[admin] {cli.LocalName}: BP = "), NoChat(" zeni."), NoChat($"[admin] {cli.LocalName} recebeu 2x "), NoChat("[admin] moldes que o /npc cria ("),
								   NoChat("[admin] ceu adiantado pras 12h deste planeta: ")];
				_zeniAntes = cli.Zeni;
				_senzuAntes = cli.Mochila.Quantos("Senzu");
				GameClient.EspiaoDeVerbos = (cmd, arg) => { _mandados.Add((cmd, arg)); return !_engole; };
				// OS OUTROS TRES BOTOES, pelo que SAI do cliente (o espiao engole: o efeito de cada um e da `--ferramentasteste`)
				_engole = true;
				foreach ((string nome, string verbo) in new[] { ("Revive Everyone", "admin_reviver_todos []"), ("Delete Target NPC", "admin_npc_apagar [0]"), ("Delete Admin NPCs", "admin_npcs_apagar []") })
				{
					_mandados.Clear();
					bool apertou = Apertar(nome);
					string doBotao = string.Join("; ", Mandados().Select(m => $"{m.Cmd} [{m.Arg}]"));
					Conferir(apertou && doBotao == verbo, $"**O BOTAO \"{nome}\" MANDA O VERBO DELE** ({verbo}), com ninguem marcado (saiu: {doBotao})");
				}
				_mandados.Clear();
				_engole = false;
				foreach (string linha in new[] { "/god", "/get bp", "/zeni 250", "/giveitem senzu 2 eu", "/npc", "/settime 12" }) chat.DigitarEEnviarDeTeste(linha);
				break;
			}

			case 106:
			{
				Chat chat = Chat.Instancia!;
				string saiu = string.Join("; ", Mandados().Select(m => $"{m.Cmd} [{m.Arg}]"));
				Conferir(saiu == $"admin_deus []; admin_ver [0|bp]; admin_zeni [0|250]; admin_item_dar [{cli.LocalId}|senzu|2]; admin_npc []; admin_hora [12]",
					"**AS FERRAMENTAS DIGITADAS VIRAM O VERBO DE CADA UMA**: \"/god\", \"/get bp\", \"/zeni 250\", \"/giveitem senzu 2 eu\", \"/npc\" e \"/settime 12\" mandam o `cmd` e o `arg` que o servidor "
					+ $"espera -- o jogador por ultimo na linha e primeiro no fio, e o \"eu\" como o meu id ({saiu})");
				int[] agora = [NoChat($"[admin] {cli.LocalName}: BP = "), NoChat(" zeni."), NoChat($"[admin] {cli.LocalName} recebeu 2x "), NoChat("[admin] moldes que o /npc cria ("),
							   NoChat("[admin] ceu adiantado pras 12h deste planeta: ")];
				Conferir(Iguais($"[admin] {cli.LocalName} saiu do modo deus.") == _saiuDoDeusAntes + 1 && _respostasAntes.Length == 5 && agora.Select((n, i) => n - _respostasAntes[i]).All(n => n == 1),
					"...e o servidor responde a cada uma: o modo deus desligado, o BP lido, o zeni, os dois Senzu, a lista de moldes e o ceu adiantado "
					+ $"(saiu do modo deus: {Iguais($"[admin] {cli.LocalName} saiu do modo deus.") - _saiuDoDeusAntes}; a mais no chat: "
					+ $"{string.Join(", ", agora.Select((n, i) => n - (i < _respostasAntes.Length ? _respostasAntes[i] : 0)))})");
				Conferir(cli.Zeni.Equals(_zeniAntes + 250) && cli.Mochila.Quantos("Senzu") == _senzuAntes + 2,
					"**...E O CLIENTE PASSA A TER O QUE GANHOU**: a carteira com 250 zeni a mais e a mochila com dois Senzu a mais "
					+ $"(zeni {_zeniAntes:0} -> {cli.Zeni:0}; Senzu {_senzuAntes} -> {cli.Mochila.Quantos("Senzu")})");
				chat.AbrirDeTeste("/");
				chat.EscreverDeTeste("/set ");
				break;
			}

			case 107:
			{
				Chat chat = Chat.Instancia!;
				string campos = string.Join("|", chat.SugestoesDeTeste.Select(s => s.Linha));
				List<string> naTela = chat.TextosDasSugestoesDeTeste();
				ComandoDeAdmin doSet = ComandosDeAdmin.Achar("set")!;
				Conferir(Chat.Digitando && chat.SugestoesDeTeste.Count == 8 && campos.StartsWith("/set BP |/set BPMod |/set BPadd |", StringComparison.Ordinal)
						 && naTela.FirstOrDefault() == $"{ComandosDoChat.Uso(doSet)}  --  {doSet.Descricao}",
					"**O \"/set \" COMPLETA OS CAMPOS DA FICHA**, os de base na frente (o BP primeiro), com o uso do comando em cima "
					+ $"(sugestoes: {campos}; em cima: {naTela.FirstOrDefault()})");
				Fotografar("admin-caixa-de-ferramentas-campos");
				chat.EscreverDeTeste("/giveitem senz");
				break;
			}

			case 108:
			{
				Chat chat = Chat.Instancia!;
				Sugestao senzu = chat.SugestoesDeTeste.FirstOrDefault(s => s.Linha == "/giveitem Senzu ");
				string itens = string.Join("|", chat.SugestoesDeTeste.Select(s => $"{s.Linha}={s.Detalhe}"));
				Conferir(senzu.Linha == "/giveitem Senzu " && senzu.Detalhe == Idioma.T(Jandirus.Core.Items.CatalogoDeItens.Get("Senzu")!.Nome) && senzu.Detalhe.Length > 0,
					$"**O \"/giveitem\" COMPLETA OS ITENS**, pelo id e com o nome de cada um ao lado ({itens})");
				Fotografar("admin-caixa-de-ferramentas-itens");
				chat.EscreverDeTeste("/npc cid");
				string moldes = string.Join("|", chat.SugestoesDeTeste.Select(s => $"{s.Linha}={s.Detalhe}"));
				Conferir(cli.Escolhas is { Verbo: "admin_npc" } && chat.SugestoesDeTeste.Any(s => s.Linha == "/npc cidadao " && s.Detalhe.Length > 0),
					$"**O \"/npc\" COMPLETA OS MOLDES** que o servidor listou (o \"/npc\" sem nada de ha pouco), cada um com o nome ao lado ({moldes})");
				chat.EscreverDeTeste("/planet na");
				string lugares = string.Join("|", chat.SugestoesDeTeste.Select(s => s.Linha));
				Conferir(lugares == "/planet Namek ", $"**O \"/planet\" COMPLETA OS LUGARES**: \"/planet na\" traz Namek ({lugares})");
				chat.EscreverDeTeste("/get hp");
				string lidos = chat.SugestoesDeTeste.Select(s => s.Linha).FirstOrDefault() ?? "";
				chat.EscreverDeTeste("/set hp");
				bool oferece = chat.SugestoesDeTeste.Any(s => s.Linha == "/set HP ");
				Conferir(lidos == "/get HP " && !oferece,
					$"**O \"/get\" COMPLETA OS CAMPOS QUE SE LEEM** -- a vida entre eles, que o \"/set\" nao oferece (ela e travada) (/get hp: {lidos}; o /set oferece a vida: {oferece})");
				// EM INGLES o nome ao lado do item e do molde sai na lingua da tela (o Senzu e o cidadao tem linha no dicionario)
				string linguaDeAgora = Idioma.Atual;
				Idioma.Aplicar(Idioma.Ingles);
				chat.EscreverDeTeste("/giveitem senz");
				string itemEmIngles = chat.SugestoesDeTeste.FirstOrDefault(s => s.Linha == "/giveitem Senzu ").Detalhe ?? "";
				chat.EscreverDeTeste("/npc cid");
				string moldeEmIngles = chat.SugestoesDeTeste.FirstOrDefault(s => s.Linha == "/npc cidadao ").Detalhe ?? "";
				Idioma.Aplicar(linguaDeAgora);
				Conferir(itemEmIngles == "Senzu Bean", $"**EM INGLES O NOME AO LADO DO ITEM SAI EM INGLES**: o Senzu e \"Senzu Bean\" ({itemEmIngles})");
				Conferir(moldeEmIngles == "Citizen", $"**...E O DO MOLDE TAMBEM**: o cidadao e \"Citizen\" ({moldeEmIngles})");
				_respostasAntes = [NoChat(" (cidadao) ao seu lado."), Iguais("[admin] 2 NPC(s) de admin apagado(s).")];
				chat.DigitarEEnviarDeTeste("/npc cidadao 2");
				break;
			}

			case 109:
				Conferir(_respostasAntes.Length == 2 && NoChat(" (cidadao) ao seu lado.") == _respostasAntes[0] + 1 && TodasAsLinhasDoChat().Any(l => l.StartsWith("[admin] 2x ", StringComparison.Ordinal)),
					"**O \"/npc cidadao 2\" CRIA DOIS NPCs AO LADO DE QUEM DIGITA**: o servidor responde quantos nasceram "
					+ $"(respostas a mais: {NoChat(" (cidadao) ao seu lado.") - (_respostasAntes.Length == 2 ? _respostasAntes[0] : 0)})");
				break;

			case 110:
				Fotografar("admin-caixa-de-ferramentas-npc");
				Chat.Instancia!.DigitarEEnviarDeTeste("/delnpcs");
				break;

			case 111:
				Conferir(_respostasAntes.Length == 2 && Iguais("[admin] 2 NPC(s) de admin apagado(s).") == _respostasAntes[1] + 1,
					"**...E O \"/delnpcs\" OS APAGA**: o servidor responde que apagou os dois "
					+ $"(respostas a mais: {Iguais("[admin] 2 NPC(s) de admin apagado(s).") - (_respostasAntes.Length == 2 ? _respostasAntes[1] : 0)})");
				GameClient.EspiaoDeVerbos = null;
				break;

			// -------------------------------------------------------------- (2026-12-11, o pedido 373) o anuncio do admin no meio da tela
			// O dono: "faca com q announcement de adm apareca no meio da tela dos jogadores e nao so no chat, e no chat deve aparecer com uma cor
			// vermelha e bem grande o texto", o video "em loop ate a mensagem sair da tela", e "quando o audio terminar o anuncio termina tb".
			// Quatro anuncios pelos caminhos de producao: o "/announce" digitado no chat, o verbo do cartao "Aviso ao servidor" (o mesmo
			// `admin_anunciar`), outro "/announce" com o segundo ainda na tela, e o `anunciar` do terminal da VPS. O tempo e o do jogo: a vigia
			// (`VigiarOAnuncio`) soma o `delta` de cada quadro como a tela soma.
			case 112:
			{
				AnuncioNaTela? telaDoAnuncio = AnuncioNaTela.Instancia;
				Conferir(telaDoAnuncio != null && telaDoAnuncio.IsInsideTree() && telaDoAnuncio.Layer == 7 && telaDoAnuncio.Visible && !telaDoAnuncio.NaTela,
					"(montagem 373) a tela do anuncio do admin esta montada na camada 7, acesa, e fechada (a raiz apagada)");
				if (telaDoAnuncio == null) { _passo = Relatorio; break; }
				_acesosAntes = telaDoAnuncio.AcesosDeTeste;
				_esperas = 0;
				Chat.Instancia!.DigitarEEnviarDeTeste("/announce " + AnuncioUm);
				break;
			}

			case 113:
			{
				AnuncioNaTela telaDoAnuncio = AnuncioNaTela.Instancia!;
				if (telaDoAnuncio.AcesosDeTeste == _acesosAntes && ++_esperas < 10) { _passo = 113; return; }
				string esperadoUm = NoTomDoAnuncio(AnuncioUm);
				List<(Protocol.Fala Canal, string Texto)> linhasDoAnuncio = Chat.LinhasDeTeste();
				int noTomUm = linhasDoAnuncio.Count(linhaDoChat => linhaDoChat.Canal == Protocol.Fala.AnuncioDoAdmin && linhaDoChat.Texto == esperadoUm);
				int noSistemaUm = linhasDoAnuncio.Count(linhaDoChat => linhaDoChat.Canal == Protocol.Fala.Sistema && linhaDoChat.Texto == esperadoUm);
				Conferir(noTomUm == 1 && noSistemaUm == 0,
					"373a. **O ANUNCIO CHEGA NO TOM DELE**: o \"/announce\" digitado vira UMA linha no chat, no tom `Fala.AnuncioDoAdmin`, e nenhuma no "
					+ $"Sistema de antes (no tom: {noTomUm}; no Sistema: {noSistemaUm})");
				string formatadaDoAnuncio = Chat.FormatarDeTeste(Protocol.Fala.AnuncioDoAdmin, "x");
				Color vermelhoDoAnuncio = new(Chat.CorDoAnuncio);
				bool ehVermelho = vermelhoDoAnuncio.R >= 0.9f && vermelhoDoAnuncio.G <= 0.25f && vermelhoDoAnuncio.B <= 0.25f;
				Conferir(formatadaDoAnuncio.Contains($"[font_size={Chat.TamanhoDoAnuncio}][color=#{Chat.CorDoAnuncio}]") && ehVermelho
						 && Chat.TamanhoDoAnuncio >= 23,
					"373b. **NO CHAT, VERMELHO E BEM GRANDE**: a linha do anuncio sai no vermelho do pedido e numa letra de pelo menos uma vez e meia "
					+ $"a do chat (15) -- \"{formatadaDoAnuncio}\"");
				bool abasDoAnuncio = Chat.AbaMostraDeTeste("Sistema", Protocol.Fala.AnuncioDoAdmin) && Chat.AbaMostraDeTeste("Tudo", Protocol.Fala.AnuncioDoAdmin)
					&& !Chat.AbaMostraDeTeste("Fala", Protocol.Fala.AnuncioDoAdmin) && !Chat.AbaMostraDeTeste("RP", Protocol.Fala.AnuncioDoAdmin)
					&& !Chat.AbaMostraDeTeste("OOC", Protocol.Fala.AnuncioDoAdmin) && Chat.AbaMostraDeTeste("Sistema", Protocol.Fala.AvisoUrgente);
				Conferir(abasDoAnuncio,
					"373c. **NA ABA SISTEMA**: o anuncio mora na aba Sistema (e na Tudo), fora da Fala, da RP e da OOC -- e o aviso urgente, que divide "
					+ "com ele a lista dos avisos que acendem uma tela, continua nela");
				Label fraseDoAnuncio = telaDoAnuncio.FraseDeTeste;
				bool fraseVermelha = fraseDoAnuncio.GetThemeColor("font_color") == new Color(Chat.CorDoAnuncio)
									 && fraseDoAnuncio.GetThemeFontSize("font_size") == AnuncioNaTela.TamanhoDaLetra;
				Conferir(telaDoAnuncio.NaTela && telaDoAnuncio.Visible && telaDoAnuncio.TextoDesenhado == esperadoUm && fraseVermelha,
					"373d. **A TELA DO MEIO ABRE COM A FRASE**: a mesma linha do chat, no vermelho do anuncio e na letra grande; quem abre e a raiz, e a "
					+ $"camada continua acesa (aberta: {telaDoAnuncio.NaTela}; camada acesa: {telaDoAnuncio.Visible}; \"{telaDoAnuncio.TextoDesenhado}\"; "
					+ $"vermelha e grande: {fraseVermelha})");
				VideoStreamPlayer videoDoAnuncio = telaDoAnuncio.VideoDeTeste;
				AudioStreamPlayer somDoAnuncio = telaDoAnuncio.SomDeTeste;
				Conferir(videoDoAnuncio.IsPlaying() && videoDoAnuncio.Stream?.ResourcePath == AnuncioNaTela.CaminhoDoVideo && somDoAnuncio.Playing
						 && somDoAnuncio.Stream?.ResourcePath == AnuncioNaTela.CaminhoDoSom && somDoAnuncio.Bus.ToString() == "Master",
					"373e. **O VIDEO E O SOM TOCAM**: com a tela aberta tocam o video do dono (CkTlB85U.ogv) e o som do anuncio (ALERTA DE RESENHA.mp3, "
					+ $"no barramento Master) -- video: {videoDoAnuncio.IsPlaying()}, '{videoDoAnuncio.Stream?.ResourcePath}'; som: {somDoAnuncio.Playing}, "
					+ $"'{(somDoAnuncio.Stream?.ResourcePath ?? "(nao carregou: falta o import do Godot?)")}'");
				break;
			}

			case 114:
			{
				// UM PASSO DEPOIS DA ABERTURA: os conteineres arrumam as pecas no fim do quadro em que a tela abriu
				AnuncioNaTela telaDoAnuncio = AnuncioNaTela.Instancia!;
				Rect2 areaDaTela = telaDoAnuncio.GetViewport().GetVisibleRect();
				Rect2 areaDaFrase = telaDoAnuncio.FraseDeTeste.GetGlobalRect(), areaDoVideo = telaDoAnuncio.VideoDeTeste.GetGlobalRect();
				float meioX = areaDaTela.Position.X + areaDaTela.Size.X / 2, meioY = areaDaTela.Position.Y + areaDaTela.Size.Y / 2;
				bool arrumada = Math.Abs(areaDaFrase.GetCenter().X - meioX) <= 1 && Math.Abs(areaDoVideo.GetCenter().X - meioX) <= 1
					&& areaDaFrase.End.Y <= areaDoVideo.Position.Y && Math.Abs((areaDaFrase.Position.Y + areaDoVideo.End.Y) / 2 - meioY) <= 1
					&& Math.Abs(areaDoVideo.Size.Y - AnuncioNaTela.AlturaDoVideo) <= 0.5f
					&& Math.Abs(areaDoVideo.Size.X - AnuncioNaTela.AlturaDoVideo * 282f / 498f) <= 1;
				Conferir(telaDoAnuncio.NaTela && arrumada,
					"373f. **NO MEIO DA TELA, O VIDEO EMBAIXO DA FRASE**: a frase e o video centrados na largura, o video logo abaixo da frase, os dois "
					+ $"juntos no meio da altura, e o video em pe na proporcao do arquivo (tela {areaDaTela}; frase {areaDaFrase}; video {areaDoVideo})");
				var pecasDoAnuncio = new List<Control> { telaDoAnuncio.RaizDeTeste };
				pecasDoAnuncio.AddRange(telaDoAnuncio.RaizDeTeste.FindChildren("*", nameof(Control), true, false).OfType<Control>());
				int prendem = pecasDoAnuncio.Count(pecaDoAnuncio => pecaDoAnuncio.MouseFilter != Control.MouseFilterEnum.Ignore);
				Conferir(pecasDoAnuncio.Count >= 5 && prendem == 0,
					"373g. (guarda) **A TELA DO ANUNCIO NAO PRENDE O MOUSE**: a raiz (a tela inteira), os conteineres, a frase e o video deixam o clique "
					+ $"e a roda passarem pro jogo ({pecasDoAnuncio.Count} pecas; {prendem} prendem)");
				Fotografar("admin-anuncio-na-tela");
				_esperas = 0;
				break;
			}

			case 115:
			{
				AnuncioNaTela telaDoAnuncio = AnuncioNaTela.Instancia!;
				if (_fechouAos < 0 && ++_esperas < 20) { _passo = 115; return; }
				double comprimentoDoSom = telaDoAnuncio.SomDeTeste.Stream?.GetLength() ?? 0;
				Conferir(_fechouAos >= 0 && comprimentoDoSom > 5 && _abertoNoUltimoQuadro < comprimentoDoSom && comprimentoDoSom <= _fechouAos,
					"373h. **O ANUNCIO DURA O SOM**: a tela fecha no primeiro quadro em que o relogio do jogo, contado desde o quadro da abertura, "
					+ $"alcanca o comprimento do som (o som tem {comprimentoDoSom:0.000} s; aberta ate {_abertoNoUltimoQuadro:0.000} s; fechada aos "
					+ $"{_fechouAos:0.000} s)");
				Conferir(_voltasDoVideo >= 1 && !_videoParouAberto,
					"373i. **O VIDEO DA A VOLTA**: o video (uns 3,9 s) acaba antes do som e recomeca do inicio, sem parar, enquanto a tela esta aberta "
					+ $"({_voltasDoVideo} volta(s); parou com a tela aberta: {_videoParouAberto})");
				Conferir(_fechouAos >= 0 && !_videoNoFechar && !_somNoFechar,
					"373j. **A TELA FECHA E LEVA O VIDEO E O SOM**: no quadro em que ela fecha, o video e o som ja pararam "
					+ $"(fechou: {_fechouAos >= 0}; o video tocando: {_videoNoFechar}; o som tocando: {_somNoFechar})");
				// O SEGUNDO, pelo caminho do cartao "Aviso ao servidor" da aba Admin (o mesmo verbo)
				_acesosAntes = telaDoAnuncio.AcesosDeTeste;
				_esperas = 0;
				cli.SendVerbo("admin_anunciar", AnuncioDois);
				break;
			}

			case 116:
				// ...espera o segundo abrir (o terceiro sai no passo seguinte: com o segundo na tela ha pelo menos 0,6 s)
				if (AnuncioNaTela.Instancia!.AcesosDeTeste == _acesosAntes && ++_esperas < 10) { _passo = 116; return; }
				break;

			case 117:
				// O TERCEIRO, de novo pelo chat, com o segundo ainda na tela: ele RECOMECA a tela
				_acesosAntes = AnuncioNaTela.Instancia!.AcesosDeTeste;
				_esperas = 0;
				Chat.Instancia!.DigitarEEnviarDeTeste("/announce " + AnuncioTres);
				break;

			case 118:
				if (AnuncioNaTela.Instancia!.AcesosDeTeste == _acesosAntes && ++_esperas < 10) { _passo = 118; return; }
				_esperas = 0;
				break;

			case 119:
			{
				AnuncioNaTela telaDoAnuncio = AnuncioNaTela.Instancia!;
				if (_fechouAos < 0 && ++_esperas < 20) { _passo = 119; return; }
				double comprimentoDoSom = telaDoAnuncio.SomDeTeste.Stream?.GetLength() ?? 0;
				string esperadoDois = NoTomDoAnuncio(AnuncioDois), esperadoTres = NoTomDoAnuncio(AnuncioTres);
				bool emOrdem = _anunciosAbertos.Count >= 2 && _anunciosAbertos[^2] == esperadoDois && _anunciosAbertos[^1] == esperadoTres;
				Conferir(emOrdem && _fechouAos >= 0 && _abertoNoUltimoQuadro < comprimentoDoSom && comprimentoDoSom <= _fechouAos,
					"373k. **O ANUNCIO NOVO RECOMECA A TELA**: o segundo (pelo verbo do cartao \"Aviso ao servidor\") abre a tela, o terceiro chega com "
					+ "ele aberto e troca a frase, e a tela fica o som inteiro contado do terceiro (abertos por ultimo: "
					+ $"{string.Join(" | ", _anunciosAbertos.TakeLast(2))}; aberta ate {_abertoNoUltimoQuadro:0.000} s; fechada aos {_fechouAos:0.000} s)");
				// O QUARTO, pelo terminal da VPS (o `anunciar` do servidor dedicado), pela porta que o terminal chama
				_acesosAntes = telaDoAnuncio.AcesosDeTeste;
				_esperas = 0;
				Jandirus.Server.GameServer.Instance?.ExecutarDoTerminal("anunciar " + AnuncioDoTerminal, GetTree());
				break;
			}

			case 120:
			{
				AnuncioNaTela telaDoAnuncio = AnuncioNaTela.Instancia!;
				if (telaDoAnuncio.AcesosDeTeste == _acesosAntes && ++_esperas < 10) { _passo = 120; return; }
				string esperadoDoTerminal = NoTomDoAnuncio(AnuncioDoTerminal);
				int noTomDoTerminal = Chat.LinhasDeTeste().Count(linhaDoChat => linhaDoChat.Canal == Protocol.Fala.AnuncioDoAdmin
																			   && linhaDoChat.Texto == esperadoDoTerminal);
				bool abriuDoTerminal = telaDoAnuncio.AcesosDeTeste > _acesosAntes && _anunciosAbertos.Count > 0 && _anunciosAbertos[^1] == esperadoDoTerminal;
				Conferir(noTomDoTerminal == 1 && abriuDoTerminal,
					"373l. **O ANUNCIO DO TERMINAL TAMBEM**: o `anunciar` do terminal da VPS chega no tom do anuncio e abre a mesma tela "
					+ $"(no tom: {noTomDoTerminal}; abriu com a frase: {abriuDoTerminal})");
				_esperas = 0;
				break;
			}

			case 121:
				// ...e a bancada so acaba com a tela fechada: o relatorio (e a ultima foto da `dadminfoto`) sem o anuncio por cima
				if (_fechouAos < 0 && ++_esperas < 20) { _passo = 121; return; }
				break;

			// -------------------------------------------------------------- relatorio
			default:
				_acabou = true;
				menu.Fechar();
				if (Jandirus.Server.GameServer.Instance is { } servidorDoBatismo)
					servidorDoBatismo.BatismosSoNaMemoriaDeTeste = false;

				// O PALCO E O DEFEITO INJETADO NAO SOBREVIVEM A BANCADA, mesmo que um passo tenha quebrado
				// no meio do caminho.
				if (Jandirus.Server.GameServer.Instance is { } servidor)
				{
					servidor.RestauraSoOndeEstaDeTeste = false;
					servidor.FecharOPalcoDaListaDeAdmin();
					servidor.TirarAsContasIlegiveisDoPalco();
				}
				Jandirus.Server.AccountStore.IlegivelSomeDasListasDeTeste = false;
				if (_linguaDeAntes != null) Idioma.Aplicar(_linguaDeAntes);
				Jandirus.Server.AccountStore.CopiaSaudavelSaiComoContaDeTeste = false;
				Jandirus.Server.GameServer.LimpoRecusadoDeTeste = false;
				Jandirus.Server.GameServer.ClimaForcadoSeguraADestruicaoDeTeste = false;
				// (pedido 255) ...e o planeta da bancada nao fica agonizando, mesmo que um passo da destruicao tenha parado no meio
				if (PlanetaAgonizando(cli)) cli.SendVerbo("admin_abortar_morte");
				Jandirus.Server.GameServer.EscutaDeAvisos = null;
				// (pedido 257) ...e o chat volta a ser o de um admin, sem espiao no fio, sem verb de bancada na lista e sem alvo marcado
				GameClient.EspiaoDeVerbos = null;
				if (_tireiOAdmin) Verbos.DefinirAdmin(true);
				foreach (string nome in new[] { "Summon", "S", "Bancada Do Futuro", "Bancada Um", "Bancada Dois", "Bancada Tres" }) Verbos.Esquecer(nome);
				if (cli.AlvoId == cli.LocalId) cli.SendAlvo(0);
				if (_parouOCeu) cli.SendVerbo("admin_clima_natural");
				GD.Print("\n[admin] ===== BANCADA DE ADMIN =====");
				foreach (string l in _passos) GD.Print("[admin] " + l);
				GD.Print(_falhas.Count == 0
					? "[admin] ===== TUDO OK ====="
					: $"[admin] ===== {_falhas.Count} FALHA(S) =====\n[admin]   " + string.Join("\n[admin]   ", _falhas));
				break;
		}
	}

	/// <summary>
	/// O botao "restaurar" DESTE planeta no cartao da aba Admin. Achado pelo metadado da chave -- o texto e
	/// o mesmo em todas as linhas -- e so se estiver NA TELA (as paginas das outras abas continuam vivas e
	/// escondidas, e uma pagina remontada deixa a antiga pra ser liberada no fim do quadro).
	/// </summary>
	private static Button? BotaoDeRestaurar(MenuJogo menu, string chave)
	{
		if (menu.PaginaDeTeste(Verbos.Admin) is not { } pagina) return null;

		var fila = new Queue<Node>();
		fila.Enqueue(pagina);
		while (fila.Count > 0)
		{
			Node n = fila.Dequeue();
			if (n.IsQueuedForDeletion()) continue;
			if (n is Button b && b.IsVisibleInTree() && b.HasMeta("restaurar_planeta")
				&& b.GetMeta("restaurar_planeta").AsString() == chave)
				return b;
			foreach (Node filho in n.GetChildren()) fila.Enqueue(filho);
		}
		return null;
	}

	private static string Ilegiveis(GameClient cli) =>
		cli.ContasIlegiveis.Count == 0 ? "(nenhum)" : string.Join(", ", cli.ContasIlegiveis.Select(i => $"'{i.Arquivo}'{(i.Online ? " (online)" : "")}"));

	/// <summary>Os arquivos do palco na lista que o servidor mandou, na ordem em que vieram (a pasta de quem roda pode ter outros).</summary>
	private static List<GameClient.ContaIlegivelInfo> DoPalco(GameClient cli) =>
		[.. cli.ContasIlegiveis.Where(i => i.Arquivo.StartsWith(ArquivoDoPalco, StringComparison.Ordinal))];

	/// <summary>Ha um rotulo com este texto NA TELA da aba Admin? (a pagina remontada deixa a antiga pra ser liberada no fim do quadro)</summary>
	private static bool TemRotulo(MenuJogo menu, string texto)
	{
		if (menu.PaginaDeTeste(Verbos.Admin) is not { } pagina) return false;

		var fila = new Queue<Node>();
		fila.Enqueue(pagina);
		while (fila.Count > 0)
		{
			Node n = fila.Dequeue();
			if (n.IsQueuedForDeletion()) continue;
			if (n is Label l && l.IsVisibleInTree() && l.Text == texto) return true;
			foreach (Node filho in n.GetChildren()) fila.Enqueue(filho);
		}
		return false;
	}

	/// <summary>
	/// O QUE O CARTAO DE CONTAS DESENHOU PRO ARQUIVO QUE NAO ABRE: a linha marcada (achada pelo metadado -- o texto muda com a lingua),
	/// a nota logo abaixo dela, e quantos botoes de promover/rebaixar o cartao inteiro tem. So o que esta NA TELA: a pagina remontada
	/// deixa a antiga pra ser liberada no fim do quadro.
	/// </summary>
	private static (Label? Marcada, Label? Nota, int Botoes) LinhaDoIlegivel(MenuJogo menu, string arquivo)
	{
		if (menu.PaginaDeTeste(Verbos.Admin) is not { } pagina) return (null, null, 0);

		Label? marcada = null;
		var fila = new Queue<Node>();
		fila.Enqueue(pagina);
		while (fila.Count > 0 && marcada == null)
		{
			Node n = fila.Dequeue();
			if (n.IsQueuedForDeletion()) continue;
			if (n is Label l && l.IsVisibleInTree() && l.HasMeta("conta_ilegivel") && l.GetMeta("conta_ilegivel").AsString() == arquivo)
				marcada = l;
			foreach (Node filho in n.GetChildren()) fila.Enqueue(filho);
		}
		if (marcada?.GetParent() is not { } corpo) return (null, null, 0);

		Label? nota = marcada.GetIndex() + 1 < corpo.GetChildCount() ? corpo.GetChild(marcada.GetIndex() + 1) as Label : null;
		int botoes = 0;
		fila.Clear();
		fila.Enqueue(corpo);
		while (fila.Count > 0)
		{
			Node n = fila.Dequeue();
			if (n.IsQueuedForDeletion()) continue;
			if (n is Button { Text: "promover" or "rebaixar" } b && b.IsVisibleInTree()) botoes++;
			foreach (Node filho in n.GetChildren()) fila.Enqueue(filho);
		}
		return (marcada, nota, botoes);
	}

	/// <summary>
	/// Rola a aba ate o CARTAO de contas ficar no alto da pagina -- a foto do passo seguinte pega o cartao inteiro (o titulo, os
	/// arquivos marcados, as contas e a linha por nome), e nao so a primeira linha no pe da tela.
	/// </summary>
	private static void RolarAteOIlegivel(MenuJogo menu)
	{
		if (LinhaDoIlegivel(menu, ArquivoDoPalco).Marcada is not { } marcada) return;
		Control noAlto = marcada;
		for (Node? p = marcada.GetParent(); p != null; p = p.GetParent())
		{
			if (p is PanelContainer cartao && cartao.HasMeta("cartao") && noAlto == marcada) noAlto = cartao;
			if (p is ScrollContainer rolagem)
			{
				rolagem.ScrollVertical += (int)(noAlto.GetGlobalRect().Position.Y - rolagem.GetGlobalRect().Position.Y);
				return;
			}
		}
	}

	/// <summary>
	/// (pedido 250) AS LINHAS DE CONTA que o cartao desenhou pra esta conta: o rotulo da bolinha e do nome (as etiquetas vem depois).
	/// So o que esta NA TELA: a pagina remontada deixa a antiga pra ser liberada no fim do quadro.
	/// </summary>
	private static List<Label> RotulosDaConta(MenuJogo menu, string conta)
	{
		List<Label> achados = [];
		if (menu.PaginaDeTeste(Verbos.Admin) is not { } pagina) return achados;

		var fila = new Queue<Node>();
		fila.Enqueue(pagina);
		while (fila.Count > 0)
		{
			Node n = fila.Dequeue();
			if (n.IsQueuedForDeletion()) continue;
			if (n is Label l && l.IsVisibleInTree() && l.Text.Length > 2 && (l.Text[0] == '●' || l.Text[0] == '○')
				&& (l.Text[2..] == conta || l.Text[2..].StartsWith(conta + "   [", StringComparison.Ordinal)))
				achados.Add(l);
			foreach (Node filho in n.GetChildren()) fila.Enqueue(filho);
		}
		return achados;
	}

	/// <summary>(pedido 250) Rola a aba ate o cartao de contas ficar no alto da pagina, pela linha desta conta -- a foto e do passo seguinte.</summary>
	private static void RolarAteAConta(MenuJogo menu, string conta)
	{
		if (RotulosDaConta(menu, conta).FirstOrDefault() is not { } linha) return;
		Control noAlto = linha;
		for (Node? p = linha.GetParent(); p != null; p = p.GetParent())
		{
			if (p is PanelContainer cartao && cartao.HasMeta("cartao") && noAlto == linha) noAlto = cartao;
			if (p is ScrollContainer rolagem)
			{
				rolagem.ScrollVertical += (int)(noAlto.GetGlobalRect().Position.Y - rolagem.GetGlobalRect().Position.Y);
				return;
			}
		}
	}

	/// <summary>
	/// (2026-11-25, o pedido 253) O CARTAO "Clima deste planeta" que esta NA TELA, pelo titulo que todo cartao leva no metadado (a
	/// pagina remontada deixa a antiga pra ser liberada no fim do quadro).
	/// </summary>
	private static PanelContainer? CartaoDoClima(MenuJogo menu)
	{
		if (menu.PaginaDeTeste(Verbos.Admin) is not { } pagina) return null;

		var fila = new Queue<Node>();
		fila.Enqueue(pagina);
		while (fila.Count > 0)
		{
			Node n = fila.Dequeue();
			if (n.IsQueuedForDeletion()) continue;
			if (n is PanelContainer c && c.IsVisibleInTree() && c.HasMeta("titulo") && c.GetMeta("titulo").AsString() == "Clima deste planeta")
				return c;
			foreach (Node filho in n.GetChildren()) fila.Enqueue(filho);
		}
		return null;
	}

	/// <summary>(pedido 253) O que o admin aperta no cartao do clima: o seletor, a regua da forca e os dois botoes, pelo texto de cada um.</summary>
	private static (OptionButton? Escolha, HSlider? Forca, Button? Forcar, Button? Soltar) ControlesDoClima(MenuJogo menu)
	{
		if (CartaoDoClima(menu) is not { } cartao) return default;

		OptionButton? escolha = null;
		HSlider? forca = null;
		Button? forcar = null, soltar = null;
		var fila = new Queue<Node>();
		fila.Enqueue(cartao);
		while (fila.Count > 0)
		{
			Node n = fila.Dequeue();
			// (o seletor tambem e um `Button`: ele vem antes)
			if (n is OptionButton o) escolha ??= o;
			else if (n is HSlider r) forca ??= r;
			else if (n is Button { Text: "Forcar" } f) forcar ??= f;
			else if (n is Button { Text: "Voltar ao natural" } s) soltar ??= s;
			foreach (Node filho in n.GetChildren()) fila.Enqueue(filho);
		}
		return (escolha, forca, forcar, soltar);
	}

	/// <summary>(pedido 253) O item "ceu limpo" do seletor do clima, ou -1 se o seletor nao o oferece.</summary>
	private static int ItemDoCeuLimpo(OptionButton escolha)
	{
		string limpo = Jandirus.Core.World.Clima.Nome(Jandirus.Core.World.TipoDeClima.Limpo);
		for (int i = 0; i < escolha.ItemCount; i++)
			if (escolha.GetItemText(i).StartsWith(limpo, StringComparison.Ordinal)) return i;
		return -1;
	}

	/// <summary>
	/// (pedido 253) O GESTO DO ADMIN no cartao do clima: a regua da forca em 50%, "ceu limpo" no seletor, e o botao Forcar. Pelos
	/// sinais dos proprios controles -- o `Select` por codigo nao emite o `ItemSelected`, e por isso ele sai a mao.
	/// </summary>
	private static bool ForcarOCeuLimpoPeloCartao(MenuJogo menu)
	{
		(OptionButton? escolha, HSlider? forca, Button? forcar, _) = ControlesDoClima(menu);
		if (escolha == null || forca == null || forcar == null) return false;
		int oLimpo = ItemDoCeuLimpo(escolha);
		if (oLimpo < 0) return false;

		forca.Value = 50;
		escolha.Select(oLimpo);
		escolha.EmitSignal(OptionButton.SignalName.ItemSelected, oLimpo);
		forcar.EmitSignal(BaseButton.SignalName.Pressed);
		return true;
	}

	/// <summary>
	/// (2026-11-27, o pedido 260) O CARTAO "Nome deste planeta" da aba World que esta NA TELA, pelo titulo que todo cartao leva no metadado
	/// (a pagina remontada deixa a antiga pra ser liberada no fim do quadro).
	/// </summary>
	private static PanelContainer? CartaoDoNome(MenuJogo menu)
	{
		if (menu.PaginaDeTeste("World") is not { } pagina) return null;

		var fila = new Queue<Node>();
		fila.Enqueue(pagina);
		while (fila.Count > 0)
		{
			Node n = fila.Dequeue();
			if (n.IsQueuedForDeletion()) continue;
			if (n is PanelContainer c && c.IsVisibleInTree() && c.HasMeta("titulo") && c.GetMeta("titulo").AsString() == "Nome deste planeta")
				return c;
			foreach (Node filho in n.GetChildren()) fila.Enqueue(filho);
		}
		return null;
	}

	/// <summary>(o pedido 260) Tudo o que o cartao "Nome deste planeta" escreve: o texto de cada rotulo dele (o titulo, a linha do nome, as notas).</summary>
	private static List<string> TextosDoCartaoDoNome(MenuJogo menu)
	{
		List<string> textos = [];
		if (CartaoDoNome(menu) is not { } cartao) return textos;

		var fila = new Queue<Node>();
		fila.Enqueue(cartao);
		while (fila.Count > 0)
		{
			Node n = fila.Dequeue();
			if (n is Label { Text.Length: > 0 } rotulo) textos.Add(rotulo.Text);
			foreach (Node filho in n.GetChildren()) fila.Enqueue(filho);
		}
		return textos;
	}

	/// <summary>(pedido 253) Rola a aba ate o cartao do clima ficar no alto da pagina -- a foto e do passo seguinte.</summary>
	private static void RolarAteOClima(MenuJogo menu)
	{
		if (CartaoDoClima(menu) is { } cartao) RolarAte(cartao);
	}

	/// <summary>Rola a aba ate este controle ficar no alto da pagina.</summary>
	private static void RolarAte(Control noAlto)
	{
		for (Node? p = noAlto.GetParent(); p != null; p = p.GetParent())
			if (p is ScrollContainer rolagem)
			{
				rolagem.ScrollVertical += (int)(noAlto.GetGlobalRect().Position.Y - rolagem.GetGlobalRect().Position.Y);
				return;
			}
	}

	/// <summary>
	/// (2026-11-26, o pedido 257) Uma tecla, apertada e solta, pelo caminho do teclado de verdade. <paramref name="segurada"/> = a
	/// repeticao de quem segura a tecla (so o aperto, marcado como eco); <paramref name="letra"/> = o caractere que a tecla escreve.
	/// </summary>
	private static void Tecla(Key k, bool segurada = false, char letra = '\0')
	{
		Input.ParseInputEvent(new InputEventKey { Keycode = k, PhysicalKeycode = k, Unicode = letra, Pressed = true, Echo = segurada });
		if (!segurada) Input.ParseInputEvent(new InputEventKey { Keycode = k, PhysicalKeycode = k, Unicode = letra, Pressed = false });
	}

	/// <summary>
	/// (pedido 257) Todas as linhas que o chat recebeu desde a primeira vez que o robo perguntou, colhidas do historico pelo contador
	/// de linhas do chat (que nao tem teto). Ver <see cref="_linhasDoChat"/>.
	/// </summary>
	private List<string> TodasAsLinhasDoChat()
	{
		long total = Chat.TotalDeLinhasDeTeste;
		List<(Protocol.Fala Canal, string Texto)> historico = Chat.LinhasDeTeste();
		long novas = _linhasColhidas < 0 ? historico.Count : Math.Min(total - _linhasColhidas, historico.Count);
		_linhasDoChat.AddRange(historico.Skip(historico.Count - (int)novas).Select(l => l.Texto));
		_linhasColhidas = total;
		return _linhasDoChat;
	}

	/// <summary>(pedido 257) Quantas linhas do chat sao exatamente este texto.</summary>
	private int Iguais(string texto) => TodasAsLinhasDoChat().Count(l => l == texto);

	/// <summary>(pedido 257) Quantas linhas do chat trazem este pedaco.</summary>
	private int NoChat(string pedaco) => TodasAsLinhasDoChat().Count(l => l.Contains(pedaco, StringComparison.Ordinal));

	/// <summary>(pedido 257) Quantas linhas do chat sao o pe de uma saga, como o `/sagas` as escreve ("  saga freeza: ...").</summary>
	private int LinhasDeSaga() => TodasAsLinhasDoChat().Count(l => l.TrimStart().StartsWith("saga ", StringComparison.Ordinal));

	/// <summary>(pedido 257) O que saiu do cliente, sem as duas listas que o chat pede sozinho ao abrir a barra.</summary>
	private List<(string Cmd, string Arg)> Mandados() => [.. _mandados.Where(m => m.Cmd is not ("admin_online" or "admin_contas"))];

	/// <summary>
	/// (pedido 257) O que o painel das sugestoes tem de escrever com "/tp " na linha e so o robo online: o uso em cima, as duas
	/// palavras com o que sao, o robo com a zona dele (sem ela, se o servidor nao a disse) e o rodape.
	/// </summary>
	private static List<string> NaTelaDoTp(GameClient cli, string uso, string eu, string souEu, string alvo, string oMarcado, string rodape)
	{
		var textos = new List<string> { uso, eu, souEu, alvo, oMarcado, cli.LocalName };
		string zona = cli.Online.Find(o => o.Id == cli.LocalId).Onde ?? "";
		if (zona.Length > 0) textos.Add(zona);
		textos.Add(rodape);
		return textos;
	}

	/// <summary>(2026-11-25, o pedido 255) Aperta um verb da aba Admin pela ACAO dele -- o que o botao faz --, sem precisar do menu aberto.</summary>
	private static bool Apertar(string nome)
	{
		if (Verbos.Da(Verbos.Admin).FirstOrDefault(v => v.Nome == nome) is not { Acionar: { } acao }) return false;
		acao();
		return true;
	}

	/// <summary>(pedido 255) O planeta em que estou esta AGONIZANDO (o pavio da destruicao aceso), pelo que o cliente sabe.</summary>
	private static bool PlanetaAgonizando(GameClient cli) =>
		Jandirus.Core.World.ChaveDePlaneta.Da(cli.Zone) is { } chave && cli.IntensidadeDaAgonia(chave) > 0;

	/// <summary>(2026-11-25, o pedido 254) O botao de um verb na lista da aba Admin, pelo texto exato; so o que esta NA TELA.</summary>
	private static Button? BotaoDoVerb(MenuJogo menu, string nome)
	{
		if (menu.PaginaDeTeste(Verbos.Admin) is not { } pagina) return null;

		var fila = new Queue<Node>();
		fila.Enqueue(pagina);
		while (fila.Count > 0)
		{
			Node n = fila.Dequeue();
			if (n.IsQueuedForDeletion()) continue;
			if (n is Button b && b.IsVisibleInTree() && b.Text == nome) return b;
			foreach (Node filho in n.GetChildren()) fila.Enqueue(filho);
		}
		return null;
	}

	/// <summary>(pedido 254) O cartao de tema em que o botao de um verb esta: o painel que leva o metadado `grupo`.</summary>
	private static PanelContainer? CartaoDoVerb(Button b)
	{
		for (Node? p = b.GetParent(); p != null; p = p.GetParent())
			if (p is PanelContainer c && c.HasMeta("grupo")) return c;
		return null;
	}

	private static string GrupoDoCartao(PanelContainer? cartao) => cartao?.GetMeta("grupo").AsString() ?? "(nenhum)";

	/// <summary>
	/// (pedido 253) AS RESPOSTAS DO `admin_clima` entre o que o servidor avisou: a recusa e a do clima forcado. A escuta ouve TODO aviso
	/// do servidor enquanto esta ligada, e outro sistema pode falar no meio.
	/// </summary>
	private List<string> DoCeu() =>
		[.. _ouvidoDoCeu.Where(f => f.StartsWith("nao conheco o clima", StringComparison.Ordinal) || f.Contains(" por 20 min"))];

	private static string Ouvido(List<string> falas) =>
		falas.Count == 0 ? "(o servidor nao respondeu nada sobre o clima)" : string.Join(" | ", falas.Select(f => $"\"{f}\""));

	/// <summary>
	/// A FOTO DA TELA, pra quem roda com janela (`user://NOME.png`). Sem tela (`--headless`) nao ha o que fotografar, e o passo diz
	/// isso em vez de gravar uma imagem vazia.
	/// </summary>
	private void Fotografar(string nome)
	{
		Image? img = DisplayServer.GetName() == "headless" ? null : GetViewport()?.GetTexture()?.GetImage();
		if (img == null || img.IsEmpty()) { _passos.Add($"  --     foto {nome}: sem tela (rode com janela pra fotografar)"); return; }
		string caminho = ProjectSettings.GlobalizePath($"user://{nome}.png");
		Error erro = img.SavePng(caminho);
		_passos.Add($"  foto   {caminho}" + (erro == Error.Ok ? "" : $" ({erro})"));
	}

	/// <summary>
	/// A conta DESTA sessao, achada na lista pelo nome do personagem que estou jogando.
	///
	/// O cliente nunca guarda o nome da propria conta (ele so o digitou na tela de login, e quem
	/// o conhece dali em diante e o servidor). Achar pelo personagem e o que sobra -- e e o mesmo
	/// caminho que o admin faz de cabeca.
	/// </summary>
	private static GameClient.ContaInfo? MinhaConta(GameClient cli)
	{
		foreach (GameClient.ContaInfo a in cli.Contas)
			if (a.Personagens.Contains(cli.LocalName, StringComparison.OrdinalIgnoreCase)) return a;
		return null;
	}

	/// <summary>
	/// Uma skill que da pra comprar agora: uma ARVORE aberta a qualquer raca.
	///
	/// Arvore de proposito -- o gate do sistema e a arvore, nao a folha, e uma folha exigiria a
	/// arvore comprada antes. O que importa aqui e so provocar o recalculo de poderes.
	/// </summary>
	private static string? PrimeiraRaiz(GameClient cli)
	{
		Jandirus.Core.Skills.SkillCatalog? cat = MenuJogo.CatalogoPublico();
		if (cat == null) return null;
		foreach (string path in cat.ArvoresDeTodos)
			if (!cli.SkillsAprendidas.Contains(path)) return path;
		return null;
	}
}
