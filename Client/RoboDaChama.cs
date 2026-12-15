using Godot;
using Jandirus.Core.Forms;

namespace Jandirus.Client;

/// <summary>
/// A FOTO DA CHAMA (`--diagchama`) -- a metade que nenhuma prova de folha alcanca.
///
/// ============================ O PEDIDO DO DONO, LITERAL E MARCADO COMO EXTREMA IMPORTANCIA ============================
/// *"mudar o sprite da CARGA/AURA DE CARREGAMENTO DE KI e de KI ACIMA DE 100% da FORMA BASE (e das
/// formas q usam o mesmo sprite da base, como o MISTICO etc) para o sprite `Aura, Big.png`"*.
/// =====================================================================================================================
///
/// ============================ POR QUE A `--diagforma` NAO BASTAVA ============================
/// A bancada das formas ja confere, com quatro mil checagens, que a folha base **e** a `Aura, Big`,
/// que ela carrega, que todo quadro dela tem pixel, que o RGB dela e chapado e que o alfa dela e
/// identico ao da `AuraSSjBig`. Tudo isso e verdade sobre o ARQUIVO e sobre o UNIFORM.
///
/// Nada disso e um pixel na tela. A memoria desta casa ja tem o nome do buraco ("a bancada mede
/// INTENCAO"), e ele custou quatro defeitos visuais depois de quatro mil provas verdes: *uniform
/// escrito nao e pixel desenhado*, `Modulate` nao e tela, e "as duas telas concordam" fica verde com
/// as duas erradas igual.
///
/// Esta bancada RENDERIZA e mede o pixel. E ela nao julga a foto no olho.
/// ==============================================================================================
///
/// ============================ DUAS MEDIDAS, E A SEGUNDA E QUE DECIDE ============================
///   1. **AS FOTOS EM JOGO** (`chama-jogo-*.png`) -- o corpo do jogador, segurando C, na zona de
///      verdade. Elas sao o registro visual pro dono e trazem o NUMERO da diferenca, mas nao decidem
///      nada sozinhas: medido, o piso de ruido em jogo e **26%** do recorte (os raios da carga, a luz
///      do planeta, o clima), da mesma ordem do sinal. Uma prova erguida em cima disso ficaria verde
///      com a folha errada.
///   2. **O LABORATORIO** (`chama-lab-*.png`) -- a MESMA classe de producao (<see cref="SpriteDeAura"/>,
///      com o `Aura.gdshader` de verdade) desenhando numa <see cref="SubViewport"/> de fundo
///      transparente. Sem mundo, sem luz, sem raio: o ruido cai a ZERO e a diferenca medida e a da
///      ARTE. E ai a comparacao com a folha de ontem vira prova, e nao impressao.
/// ================================================================================================
///
/// ============================ E A PROVA QUE IMPORTA MAIS QUE "MUDOU" ============================
/// **A chama da base nao pode sair PRETA.** `Aura, Big.png` e `rgb(0,0,0)` em 100% dos pixels opacos
/// dela: o desenho mora no alfa e a cor vem da TINTA (o `tingir` do shader) -- sem ela, `c.rgb` e preto, e sai
/// uma silhueta preta em volta de 19 formas, com a bancada de folha VERDE.
///
/// Entao o laboratorio mede o BRILHO do que foi desenhado, e -- pra a medida valer -- desenha a mesma
/// folha com o uniform ERRADO de proposito (<see cref="SpriteDeAura.ForcarTintaDeTeste"/>) e
/// exige que ali o preto apareca. Uma medida que nao enxerga o desastre nao vale nada, e essa e a
/// unica maneira de saber que esta enxerga.
/// ================================================================================================
///
/// ============================ AS LINHAS DO PEDIDO, UMA A UMA ============================
///   1. a AURA/CARGA DA BASE      -- o corpo na base, com a chama acesa pela tecla C
///   2. o KI ACIMA DE 100%        -- o excesso, que so se distingue por `forca` e cadencia
///   3. uma forma que HERDA a base (o Mistico, que o dono citou pelo nome)
///   4. o CONTRA-EXEMPLO          -- quem NAO herda continua com a sua (o SSJ, e a divina quente -- que desde o
///                                   adendo 13 e a chama POR SHADER, e o laboratorio a desenha com a `ChamaDeAura`)
/// ========================================================================================
///
///     Godot --path . --host --rede 7904 --kiteste --bpteste 3000000 --horateste 0.5 --diagchama \
///           --position 1920,0 --resolution 1280x720 --raca Human --conta bancada_chama --nome Chama
///
/// `--kiteste` porque o Ki acima de 100% exige controle de Ki liberado -- sem ele o servidor recusa a
/// carga e as fases 2 e 3 nao teriam o que medir. `--horateste 0.5` crava meio-dia (a hora do mundo e
/// sorteada, e o registro visual de uma chama as tres da manha nao responde nada pra ninguem).
///
/// **PRECISA DE JANELA.** No `--headless` o `GetImage` volta vazio: ali as linhas de pixel saem como
/// **SEM MEDIDA**, num contador proprio, e nunca como "ok".
///
/// As fotos saem em `user://chama-*.png`.
///
/// ============================ E O PEDIDO 233 (2026-11-14) ============================
/// A chama de carga NAO PULSA mais e a cor individual sai MAIS VIVA, no mesmo tom -- as linhas 233a a 233z (o bloco "233)", la
/// embaixo): a conta da cor no Core, a forca e a cor do material paradas abaixo e acima de 100% de Ki com uma cor pessoal cravada pelo
/// palco, a cor de forma que nao muda, as CENAS que mostram a cor da aura do personagem (a furia, a cinematica do Mistico, a aura base
/// do Oozaru: o dono, *"Sim, levar"*) e a tira do antes e do depois (`chama-lab-233-3-antes-e-depois.png`).
/// =====================================================================================
///
/// ============================ E A AURA QUE SEGUE O KI (2026-12-11, o pedido 363) ============================
/// O dono: *"sincronize a cor da aura com a cor padrao dos ataques de ki do personagem"*, e escolheu *"Aura segue o ki"* -- as linhas
/// 363a1 a 363z (o bloco "363)", la embaixo, e a fase 16, logo depois de assentar e antes do palco do 233): as contas do Core, a ficha
/// que chega sem cor de aura, o ki trocado pelo `ca_cor` trocando a aura pelo fio, o servidor dizendo a mesma, e o ki da conta da
/// bancada devolvido no fim.
/// =====================================================================================
/// </summary>
public partial class RoboDaChama : Node
{
	private static GameClient? C => GameClient.Instance;

	private readonly List<string> _passos = [];
	private readonly List<string> _falhas = [];
	private readonly List<string> _semMedida = [];
	private int _verdes;

	private bool _acabou;
	private double _t, _vida;
	private int _passo;

	/// <summary>Depois disto ela desiste. O servidor pode ter recusado a carga.</summary>
	private const double Paciencia = 260;   // (2026-11-14) eram 180: as fases do pedido 233 somam uns 50 s (as janelas, as formas e a tira)

	/// <summary>
	/// O QUADRO DA FITA EM QUE TODA FOTO E TIRADA. Qualquer um serviria -- o que nao pode e variar
	/// entre os disparos do mesmo par. Ver <see cref="SpriteDeAura.QuadroDeTeste"/>.
	/// </summary>
	private const int QuadroDaFoto = 2;

	/// <summary>
	/// A FOLHA DE ONTEM -- a `colorablebigaura`, que era a base ate o dono pedir a troca.
	///
	/// Ela entra pelo <see cref="SpriteDeAura.DefinirFolha(string)"/> (o caminho CRU), que existe pra
	/// bancada e diz isso no proprio cabecalho: quem entra por ali perde o simbolo e responde pelo
	/// arquivo. E o unico jeito de desenhar o "antes" sem fazer o jogo mentir sobre a forma.
	/// </summary>
	private const string FolhaDeOntem = "res://Assets/Sprites/Auras/colorablebigaura.tres";

	/// <summary>A cor que o laboratorio manda pra chama -- a do Ki cru, que e a da base em jogo.</summary>
	private static Color CorDaBase => Aura.CorDoKiCru;

	private void Conferir(bool ok, string oque)
	{
		_passos.Add((ok ? "  ok   " : "  FALHA") + "  " + oque);
		if (ok) _verdes++; else _falhas.Add(oque);
	}

	private void NaoMediu(string oque)
	{
		_passos.Add("  --      SEM MEDIDA  " + oque);
		_semMedida.Add(oque);
	}

	private void Nota(string oque) => _passos.Add("  --     " + oque);

	public override void _Ready()
	{
		// ESTE MUNDO E MEU? Copiado do `RoboDeTrilha` e pelo mesmo motivo escrito la: com a porta
		// tomada o `--host` nao vira servidor nenhum e o cliente entra no mundo DE OUTRA SESSAO -- e
		// esta bancada segura a tecla C e troca a folha da aura do corpo. Ha outra sessao neste repo.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--host") >= 0
			&& Jandirus.Server.GameServer.Instance is { Running: false })
		{
			_acabou = true;
			GD.PrintErr("[chama] RECUSADO: subi com `--host` mas a porta ja estava tomada -- este mundo "
					  + "e de outra sessao. Nada foi forcado. Suba com `--rede <outra porta>`.");
		}
	}

	public override void _Process(double delta)
	{
		if (_acabou) return;
		if (C is not { Connected: true } cli || World.Instancia is not { } mundo) return;

		_vida += delta;
		if (_vida > Paciencia) { Nota($"acabou a paciencia ({Paciencia:0} s)"); Fechar(); return; }

		_t += delta;

		switch (_passo)
		{
			case 0: Assentar(cli); break;
			case 1: OLaboratorio(); break;
			case 2: SegurarOC(mundo, cli); break;
			case 3: AFotoEmJogo(mundo, cli); break;
			case 4: OKiAcimaDeCem(mundo, cli); break;
			case 5: AsFolhasDasFormas(mundo, cli); break;
			// (2026-11-14, o pedido 233) as fases novas, encaixadas entre as de sempre: 0 -> 10 -> 1 -> 2 -> 11 -> 3 -> 4 -> 12 -> 13 -> 15 -> 5 -> 14
			case 10: AsContasDaCorViva(); break;
			case 11: ACargaNaoPulsa(mundo, cli); break;
			case 12: OExcessoNaoPulsa(mundo, cli); break;
			case 13: AsFormasGuardamACor(mundo, cli); break;
			case 14: ATiraDoAntesEDoDepois(); break;
			case 15: AsCenasNaCorViva(mundo, cli); break;
			// (2026-12-11, o pedido 363) a fase da aura do ki, logo depois de assentar e antes do palco do 233: 0 -> 16 -> 10 -> 1 -> ...
			case 16: AAuraSegueOKi(mundo, cli); break;
			default: Fechar(); break;
		}
	}

	private void Virar(int proximo) { _passo = proximo; _t = 0; }

	private void Assentar(GameClient cli)
	{
		if (_t < 3) return;
		Nota($"de pe em `{cli.Zone.Name}`, id {cli.LocalId}.");
		Virar(16);   // (2026-12-11, o pedido 363) a fase da aura do ki vem antes de tudo (e volta pra 10 sozinha)
	}

	// =====================================================================
	// 1) O LABORATORIO -- a mesma classe, o mesmo shader, sem mundo em volta
	// =====================================================================
	/// <summary>
	/// ============================ POR QUE ISTO NAO E "TESTAR O TESTE" ============================
	/// Nao ha nada de laboratorio no que e medido: e o <see cref="SpriteDeAura"/> de producao, com o
	/// `Aura.gdshader` de producao, montando o `.tres` de producao e pintado pelo `Pintar` de
	/// producao. O que fica de fora e o CENARIO -- e o cenario e exatamente o ruido que impede a
	/// medida em jogo de decidir qualquer coisa (26% do recorte, medido).
	///
	/// A `SubViewport` tem fundo TRANSPARENTE, entao todo pixel opaco da imagem e chama e nada mais.
	/// E o `_relogio` do sprite anda igual, entao o quadro da fita e esperado como em jogo.
	/// =============================================================================================
	/// </summary>
	private void OLaboratorio()
	{
		if (_lab == null)
		{
			_lab = new SubViewport
			{
				Size = new Vector2I(TamanhoDoLab, TamanhoDoLab),
				TransparentBg = true,
				RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
				RenderTargetClearMode = SubViewport.ClearMode.Always,
			};
			AddChild(_lab);

			// O `SpriteDeAura` ancora a base da chama nos PES do corpo (ver `AncoraPara`), entao ele
			// e posto abaixo do meio -- do contrario metade do desenho sairia por cima da borda de
			// cima e a comparacao mediria um recorte diferente em cada folha.
			_chama = new SpriteDeAura { Name = "ChamaDeLaboratorio", Position = new Vector2(TamanhoDoLab / 2f, TamanhoDoLab * 0.62f) };
			_lab.AddChild(_chama);
			_chama.Definir(true, CorDaBase);
			return;
		}

		if (_chama is not { } chama) { NaoMediu("o laboratorio nao montou"); Virar(2); return; }

		// ---------- as duas folhas do MESMO desenho: quantos quadros TOCAM ----------
		if (_etapaLab == 0)
		{
			chama.DefinirFolha(FolhaDeAura.Base);
			int qBase = chama.QuantosQuadrosDeTeste;
			chama.DefinirFolha(FolhaDeAura.Ssj);
			int qSsj = chama.QuantosQuadrosDeTeste;
			chama.DefinirFolha(FolhaDeAura.Base);

			// ============================ O NUMERO NAO E 8, E ISSO E UM ACHADO ============================
			// O comentario da folha diz "8 quadros em fita", e o `.tres` tem mesmo 8 recortes -- mas
			// divididos em DUAS animacoes de 4 (`default` e `2`), e o `Montar` toca so a `default`.
			// Ou seja METADE da fita nunca aparece.
			//
			// A prova nao crava 4 nem 8: ela cobra a RELACAO. A `AuraSSjBig` e o MESMO desenho (alfa
			// identico, medido) e sofre o mesmo corte, entao a chama da base anda exatamente como a do
			// Super Saiyajin que o dono ja aprovou -- que e a afirmacao que sustenta esta troca. Se um
			// dia alguem juntar as duas animacoes de uma das folhas e nao da outra, isto reprova.
			// ==============================================================================================
			Conferir(qBase > 0 && qBase == qSsj,
					 $"1. a fita da base toca os MESMOS quadros que a do SSJ ({qBase} contra {qSsj}) "
				   + "-- e o mesmo desenho, e anda igual");
			Nota($"achado: o `.tres` tem 8 recortes divididos em DUAS animacoes; so a `default` toca "
			   + $"({qBase} quadros). Vale pra `Aura, Big` E pra `AuraSSjBig`.");
			_etapaLab = 1;
			return;
		}

		// ---------- as tres imagens do par: hoje, hoje de novo (ruido), ontem ----------
		if (_etapaLab == 1)
		{
			if (chama.QuadroDeTeste != QuadroDaFoto) return;
			_labHoje = Foto("chama-lab-1-base-hoje-Aura-Big.png");
			if (_labHoje == null) { NaoMediu("o laboratorio nao devolveu imagem (janela?)"); Virar(2); return; }
			_etapaLab = 2;
			_t = 0;
			return;
		}

		if (_etapaLab == 2)
		{
			if (_t < 0.4 || chama.QuadroDeTeste != QuadroDaFoto) return;
			_labHoje2 = Foto("chama-lab-1b-base-hoje-de-novo.png");
			if (_labHoje2 == null) { NaoMediu("a segunda imagem do laboratorio"); Virar(2); return; }
			_ruidoLab = Diferenca(_labHoje!, _labHoje2);
			Nota($"piso de ruido do laboratorio: {_ruidoLab * 100:0.000}% "
			   + "(mesma folha, mesmo quadro -- sem mundo em volta ele e ZERO)");
			_etapaLab = 3;
			return;
		}

		if (_etapaLab == 3)
		{
			if (!ResourceLoader.Exists(FolhaDeOntem))
			{
				NaoMediu($"a folha de ontem sumiu do disco ({FolhaDeOntem.GetFile()}) -- sem par pra comparar");
				_etapaLab = 5;
				return;
			}
			chama.DefinirFolha(FolhaDeOntem);
			_etapaLab = 4;
			_t = 0;
			return;
		}

		if (_etapaLab == 4)
		{
			if (_t < 0.2 || chama.QuadroDeTeste != QuadroDaFoto) return;
			Image? ontem = Foto("chama-lab-2-base-ontem-colorablebigaura.png");
			chama.DefinirFolha(FolhaDeAura.Base);   // volta ANTES de qualquer `Conferir`

			if (ontem == null || _labHoje == null) { NaoMediu("a imagem da folha de ontem"); _etapaLab = 5; return; }

			double sinal = Diferenca(_labHoje, ontem);
			double razao = sinal / Math.Max(_ruidoLab, 1e-6);
			Nota($"sinal da troca de folha: {sinal * 100:0.000}% (ruido {_ruidoLab * 100:0.000}%)");
			Conferir(razao >= 10 && sinal > 0.05,
					 $"1. a chama da base MUDOU de desenho: {razao:0.#}x o ruido, {sinal * 100:0.0}% "
				   + "dos pixels do recorte");
			_etapaLab = 5;
			return;
		}

		// ---------- E A PROVA QUE VALE MAIS QUE "MUDOU": ela nao sai PRETA ----------
		if (_etapaLab == 5)
		{
			if (chama.QuadroDeTeste != QuadroDaFoto) return;
			if (Foto("chama-lab-3-base-como-o-jogo-pinta.png") is not { } certa)
			{ NaoMediu("a imagem do brilho"); _etapaLab = 7; return; }

			_brilhoCerto = Brilho(certa);
			Conferir(_brilhoCerto > 0.15,
					 $"1. a chama da base NAO sai preta: brilho medio {_brilhoCerto:0.000} nos pixels "
				   + "opacos (a `Aura, Big` e rgb(0,0,0) no arquivo -- quem a acende e a TINTA, o `tingir`)");

			// O DEFEITO, INJETADO AQUI DENTRO: o mesmo desenho com o uniform errado.
			chama.ForcarTintaDeTeste(false);
			_etapaLab = 6;
			_t = 0;
			return;
		}

		if (_etapaLab == 6)
		{
			if (_t < 0.2 || chama.QuadroDeTeste != QuadroDaFoto) return;
			Image? preta = Foto("chama-lab-4-DEFEITO-sem-tinta.png");
			chama.Definir(true, CorDaBase);   // o `Pintar` reescreve o uniform certo

			if (preta == null) { NaoMediu("a imagem do defeito injetado"); _etapaLab = 7; return; }

			double brilhoRuim = Brilho(preta);
			Nota($"defeito injetado (`tingir = false`): brilho {brilhoRuim:0.000} "
			   + $"contra {_brilhoCerto:0.000} do certo");
			Conferir(brilhoRuim < 0.05 && _brilhoCerto > brilhoRuim * 5,
					 "1. e a MEDIDA ENXERGA o desastre: com o uniform errado a mesma folha sai PRETA "
				   + $"({brilhoRuim:0.000}) -- sem isto a linha de cima seria uma frase");
			_etapaLab = 7;
			return;
		}

		Virar(2);
	}

	private const int TamanhoDoLab = 192;
	private SubViewport? _lab;
	private SpriteDeAura? _chama;
	private int _etapaLab;
	private Image? _labHoje, _labHoje2;
	private double _ruidoLab, _brilhoCerto;

	// =====================================================================
	// 2) O GESTO DO JOGADOR: SEGURAR C
	// =====================================================================
	/// <summary>
	/// A CARGA E PEDIDA PELO CANAL DE VERDADE (<see cref="GameClient.SendCarregar"/>), e nao acesa na
	/// mao.
	///
	/// ============================ E ISSO NAO E CERIMONIA ============================
	/// Acender a `CargaVisual` daqui deixaria verde um jogo em que o servidor RECUSA a carga -- que e
	/// um estado que existe (sem controle de Ki, sem folego, andando, nocauteado). A tecla PEDE; quem
	/// decide e o servidor; quem acende e o `World` ao receber o efeito de volta. Esta fase espera o
	/// efeito CHEGAR, e desiste em voz alta se ele nao chegar.
	/// ================================================================================
	/// </summary>
	private void SegurarOC(World mundo, GameClient cli)
	{
		if (Carga(mundo, cli) is not { } carga)
		{
			if (_t > 8) { Conferir(false, "o meu corpo tem o node `Carga` (a chama da tecla C)"); Virar(5); }
			return;
		}

		// (2026-11-14, o pedido 233) ANTES DO C: a cor pessoal cravada e o Ki com folga -- ver `OPalcoDaCorViva`.
		if (!OPalcoDaCorViva(mundo, cli)) return;

		if (!_pediuOC) { _pediuOC = true; cli.SendCarregar(true); Nota("pedi a carga pelo canal de verdade (tecla C)"); }

		if (!carga.CarregandoDeTeste)
		{
			if (_t > 12) { Conferir(false, "o servidor ACEITOU a carga (sem `--kiteste` ele recusa)"); Virar(5); }
			return;
		}

		Conferir(true, "2. o servidor aceitou a carga e a chama do C acendeu no MEU corpo");
		Conferir(carga.DesenhoDeTeste.FolhaDeTeste == SpriteDeAura.FolhaBase,
				 $"2. a CARGA da base desenha a `Aura, Big` ({carga.DesenhoDeTeste.FolhaDeTeste.GetFile()})");

		// ============================ A PERGUNTA CERTA NAO E O SIMBOLO ============================
		// A primeira versao cobrava `SimboloDeTeste == FolhaDeAura.Base` aqui e ficou VERMELHA num
		// jogo certo: num corpo que nunca trocou de forma ninguem chama `Folha(simbolo)` -- o
		// `SpriteDeAura` nasce com `_folha = FolhaBase` e o simbolo fica nulo. Cobrar o simbolo era
		// cobrar que a base fosse uma "transformacao", que ela nao e.
		//
		// O que precisa ser verdade e que ela SE TINGE (`SemTinta` falso), porque e dai que sai o `tingir` do shader -- e o
		// RGB dela e preto, entao sem a tinta ela sai preta. O `SemTinta` responde certo pelos DOIS caminhos (simbolo ou
		// arquivo), que e exatamente o que o cabecalho dele promete.
		// ==========================================================================================
		Conferir(!carga.DesenhoDeTeste.SemTinta,
				 "2. e o node sabe que ela se TINGE (o RGB dela e preto -- sem a tinta ela sairia preta)");
		Virar(11);
	}

	private bool _pediuOC;

	// =====================================================================
	// 3) O REGISTRO VISUAL, EM JOGO
	// =====================================================================
	/// <summary>
	/// AS FOTOS EM JOGO SAO REGISTRO E NUMERO, E NAO VEREDITO -- ver o cabecalho da classe. O piso de
	/// ruido do mundo (raios da carga, luz, clima) e da MESMA ordem do sinal, entao aqui o par e
	/// gravado, medido e RELATADO; quem decide e o laboratorio.
	///
	/// Elas existem porque o dono pediu a foto, e porque uma foto responde uma coisa que numero
	/// nenhum responde: a chama esta no lugar certo do corpo, no tamanho certo, atras dele.
	/// </summary>
	private void AFotoEmJogo(World mundo, GameClient cli)
	{
		if (Carga(mundo, cli) is not { } carga) { Virar(5); return; }
		SpriteDeAura desenho = carga.DesenhoDeTeste;
		if (desenho.QuadroDeTeste != QuadroDaFoto) return;

		if (_jogoHoje == null)
		{
			_jogoHoje = Retrato("chama-jogo-1-base-hoje-Aura-Big.png");
			if (_jogoHoje == null) { NaoMediu("a foto em jogo (janela? `--headless` nao fotografa)"); Virar(4); }
			return;
		}

		if (!_trocouEmJogo)
		{
			if (_t < 0.5) return;
			Image? ruidoIm = Retrato("chama-jogo-1b-base-hoje-de-novo.png");
			_ruidoJogo = ruidoIm == null ? -1 : Diferenca(_jogoHoje, ruidoIm);
			if (!ResourceLoader.Exists(FolhaDeOntem)) { Virar(4); return; }
			_trocouEmJogo = true;
			desenho.DefinirFolha(FolhaDeOntem);
			_t = 0;
			return;
		}

		if (_t < 0.2) return;
		Image? ontem = Retrato("chama-jogo-2-base-ontem-colorablebigaura.png");
		desenho.DefinirFolha(FolhaDeAura.Base);
		Conferir(desenho.FolhaDeTeste == SpriteDeAura.FolhaBase,
				 "3. a folha de hoje voltou pro lugar depois da foto do `antes`");

		if (ontem != null && _ruidoJogo >= 0)
			Nota($"em jogo: a troca de folha moveu {Diferenca(_jogoHoje, ontem) * 100:0.0}% do recorte, "
			   + $"contra um piso de ruido de {_ruidoJogo * 100:0.0}% -- por isso quem DECIDE e o "
			   + "laboratorio, e nao esta foto");

		Virar(4);
	}

	private Image? _jogoHoje;
	private bool _trocouEmJogo;
	private double _ruidoJogo = -1;

	// =====================================================================
	// 4) O KI ACIMA DE 100%
	// =====================================================================
	/// <summary>
	/// O EXCESSO E A MESMA FOLHA, E E ISSO QUE SE AFIRMA.
	///
	/// A carga e o Ki acima de 100% nunca se distinguiram por FOLHA neste port -- eles se distinguem
	/// por `forca` (que no shader governa o alfa e o estouro da cor) e pela cadencia. Entao a prova
	/// aqui e dupla: o excesso ACONTECEU (`ExcessoDeTeste`, que vem do servidor pelo `aura_ki`) **e** a
	/// folha continua sendo a `Aura, Big`. Sem a primeira metade, a segunda ficaria verde num jogo em
	/// que o Ki nunca passa dos 100%.
	/// </summary>
	private void OKiAcimaDeCem(World mundo, GameClient cli)
	{
		if (Carga(mundo, cli) is not { } carga) { Virar(5); return; }

		if (!carga.ExcessoDeTeste)
		{
			if (_t > 30) { NaoMediu("o Ki nunca passou dos 100% (sem `--kiteste` o servidor recusa a carga)"); Virar(5); }
			return;
		}

		if (!_provouExcesso)
		{
			_provouExcesso = true;
			Conferir(true, "4. o Ki passou dos 100% -- o `aura_ki` chegou do servidor");
			Conferir(carga.DesenhoDeTeste.FolhaDeTeste == SpriteDeAura.FolhaBase,
					 "4. e o Ki acima de 100% na base desenha a MESMA `Aura, Big` "
				   + $"({carga.DesenhoDeTeste.FolhaDeTeste.GetFile()})");
			return;
		}

		if (carga.DesenhoDeTeste.QuadroDeTeste != QuadroDaFoto) return;
		if (Retrato("chama-jogo-3-ki-acima-de-100.png") == null) NaoMediu("a foto do Ki acima de 100%");
		Virar(12);
	}

	private bool _provouExcesso;

	// =====================================================================
	// 5) AS FORMAS: QUEM HERDA A BASE E QUEM NAO HERDA
	// =====================================================================
	/// <summary>
	/// ============================ ESTA FASE NAO TRANSFORMA O PERSONAGEM, E DIZ POR QUE ============================
	/// Ela alimenta o node com o MESMO simbolo que o jogo alimenta -- `Catalogo.Folha(def)` entregue a
	/// `CargaVisual.Folha`, que e literalmente a ultima linha do `World.PrepararAuraDaForma`. O que
	/// fica de fora e o encanamento da transformacao (escada, maestria, Ki, cinematica), e ele **nao e
	/// o assunto do pedido**: o dono falou de SPRITE.
	///
	/// Fazer a bancada subir a escada de verdade custaria minutos por degrau e faria uma prova de
	/// sprite reprovar quando quem quebrasse fosse a maestria. A afirmacao que fica e exata: *dado o
	/// simbolo que o Core deriva desta forma, a chama que este corpo monta e esta*.
	/// ============================================================================================================
	///
	/// ============================ E O CONTRA-EXEMPLO E METADE DA FAMILIA ============================
	/// Sem ele, trocar TODAS as folhas do jogo pela `Aura, Big` passaria com nota cheia -- e seria o
	/// oposto do pedido, que nomeia "a forma BASE (e as formas q usam o mesmo sprite da base)".
	/// ==============================================================================================
	/// </summary>
	private void AsFolhasDasFormas(World mundo, GameClient cli)
	{
		if (Carga(mundo, cli) is not { } carga || _chama is not { } lab) { Fechar(); return; }
		SpriteDeAura desenho = carga.DesenhoDeTeste;

		if (!_varreu)
		{
			_varreu = true;
			var herdam = new List<string>();
			var proprias = new List<string>();
			foreach (FormaDef d in Catalogo.Todas)
				(Catalogo.Folha(d) == FolhaDeAura.Base ? herdam : proprias).Add(d.Id);

			Conferir(herdam.Count > 0 && proprias.Count > 0,
					 $"5. as duas classes de forma existem ({herdam.Count} herdam a base, "
				   + $"{proprias.Count} tem folha propria)");
			Nota($"o \"etc\" do pedido, por extenso: {string.Join(", ", herdam)}");
			return;
		}

		// ---------- 5. UMA FORMA QUE HERDA: o Mistico, citado pelo nome ----------
		if (_fase == 0)
		{
			if (Forma(Catalogo.IdMistico) is not { } mistico)
			{
				NaoMediu($"nao achei a forma `{Catalogo.IdMistico}` no catalogo");
				_fase = 1;
				return;
			}

			// ============================ A PROVA SO UMA VEZ, E ISTO E CONSERTO DE RODADA ============================
			// Esta fase volta a cada quadro esperando o quadro certo da fita. Sem o `_provouFase`, cada
			// `Conferir` daqui saia UMA VEZ POR QUADRO -- a primeira rodada fechou com 120 linhas
			// verdes que eram 20 provas repetidas, e um placar inflado e um placar que nao se le.
			// ==========================================================================================================
			if (_provouFase != 1)
			{
				_provouFase = 1;
				Conferir(Catalogo.Folha(mistico) == FolhaDeAura.Base,
						 "5. o MISTICO herda o sprite da base (o Core diz `FolhaDeAura.Base`)");
				carga.Folha(Catalogo.Folha(mistico));
				lab.DefinirFolha(Catalogo.Folha(mistico));
				Conferir(desenho.FolhaDeTeste == SpriteDeAura.FolhaBase,
						 $"5. e o node monta a `Aura, Big` pra ele ({desenho.FolhaDeTeste.GetFile()})");
				return;
			}

			if (lab.QuadroDeTeste != QuadroDaFoto) return;
			_labMistico = Foto("chama-lab-5-mistico-herda-a-base.png");
			Retrato("chama-jogo-4-mistico-herda-a-base.png");
			if (_labMistico == null) NaoMediu("a imagem do Mistico");
			_fase = 1;
			_t = 0;
			return;
		}

		// ---------- 6. O CONTRA-EXEMPLO: quem NAO herda ----------
		if (_fase == 1)
		{
			if (Forma("ssj1") is not { } ssj) { NaoMediu("nao achei a forma `ssj1`"); _fase = 2; return; }

			if (_provouFase != 2)
			{
				_provouFase = 2;
				Conferir(Catalogo.Folha(ssj) == FolhaDeAura.Ssj,
						 "6. o SUPER SAIYAJIN nao herda: a folha dele continua sendo a `AuraSSjBig`");
				carga.Folha(Catalogo.Folha(ssj));
				lab.DefinirFolha(Catalogo.Folha(ssj));
				Conferir(desenho.FolhaDeTeste == SpriteDeAura.FolhaSsj,
						 $"6. e o node monta a folha DELE ({desenho.FolhaDeTeste.GetFile()})");
				_t = 0;
				return;
			}

			if (lab.QuadroDeTeste != QuadroDaFoto) return;
			if (_t < 0.3) return;
			Image? labSsj = Foto("chama-lab-6-ssj-tem-a-dele.png");
			Retrato("chama-jogo-5-ssj-tem-a-dele.png");

			// ============================ O PAR MAIS DURO DO CONTRA-EXEMPLO ============================
			// A `AuraSSjBig` **e o mesmo desenho** da `Aura, Big` no canal alfa -- zero pixel de
			// diferenca, medido. O que separa as duas na tela e so a COR (uma se tinge com a cor do
			// jogador, a outra ja vem `ffff80` no arquivo e sai pelo ramo `!tingir`).
			//
			// Entao esta linha exige que a diferenca APARECA mesmo quando o desenho e identico -- que e
			// a unica coisa que distingue "cada um com a sua folha" de uma frase sobre strings.
			// ==========================================================================================
			if (labSsj != null && _labMistico != null)
			{
				double sinal = Diferenca(_labMistico, labSsj);
				double razao = sinal / Math.Max(_ruidoLab, 1e-6);
				Conferir(razao >= 10 && sinal > 0.05,
						 $"6. e a chama do SSJ sai DIFERENTE da que herda a base: {razao:0.#}x o ruido "
					   + $"({sinal * 100:0.0}%) -- mesmo sendo o MESMO desenho no alfa");
			}
			else if (labSsj == null) NaoMediu("a imagem do SSJ");

			_fase = 2;
			_t = 0;
			return;
		}

		// ---------- 6b. E A DIVINA QUENTE, que e OUTRO desenho e nao so outra cor ----------
		// ============================ DESDE O ADENDO 13 ELA E POR SHADER ============================
		// O dono: *"manter a aura de sprite pras formas mortais, e manter essa aura shaders pras formas divinas"*. O SSG
		// deixou de ter folha: o sprite da carga fica MUDO, e quem desenha o fogo e a `ChamaDeAura` da carga. O laboratorio
		// mede a MESMA classe de producao -- uma `ChamaDeAura` no palco transparente, no lugar do sprite, com o simbolo do SSG
		// e a cor do catalogo -- e cobra as duas coisas que um shader mudo ou errado nao passaria: ela ACENDE pixel, e o
		// desenho e outro.
		// ==========================================================================================
		if (_fase == 2)
		{
			if (_provouFase != 3)
			{
				_provouFase = 3;
				carga.Folha(FolhaDeAura.DeusQuente);
				Conferir(desenho.SemFolha && carga.ChamaDeTeste.EstiloDeTeste == ChamaDeAura.Estilo(FolhaDeAura.DeusQuente),
						 $"6. a chama divina quente e POR SHADER: o sprite da carga fica mudo ({desenho.SemFolha}) e a chama dela "
					   + $"veste o fogo (desenho {carga.ChamaDeTeste.EstiloDeTeste?.ToString() ?? "nenhum"})");
				lab.Definir(false, CorDaBase);
				_labDivina = new ChamaDeAura { Name = "ChamaDivinaDeLaboratorio", Position = lab.Position };
				_lab!.AddChild(_labDivina);
				_labDivina.DefinirFolha(FolhaDeAura.DeusQuente);
				_labDivina.Definir(true, Aura.CorDaChamaDe(Catalogo.Def("ssg"), CorDaBase));
				_t = 0;
				return;
			}
			if (_t < 0.4) return;
			Image? labDeus = Foto("chama-lab-7-deus-quente-por-shader.png");
			Retrato("chama-jogo-6-deus-quente-por-shader.png");
			if (labDeus != null && _labHoje != null)
			{
				double sinal = Diferenca(_labHoje, labDeus);
				double brilho = Brilho(labDeus);
				Conferir(sinal > 0.05 && brilho > 0.15,
						 $"6. e ela ACENDE, e e outro desenho: brilho {brilho:0.000} nos pixels opacos, {sinal * 100:0.0}% de "
					   + "diferenca contra a chama da base");
			}
			else NaoMediu("a imagem da chama divina quente");
			_labDivina?.QueueFree();
			_labDivina = null;
			lab.Definir(true, CorDaBase);
			_fase = 3;
			return;
		}

		// A FOLHA VOLTA PRA BASE ANTES DE SAIR. A bancada nao pode deixar o corpo do dono com a chama
		// de outra forma montada -- ela mediu, ela devolve.
		carga.Folha(FolhaDeAura.Base);
		Conferir(desenho.FolhaDeTeste == SpriteDeAura.FolhaBase && carga.ChamaDeTeste.EstiloDeTeste == null,
				 "6. e a folha da base voltou pro lugar no fim de tudo (e a chama por shader ficou muda)");
		Virar(14);   // (o pedido 233) a tira do antes e do depois fecha a bancada
	}

	private bool _varreu;
	private int _fase;

	/// <summary>Em qual fase as provas ja sairam -- ver o bloco do `_provouFase` na fase 5.</summary>
	private int _provouFase;

	private Image? _labMistico;

	/// <summary>A chama por shader do laboratorio, so durante a prova da divina quente (fase 6b).</summary>
	private ChamaDeAura? _labDivina;

	private static FormaDef? Forma(string id)
	{
		foreach (FormaDef d in Catalogo.Todas)
			if (string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase)) return d;
		return null;
	}

	// =====================================================================
	// 233) A CHAMA DE CARGA NAO PULSA, E A COR INDIVIDUAL SAI MAIS VIVA
	// =====================================================================
	// ============================ O PEDIDO 233 (dono, 2026-11-14) ============================
	// *"a aura de carga (ao apertar C) por mais q o jogo faça cada pessoa ter uma cor de aura diferente na forma base, aparentemente a cor
	// n ta sendo aplicada de forma constante e a aura fica pulsando (branco padrao e dps virando a cor q deveria ser mas mesmo assim ela
	// vem bem fraca) ao inves de se manter constante na cor individual [...] faça a cor da aura de carga ser constante e parar de pulsar
	// [...] transformaçoes q mudam a cor da aura de carga devem parar de pulsar tb, mas a cor da transformacao como ssj ficar dourado etc
	// se mantem igual"*. Perguntado: *"Mais vivas, mesmo tom"* (a cor individual) e *"Não, deixa escurecer"* (a noite) -- e, depois da
	// primeira publicacao, sobre as cenas que mostram a cor da aura do personagem: *"Sim, levar"* (a fase das cenas, 233k a 233n).
	//
	// O QUE SE MEDE, E ONDE: a FORCA e a COR como o SHADER as ve (os uniforms do material da chama de carga do meu corpo), quadro a quadro,
	// por mais tempo que um periodo inteiro da onda de antes (1,14 s abaixo de 100% de Ki, 0,70 s acima) -- parada e parada mesmo, e nao
	// duas leituras que calharam de bater. E os numeros esperados estao ESCRITOS AQUI (0,85 / 1,0 / a cor viva canal por canal), e nao
	// lidos das constantes de producao: a regua que le a constante aprova o mutante que muda a constante.
	//
	// A COR PESSOAL E CRAVADA PELO PALCO (`PalcoChama_Preparar`): a sorteada sai BRANCA em metade das rodadas, e branco contra branco nao
	// prova cor nenhuma. O pastel cravado esta DENTRO da faixa do sorteio (os tres canais >= 200), como toda cor que o jogo sorteia.
	// ==========================================================================================

	/// <summary>A cor pessoal que o palco crava: um verde-agua PASTEL, dentro da faixa do sorteio (os tres canais >= 200).</summary>
	private static readonly Jandirus.Core.Appearance.Rgb CorCravada = new(210, 255, 230);

	/// <summary>A cravada como o node `Aura` a guarda (canal / 255).</summary>
	private static readonly Color CorCravadaNaTela = new(210 / 255f, 255 / 255f, 230 / 255f);

	/// <summary>
	/// A MESMA COR, MAIS VIVA -- escrita A MAO: o canal mais alto fica em 255 e os outros descem 255/55 vezes a distancia ate ele
	/// (255 - 4,636 x 45 = 46 e 255 - 4,636 x 25 = 139). O tom e o mesmo (o verde-agua); a saturacao e que cresce.
	/// </summary>
	private static readonly Color CorVivaEsperada = new(46 / 255f, 255 / 255f, 139 / 255f);

	/// <summary>Um canal e meio de 8 bits: o que separa "a mesma cor" de "outra cor" nos uniforms.</summary>
	private const float FolgaDeCor = 1.5f / 255f;

	/// <summary>O quanto a forca pode variar e ainda ser "parada": a onda de antes variava 0,25 (abaixo de 100%) e 0,55 (acima).</summary>
	private const float FolgaDeForca = 0.002f;

	/// <summary>A janela de cada amostra: mais que um periodo inteiro da onda de antes (1,14 s e 0,70 s), e um minimo de quadros.</summary>
	private const double SegundosDaAmostra = 1.8;

	/// <inheritdoc cref="SegundosDaAmostra"/>
	private const int QuadrosDaAmostra = 60;

	private static bool MesmaCor(Color a, Color b) =>
		Mathf.Abs(a.R - b.R) <= FolgaDeCor && Mathf.Abs(a.G - b.G) <= FolgaDeCor && Mathf.Abs(a.B - b.B) <= FolgaDeCor;

	private static Aura? AuraDe(World mundo, GameClient cli) => mundo.CorpoDeTeste(cli.LocalId)?.GetNodeOrNull<Aura>("Aura");

	/// <summary>
	/// UMA JANELA DE QUADROS do material da chama de carga: o minimo e o maximo da FORCA e de cada canal da COR QUE SAI DO SHADER (a
	/// tinta vezes `max(forca, 1)`, como o `Aura.gdshader` a devolve), e quantos quadros ficaram fora do estado pedido (a chama apagada,
	/// o Ki do lado errado dos 100%) ou sem material. Quem julga e quem pediu a janela.
	/// </summary>
	private sealed class Amostra
	{
		public double Inicio;
		public int Quadros, ForaDoEstado, SemMaterial;
		public float ForcaMin = float.MaxValue, ForcaMax = float.MinValue;
		public float RMin = 9, RMax = -9, GMin = 9, GMax = -9, BMin = 9, BMax = -9;

		/// <summary>A tinta do ultimo quadro (o uniform `cor`), e a cor que SAI do shader com ela (a tinta vezes `max(forca, 1)`).</summary>
		public Color Cor, CorQueSai;

		public bool Valida => Quadros >= QuadrosDaAmostra && ForaDoEstado == 0 && SemMaterial == 0;
		public float OscilaForca => Quadros == 0 ? 9 : ForcaMax - ForcaMin;
		public float OscilaCor => Quadros == 0 ? 9 : Mathf.Max(RMax - RMin, Mathf.Max(GMax - GMin, BMax - BMin));

		public string Como => $"{Quadros} quadros, forca {ForcaMin:0.###}..{ForcaMax:0.###}, tinta #{Cor.ToHtml(false)}, sai #{CorQueSai.ToHtml(false)}, "
							+ $"{ForaDoEstado} fora do estado, {SemMaterial} sem material";
	}

	private Amostra? _amostra, _abaixo, _acima;

	/// <summary>Junta UM quadro na janela aberta (abre uma se nao ha). Verdadeiro quando a janela fechou.</summary>
	private bool Amostrar(CargaVisual carga, bool excesso)
	{
		Amostra a = _amostra ??= new Amostra { Inicio = _vida };
		SpriteDeAura d = carga.DesenhoDeTeste;
		if (!carga.CarregandoDeTeste || !d.Visible || carga.ExcessoDeTeste != excesso) a.ForaDoEstado++;
		if (d.ForcaNoMaterialDeTeste is not { } f || d.CorNoMaterialDeTeste is not { } c) a.SemMaterial++;
		else
		{
			a.Quadros++;
			a.ForcaMin = Mathf.Min(a.ForcaMin, f);
			a.ForcaMax = Mathf.Max(a.ForcaMax, f);
			// A COR QUE SAI DO SHADER, e nao so a tinta: o `Aura.gdshader` devolve `cor * max(forca, 1)`. A tinta nunca variou -- o branco
			// de cada pulso vinha da FORCA acima de 1 --, entao medir so o uniform `cor` aprovaria o jogo de antes.
			float ganho = Mathf.Max(f, 1f);
			var sai = new Color(Mathf.Min(1f, c.R * ganho), Mathf.Min(1f, c.G * ganho), Mathf.Min(1f, c.B * ganho));
			a.RMin = Mathf.Min(a.RMin, sai.R); a.RMax = Mathf.Max(a.RMax, sai.R);
			a.GMin = Mathf.Min(a.GMin, sai.G); a.GMax = Mathf.Max(a.GMax, sai.G);
			a.BMin = Mathf.Min(a.BMin, sai.B); a.BMax = Mathf.Max(a.BMax, sai.B);
			a.Cor = c;
			a.CorQueSai = sai;
		}
		return _vida - a.Inicio >= SegundosDaAmostra && a.Quadros + a.SemMaterial >= QuadrosDaAmostra;
	}

	// ---------- 233a. as contas da cor viva, no Core ----------
	/// <summary>
	/// A CONTA E DO CORE (`CorDeAura.Viva`), e as respostas esperadas estao escritas por extenso: o branco fica branco, o pastel fica no
	/// mesmo tom e vivo, a cor de fora da faixa do sorteio sai como entrou -- e, em quatro mil sorteios de verdade, nenhuma cor com tintura
	/// vira branca e nenhum tom troca (a raridade e a do sorteio, que nao mudou).
	/// </summary>
	private void AsContasDaCorViva()
	{
		static Jandirus.Core.Appearance.Rgb V(int r, int g, int b) =>
			Jandirus.Core.Appearance.CorDeAura.Viva(new Jandirus.Core.Appearance.Rgb((byte)r, (byte)g, (byte)b));
		static bool E(Jandirus.Core.Appearance.Rgb c, int r, int g, int b) => c.R == r && c.G == g && c.B == b;

		Conferir(E(V(255, 255, 255), 255, 255, 255) && E(V(254, 255, 255), 250, 255, 255),
				 $"233a1. o BRANCO continua branco, e o quase-branco continua quase-branco ({V(255, 255, 255)} e {V(254, 255, 255)})");
		Conferir(E(V(200, 255, 255), 0, 255, 255) && E(V(255, 200, 255), 255, 0, 255) && E(V(255, 255, 200), 255, 255, 0),
				 "233a2. a tintura mais forte que o sorteio da (um canal em 200) vira a cor CHEIA: "
			   + $"{V(200, 255, 255)}, {V(255, 200, 255)}, {V(255, 255, 200)}");
		Conferir(E(V(210, 255, 230), 46, 255, 139) && E(V(255, 228, 255), 255, 130, 255),
				 $"233a3. um pastel do sorteio sai no MESMO TOM e vivo: #D2FFE6 vira {V(210, 255, 230)} (esperado #2EFF8B) e #FFE4FF vira "
			   + $"{V(255, 228, 255)} (esperado #FF82FF)");
		Conferir(E(V(158, 204, 255), 158, 204, 255) && E(V(70, 130, 255), 70, 130, 255) && E(V(255, 255, 128), 255, 255, 128)
			  && E(V(199, 255, 255), 199, 255, 255),
				 "233a4. cor FORA da faixa do sorteio (algum canal abaixo de 200) sai como entrou: o azul de reserva do cliente "
			   + $"({V(158, 204, 255)}), uma cor cravada por bancada ({V(70, 130, 255)}), o dourado ({V(255, 255, 128)})");

		const int Sorteios = 4000;
		int brancos = 0, viraramBranco = 0, tomTrocado = 0, foraDaFaixa = 0;
		for (ulong s = 1; s <= Sorteios; s++)
		{
			Jandirus.Core.Appearance.Rgb c = Jandirus.Core.Appearance.CorDeAura.Sortear(s * 0x9E3779B97F4A7C15UL);
			Jandirus.Core.Appearance.Rgb v = Jandirus.Core.Appearance.CorDeAura.Viva(c);
			bool cinza = c.R == c.G && c.G == c.B;
			if (c is { R: 255, G: 255, B: 255 }) brancos++;
			if (!cinza && v is { R: 255, G: 255, B: 255 }) viraramBranco++;
			if (Math.Min(c.R, Math.Min(c.G, c.B)) < Jandirus.Core.Appearance.CorDeAura.PicoDaFolha) foraDaFaixa++;
			// O TOM: quem era o canal mais forte continua o mais forte, e quem era o mais fraco continua o mais fraco
			if (Math.Sign(c.R - c.G) * Math.Sign(v.R - v.G) < 0 || Math.Sign(c.G - c.B) * Math.Sign(v.G - v.B) < 0
				|| Math.Sign(c.R - c.B) * Math.Sign(v.R - v.B) < 0) tomTrocado++;
		}
		Conferir(viraramBranco == 0 && tomTrocado == 0 && foraDaFaixa == 0 && brancos > Sorteios * 0.40 && brancos < Sorteios * 0.58,
				 $"233a5. a RARIDADE nao muda: em {Sorteios} sorteios de verdade {brancos} sao brancos (perto da metade, como no original), "
			   + $"nenhuma cor com tintura vira branca ({viraramBranco}), nenhum tom troca ({tomTrocado}) e todas estao na faixa ({foraDaFaixa} fora)");

		// (2026-11-14, o pedido 234) O CONTORNO NA COR DA AURA DO PERSONAGEM E SO DO POTENTIAL UNLEASHED -- o dono nomeou a forma. As outras
		// que acendem a chama do jogador (a base, o Frost Demon, a God Fury) e a Fera, da mesma linha, ficam com o contorno delas.
		var comOContornoDaAura = new List<string>();
		var soComAChamaDoJogador = new List<string>();
		foreach (FormaDef d in Catalogo.Todas)
		{
			if (Catalogo.ContornoNaCorDaAura(d)) comOContornoDaAura.Add(d.Id);
			else if (Catalogo.ChamaDoJogador(d)) soComAChamaDoJogador.Add(d.Id);
		}
		Conferir(comOContornoDaAura.Count == 1 && comOContornoDaAura[0] == Catalogo.IdMistico && !Catalogo.ContornoNaCorDaAura(null)
			  && Catalogo.Def("beast") is { } fera && !Catalogo.ContornoNaCorDaAura(fera),
				 $"234c. o contorno na cor da aura do personagem e SO do Potential Unleashed ([{string.Join(", ", comOContornoDaAura)}]); a Fera "
			   + $"e as outras formas de chama do jogador ficam com o contorno delas ([{string.Join(", ", soComAChamaDoJogador)}])");

		// (2026-11-15, o pedido 234c) OS ANEIS NA COR DA AURA: o Potential Unleashed e a linha do Frost Demon inteira, e mais ninguem.
		var comOsAneisDaAura = new List<string>();
		bool soOsPedidos = true;
		foreach (FormaDef d in Catalogo.Todas)
		{
			bool pedido = d.Id == Catalogo.IdMistico || d.Linha == LinhaDeForma.FrostDemon;
			if (Catalogo.AneisNaCorDaAura(d)) comOsAneisDaAura.Add(d.Id);
			if (Catalogo.AneisNaCorDaAura(d) != pedido) soOsPedidos = false;
		}
		Conferir(soOsPedidos && comOsAneisDaAura.Count >= 2 && !Catalogo.AneisNaCorDaAura(null),
				 "234f. os aneis na cor da aura do personagem sao do Potential Unleashed e das formas do Frost Demon, e de mais ninguem "
			   + $"([{string.Join(", ", comOsAneisDaAura)}])");
		Virar(1);
	}

	// ---------- 233p. o palco: a cor pessoal cravada e o Ki com folga ----------
	/// <summary>
	/// ANTES DO C. Verdadeiro quando o palco ja respondeu (a cor cravada chegou ao node `Aura` pelo fio, ou a espera acabou -- com a
	/// FALHA escrita). O Ki vai a 30% do tanque: com controle de Ki o tanque enche em uns 9 s, entao a janela abaixo de 100% (1,8 s) cabe
	/// com folga antes de a carga passar do teto.
	/// </summary>
	private bool OPalcoDaCorViva(World mundo, GameClient cli)
	{
		if (_palcoPronto) return true;
		if (!_pediuOPalco)
		{
			_pediuOPalco = true;
			_t = 0;
			bool pos = Jandirus.Server.GameServer.Instance?.PalcoChama_Preparar(cli.LocalId, CorCravada.R, CorCravada.G, CorCravada.B, 0.3) ?? false;
			if (pos) return false;
			Conferir(false, "233p. (premissa) o palco cravou a cor pessoal e o Ki do meu corpo no servidor deste processo");
			_palcoPronto = true;
			return true;
		}

		Aura? aura = AuraDe(mundo, cli);
		bool chegou = aura != null && MesmaCor(aura.CorPessoal, CorCravadaNaTela);
		if (!chegou && _t < 8) return false;
		Conferir(chegou, $"233p. (premissa) a cor pessoal cravada pelo palco ({CorCravada}) chegou ao node `Aura` do meu corpo pelo fio "
					   + $"(#{aura?.CorPessoal.ToHtml(false) ?? "sem node"})");
		_palcoPronto = true;
		_t = 0;
		return true;
	}

	private bool _pediuOPalco, _palcoPronto;

	// ---------- 233b/233c. abaixo de 100% de Ki ----------
	private void ACargaNaoPulsa(World mundo, GameClient cli)
	{
		if (Carga(mundo, cli) is not { } carga || AuraDe(mundo, cli) is not { } aura)
		{ Conferir(false, "233p. o meu corpo tem os nodes `Carga` e `Aura`"); Virar(3); return; }
		if (!Amostrar(carga, excesso: false)) return;

		Amostra a = _abaixo = _amostra!;
		_amostra = null;
		Conferir(a.Valida, "233p. (premissa) a janela ABAIXO de 100% de Ki valeu: o C segurado, a chama acesa e o Ki sem passar do teto em "
						 + $"todos os quadros ({a.Como})");
		Conferir(a.OscilaForca <= FolgaDeForca,
				 $"233b1. ABAIXO DE 100% DE KI A CHAMA DE CARGA NAO PULSA: a forca do material ficou parada por {SegundosDaAmostra:0.0} s "
			   + $"({a.ForcaMin:0.###}..{a.ForcaMax:0.###} em {a.Quadros} quadros; a onda de antes ia de 0,70 a 0,95 a cada 1,14 s)");
		Conferir(Mathf.Abs(a.ForcaMin - 0.85f) <= FolgaDeForca && Mathf.Abs(a.ForcaMax - 0.85f) <= FolgaDeForca,
				 $"233b2. ...e parada em 0,85 -- a chama da carga comum, um pouco transparente ({a.ForcaMin:0.###}..{a.ForcaMax:0.###})");
		Conferir(a.OscilaCor <= FolgaDeForca,
				 "233c1. e a COR QUE SAI DO SHADER (a tinta vezes max(forca, 1)) nao muda de um quadro pro outro "
			   + $"(o canal que mais variou andou {a.OscilaCor:0.####})");
		Conferir(aura.ChamaEhPessoal && MesmaCor(a.Cor, CorVivaEsperada) && MesmaCor(a.CorQueSai, CorVivaEsperada)
			  && !MesmaCor(a.Cor, CorCravadaNaTela),
				 $"233c2. A COR INDIVIDUAL SAI MAIS VIVA, NO MESMO TOM: o pastel #{CorCravadaNaTela.ToHtml(false)} deste corpo acende a chama em "
			   + $"#{a.Cor.ToHtml(false)} (esperado #{CorVivaEsperada.ToHtml(false)}); a cor guardada no node continua a do sorteio "
			   + $"(#{aura.CorPessoal.ToHtml(false)})");
		RetratoDePerto("chama-jogo-233-1-carga-abaixo-de-100");
		_fez233Abaixo = true;
		Virar(3);
	}

	// ---------- 233d/233e. acima de 100% de Ki ----------
	private void OExcessoNaoPulsa(World mundo, GameClient cli)
	{
		if (Carga(mundo, cli) is not { } carga || AuraDe(mundo, cli) is not { } aura || _chama is not { } lab)
		{ Conferir(false, "233p. o meu corpo tem os nodes `Carga` e `Aura`, e o laboratorio esta de pe"); Virar(5); return; }

		// a amostra: a forca e a cor do material, quadro a quadro, ACIMA de 100%
		if (_etapa233 == 0)
		{
			if (!Amostrar(carga, excesso: true)) return;
			Amostra a = _acima = _amostra!;
			_amostra = null;
			Conferir(a.Valida, "233p. (premissa) a janela ACIMA de 100% de Ki valeu: a chama acesa e o excesso ligado em todos os quadros "
							 + $"({a.Como})");
			Conferir(a.OscilaForca <= FolgaDeForca,
					 $"233d1. ACIMA DE 100% DE KI A CHAMA TAMBEM NAO PULSA: a forca do material ficou parada por {SegundosDaAmostra:0.0} s "
				   + $"({a.ForcaMin:0.###}..{a.ForcaMax:0.###} em {a.Quadros} quadros; a onda de antes ia de 0,95 a 1,50 a cada 0,70 s)");
			Conferir(Mathf.Abs(a.ForcaMin - 1f) <= FolgaDeForca && a.ForcaMax <= 1f + FolgaDeForca,
					 "233d2. ...e parada em 1,0 -- a chama inteira, e NUNCA acima de 1 (acima de 1 o shader multiplica a COR pela forca: era o "
				   + $"branco de cada onda) ({a.ForcaMin:0.###}..{a.ForcaMax:0.###})");
			Conferir(a.OscilaCor <= FolgaDeForca && aura.ChamaEhPessoal && MesmaCor(a.Cor, CorVivaEsperada)
				  && MesmaCor(a.CorQueSai, CorVivaEsperada) && _abaixo is { } b && MesmaCor(a.CorQueSai, b.CorQueSai),
					 $"233e1. e a COR QUE SAI DO SHADER e a MESMA da carga comum, parada: a individual viva #{a.CorQueSai.ToHtml(false)} "
				   + $"(esperado #{CorVivaEsperada.ToHtml(false)}; abaixo de 100% saia #{_abaixo?.CorQueSai.ToHtml(false) ?? "sem amostra"}; "
				   + $"oscilou {a.OscilaCor:0.####}) -- antes ela ia ao branco e voltava a cada onda");
			RetratoDePerto("chama-jogo-233-2-ki-acima-de-100");

			// O PIXEL: o laboratorio desenha a chama com OS NUMEROS QUE A PRODUCAO ESCREVEU no material do meu corpo
			lab.DefinirFolha(FolhaDeAura.Base);
			lab.Definir(true, a.Cor, a.ForcaMax);
			_etapa233 = 1;
			_t = 0;
			return;
		}

		if (_etapa233 == 1)
		{
			if (_t < 0.25 || lab.QuadroDeTeste != QuadroDaFoto) return;
			Image? depois = Foto("chama-lab-233-1-depois-acima-de-100.png");
			(float Rg, float Bg)? tom = depois == null ? null : Tom(depois);
			Conferir(tom is { } t && Mathf.Abs(t.Rg - 46f / 255f) <= 0.05f && Mathf.Abs(t.Bg - 139f / 255f) <= 0.05f,
					 "233e2. e o PIXEL obedece: desenhada com os numeros que a producao escreveu, a chama sai no tom da cor viva -- vermelho/verde "
				   + $"{tom?.Rg.ToString("0.000") ?? "sem imagem"} (esperado 0,180) e azul/verde {tom?.Bg.ToString("0.000") ?? "-"} (esperado 0,545)");

			// O CONTRA-EXEMPLO, PELA MESMA REGUA: o pico da onda de antes -- a cor CRUA com a forca 1,5
			lab.Definir(true, CorCravadaNaTela, 1.5f);
			_etapa233 = 2;
			_t = 0;
			return;
		}

		if (_t < 0.25 || lab.QuadroDeTeste != QuadroDaFoto) return;
		Image? antes = Foto("chama-lab-233-2-antes-pico-da-onda.png");
		(float Rg, float Bg)? tomDeAntes = antes == null ? null : Tom(antes);
		Conferir(tomDeAntes is { } ta && ta.Rg >= 0.97f && ta.Bg >= 0.97f,
				 "233e3. (o contra-exemplo, pela MESMA regua) o pico da onda de antes -- a cor crua do sorteio com a forca 1,5 -- desenhava "
			   + $"BRANCO: vermelho/verde {tomDeAntes?.Rg.ToString("0.000") ?? "sem imagem"} e azul/verde {tomDeAntes?.Bg.ToString("0.000") ?? "-"} "
			   + "(era o \"branco padrao\" que o dono via a cada pulso)");
		lab.Definir(true, CorDaBase);
		_etapa233 = 0;
		_fez233Acima = true;
		Virar(13);
	}

	/// <summary>A etapa dentro de uma fase do 233 (a do excesso e a das formas tem mais de um passo).</summary>
	private int _etapa233;

	/// <summary>As tres fases do 233 chegaram ao fim? Cobradas no <see cref="Fechar"/> (a linha 233z): fase pulada e FALHA.</summary>
	private bool _fez233Abaixo, _fez233Acima, _fez233Formas;

	// ---------- 233f/233g/233h. as formas: a cor da forma nao muda, a forma de cor pessoal acende a viva ----------
	/// <summary>
	/// A FORMA E VESTIDA PELO MESMO METODO QUE A REDE CHAMA (`World.AoMudarForma`), sem cena, com o C ainda segurado e o Ki acima de 100%:
	///   * a HIGH TENSION (`alta_tensao`, a forma do Humano) tem a chama CREME CLARO, `#fff1c9` -- dentro da faixa do sorteio. E o caso
	///     que separa "so a cor PESSOAL fica mais viva" de "toda cor clara fica mais viva": a cor de forma sai como entrou (o dono: *"a cor
	///     da transformacao [...] se mantem igual"*), e a chama dela tambem nao pulsa;
	///   * o MISTICO acende a cor do JOGADOR (`Catalogo.ChamaDoJogador`): a chama de carga dele e a individual viva, e a luz que a carga
	///     acende numa forma sai da mesma cor do desenho. E o CONTORNO do corpo dele (o pedido 234) sai nessa mesma cor (234a1/234a2).
	///   * o KAIO-KEN (233i): com ele aceso a chama e a luz sao do vermelho dele -- a conta da cor viva nao entra. O estado e posto e
	///     tirado NO MESMO QUADRO, direto nos dois nodes (o `World.MarcarKaioken` o desfaria no snapshot seguinte: o servidor nao sabe
	///     de Kaio-ken nenhum), com um `_Process` da carga no meio, que e quem repinta.
	/// O SSJ dourado (a folha ja colorida) e medido no `--diagbrilhoforma`, que e um Saiyajin.
	/// </summary>
	private void AsFormasGuardamACor(World mundo, GameClient cli)
	{
		if (Carga(mundo, cli) is not { } carga || AuraDe(mundo, cli) is not { } aura)
		{ Conferir(false, "233p. o meu corpo tem os nodes `Carga` e `Aura`"); Virar(5); return; }

		int eu = cli.LocalId;
		int naBase = Catalogo.Rede(Catalogo.IdBase), tensao = Catalogo.Rede("alta_tensao"), mistico = Catalogo.Rede(Catalogo.IdMistico);

		if (_etapa233 == 0)
		{
			if (tensao == 0 || mistico == 0)
			{ Conferir(false, "233p. as formas `alta_tensao` e `mistico` existem no catalogo"); Virar(5); return; }
			mundo.AoMudarForma(eu, naBase, tensao, DegrauDeCena.Nenhuma);
			_etapa233 = 1;
			_t = 0;
			return;
		}

		if (_t < 0.8) return;   // o brilho branco da troca instantanea escoa antes da janela

		if (_etapa233 == 1)
		{
			if (!Amostrar(carga, excesso: true)) return;
			Amostra a = _amostra!;
			_amostra = null;
			var creme = new Color("fff1c9");
			Conferir(a.Valida && !aura.ChamaEhPessoal && a.OscilaCor <= FolgaDeForca && MesmaCor(a.Cor, creme),
					 "233f1. NUMA TRANSFORMACAO A COR DA CHAMA DE CARGA E A DA FORMA, COMO ENTROU: a High Tension e creme claro (#fff1c9, dentro "
				   + $"da faixa do sorteio) e NAO passa pela conta da cor viva -- viraria #ffbe05 (material #{a.Cor.ToHtml(false)}; {a.Como})");
			Conferir(a.Valida && a.OscilaForca <= FolgaDeForca && Mathf.Abs(a.ForcaMin - 1f) <= FolgaDeForca,
					 $"233f2. e a chama da transformacao tambem NAO PULSA ({a.ForcaMin:0.###}..{a.ForcaMax:0.###} em {a.Quadros} quadros)");
			RetratoDePerto("chama-jogo-233-3-high-tension-cor-da-forma");
			mundo.AoMudarForma(eu, tensao, mistico, DegrauDeCena.Nenhuma);
			_etapa233 = 2;
			_t = 0;
			return;
		}

		if (_etapa233 == 2)
		{
			if (!Amostrar(carga, excesso: true)) return;
			Amostra a = _amostra!;
			_amostra = null;
			Conferir(a.Valida && aura.ChamaEhPessoal && a.OscilaCor <= FolgaDeForca && MesmaCor(a.Cor, CorVivaEsperada),
					 "233g1. A FORMA QUE USA A COR DO JOGADOR (o Mistico) acende a chama de carga na cor individual VIVA, parada "
				   + $"(material #{a.Cor.ToHtml(false)}, esperado #{CorVivaEsperada.ToHtml(false)}; {a.Como})");
			Conferir(MesmaCor(aura.CorDaLuzDeTeste, CorVivaEsperada),
					 "233g2. e a LUZ que a carga acende numa forma sai da MESMA cor do desenho "
				   + $"(#{aura.CorDaLuzDeTeste.ToHtml(false)}, esperado #{CorVivaEsperada.ToHtml(false)})");
			RetratoDePerto("chama-jogo-233-4-mistico-cor-individual");

			// (2026-11-14, o pedido 234) O CONTORNO DO CORPO, aceso pelo Ki acima de 100% -- o dono: *"Faça o contorno no personagem da forma
			// potential unleashed ser da mesma cor da aura"*. Lido do MATERIAL das camadas de silhueta, e as duas cores estao escritas a mao:
			// o lilas e o `d8c8ff` da entrada da forma, que era a cor do contorno ate aqui.
			(Color corDoContorno, float forcaDoContorno, int camadasDoContorno) =
				mundo.CorpoDeTeste(eu)?.GetNodeOrNull<CharacterVisual>("Visual")?.ContornoNoMaterialDeTeste() ?? (default(Color), 0f, 0);
			var lilasDaForma = new Color("d8c8ff");
			Conferir(forcaDoContorno > 0.2f && camadasDoContorno > 0 && !MesmaCor(corDoContorno, lilasDaForma),
					 "234a1. O CONTORNO DO CORPO NO POTENTIAL UNLEASHED esta aceso (o Ki acima de 100%) e NAO e mais o lilas da forma "
				   + $"(#{corDoContorno.ToHtml(false)}, forca {forcaDoContorno:0.##}, {camadasDoContorno} camada(s); o lilas e #d8c8ff)");
			Conferir(forcaDoContorno > 0.2f && camadasDoContorno > 0 && MesmaCor(corDoContorno, CorVivaEsperada) && MesmaCor(corDoContorno, a.Cor),
					 "234a2. ...ele sai na MESMA COR DA AURA do personagem: a individual, viva, igual a chama de carga do mesmo corpo "
				   + $"(contorno #{corDoContorno.ToHtml(false)}, chama #{a.Cor.ToHtml(false)}; esperado #{CorVivaEsperada.ToHtml(false)})");
			_etapa233 = 20;
			_t = 0;
			return;
		}

		if (_etapa233 == 20)
		{
			// a foto do contorno no alto do pulso dele (ele respira devagar, num ciclo de 2,6 s) -- ou depois de 4 s, assim mesmo
			float forcaAgora = mundo.CorpoDeTeste(eu)?.GetNodeOrNull<CharacterVisual>("Visual")?.ContornoNoMaterialDeTeste().Forca ?? 0f;
			if (forcaAgora < 0.62f && _t < 4) return;
			RetratoDePerto("chama-jogo-234-1-potential-unleashed-contorno-na-cor-da-aura");
			mundo.AoMudarForma(eu, mistico, naBase, DegrauDeCena.Nenhuma);
			_etapa233 = 3;
			_t = 0;
			return;
		}

		Color? naVolta = carga.DesenhoDeTeste.CorNoMaterialDeTeste;
		Conferir(aura.ChamaEhPessoal && naVolta is { } cv && MesmaCor(cv, CorVivaEsperada),
				 $"233h. de volta a BASE a chama de carga volta a ser a individual viva (material #{naVolta?.ToHtml(false) ?? "sem material"})");

		// O KAIO-KEN, no mesmo quadro: aceso, a chama de carga e a luz sao do vermelho dele; apagado, a individual viva volta.
		var vermelhoDoKaioken = new Color(1.0f, 0.16f, 0.10f);   // o `Aura.CorDoKaioken`, escrito a mao
		aura.Kaioken(true);
		carga.Kaioken(true);
		carga._Process(1.0 / 60.0);
		bool pessoalNoKaioken = aura.ChamaEhPessoal;
		Color? chamaNoKaioken = carga.DesenhoDeTeste.CorNoMaterialDeTeste;
		Color luzNoKaioken = aura.CorDaLuzDeTeste;
		aura.Kaioken(false);
		carga.Kaioken(false);
		carga._Process(1.0 / 60.0);
		Color? depoisDoKaioken = carga.DesenhoDeTeste.CorNoMaterialDeTeste;
		Conferir(!pessoalNoKaioken && chamaNoKaioken is { } ck && MesmaCor(ck, vermelhoDoKaioken) && MesmaCor(luzNoKaioken, vermelhoDoKaioken),
				 "233i. com o KAIO-KEN aceso a chama de carga e a luz sao do vermelho dele -- a conta da cor viva nao entra "
			   + $"(chama #{chamaNoKaioken?.ToHtml(false) ?? "sem material"}, luz #{luzNoKaioken.ToHtml(false)}; a chama dizia ser pessoal: "
			   + $"{pessoalNoKaioken})");
		Conferir(depoisDoKaioken is { } cd && MesmaCor(cd, CorVivaEsperada),
				 $"233j. e, apagado o Kaio-ken, a individual viva volta (material #{depoisDoKaioken?.ToHtml(false) ?? "sem material"})");
		_etapa233 = 0;
		_fez233Formas = true;
		Virar(15);
	}

	// ---------- 233k/233l/233m. as cenas que mostram a cor da aura do personagem ----------
	/// <summary>
	/// (2026-11-14, o pedido 233f) O dono, perguntado se a cor mais viva valia tambem nas cenas que mostram a cor da aura do personagem:
	/// *"Sim, levar"*. Tres cenas, com a cor pessoal cravada pelo palco e o C ainda segurado (o Ki acima de 100%):
	///   * a FURIA (`Cinematicas.Furia`, sem forma, pelo mesmo `Transformacao.Rodar` do jogo): ela nao cala a chama de carga, e os aneis de
	///     choque e os feixes saem "na cor dessa mesma aura" -- as duas aparecem JUNTAS no mesmo corpo, e tem de ser a mesma cor viva;
	///   * a cinematica do MISTICO (pelo `World.AoMudarForma`, no degrau que o jogo daria a quem vira sem maestria): a chama grande da cena
	///     e a do jogador, viva e sem estourar (a forca no shader nao passa de 1) -- medida no material dela, com ela acesa --, e o banho
	///     de cor do corpo, perto do fim da cena, tambem;
	///   * a AURA BASE da cena do OOZARU (a cena de verdade, rodada por um segundo e tirada pelo caminho de limpeza do jogo antes de o
	///     corpo virar o que quer que seja): a aura emprestada acende viva, no desenho do node `Aura` -- a cena cala a chama de carga.
	/// As tres cores esperadas sao a <see cref="CorVivaEsperada"/>, escrita a mao.
	/// </summary>
	private void AsCenasNaCorViva(World mundo, GameClient cli)
	{
		if (mundo.CorpoDeTeste(cli.LocalId) is not { } corpo || Carga(mundo, cli) is not { } carga || AuraDe(mundo, cli) is not { } aura)
		{ Conferir(false, "233p. o meu corpo e os nodes `Carga` e `Aura` estao de pe pras cenas"); Virar(5); return; }
		int eu = cli.LocalId;
		bool cenaViva = _cena233 != null && IsInstanceValid(_cena233) && !_cena233.IsQueuedForDeletion();

		switch (_etapa233)
		{
			// ---- 233k. a furia ----
			case 0:
				_cena233 = Transformacao.Rodar(corpo.GetParent(), corpo, forma: null, Cinematicas.Furia, souEu: false);
				_fotografou233 = false;
				_marca233 = -1;
				_etapa233 = 1;
				_t = 0;
				return;

			case 1:
				// a foto um instante depois do primeiro anel de choque (ou, sem anel nenhum em 6 s, assim mesmo -- e a regua reprova)
				if (cenaViva && !_fotografou233)
				{
					if (_marca233 < 0 && _cena233!.AneisDeTeste >= 1) _marca233 = _t;
					if (_marca233 >= 0 && _t - _marca233 >= 0.15 || _t >= 6)
					{
						_fotografou233 = true;
						_aneis233 = _cena233!.AneisDeTeste;
						_corDosAneis233 = _cena233.CorDosAneisDeTeste;
						_chamaNaFuria233 = carga.DesenhoDeTeste.Visible ? carga.DesenhoDeTeste.CorNoMaterialDeTeste : null;
						RetratoDePerto("chama-jogo-233-5-furia-aneis-na-cor-viva");
						_marca233 = _t;
					}
					return;
				}
				if (cenaViva && _t - _marca233 < 0.6) return;   // o anel acaba de abrir antes de a cena sair
				if (cenaViva) _cena233!.Free();                // o caminho de limpeza do jogo (`_ExitTree` -> `Soltar`)
				_cena233 = null;
				Conferir(_fotografou233 && _aneis233 >= 1 && MesmaCor(_corDosAneis233, CorVivaEsperada)
					  && _chamaNaFuria233 is { } cf && MesmaCor(cf, CorVivaEsperada),
						 "233k. NA FURIA os aneis de choque e os feixes saem na cor individual VIVA -- a mesma da chama de carga, que aparece junto no "
					   + $"mesmo corpo ({_aneis233} anel(is) em #{_corDosAneis233.ToHtml(false)}, a chama em "
					   + $"#{_chamaNaFuria233?.ToHtml(false) ?? "apagada"}; esperado #{CorVivaEsperada.ToHtml(false)})");
				_etapa233 = 2;
				_t = 0;
				return;

			// ---- 233l. a cinematica do Mistico ----
			case 2:
			{
				if (_t < 0.8) return;   // a poeira da furia baixa
				FormaDef? mis = Catalogo.Def(Catalogo.IdMistico);
				DegrauDeCena degrau = mis == null ? DegrauDeCena.Nenhuma : Cinematicas.Degrau(mis, estreia: false, maestriaDaForma: 0);
				if (degrau == DegrauDeCena.Nenhuma) degrau = DegrauDeCena.Estreia;
				var antes = new HashSet<Transformacao>(CenasEm(corpo));
				if (mis != null) mundo.AoMudarForma(eu, Catalogo.Rede(Catalogo.IdBase), mis.IdRede, degrau);
				_cena233 = CenasEm(corpo).Find(c => !antes.Contains(c));
				_fotografou233 = false;
				_marca233 = -1;
				_chamaDaCena233 = null;
				_forcaDaCena233 = null;
				_banho233 = null;
				_fotografouOBanho233 = false;
				_fotografouOAnel234 = false;
				_marcaDoAnel234 = -1;
				_etapa233 = 3;
				_t = 0;
				if (_cena233 == null)
					Conferir(false, $"233p. (premissa) a cinematica do Mistico nasceu no corpo (o `World.AoMudarForma` no degrau {degrau})");
				return;
			}

			case 3:
			{
				// a foto meio segundo depois de a chama grande da cena acender (o beat dela vem no meio da cena)
				if (cenaViva && _cena233!.Rodando && !_fotografou233 && _t < 40)
				{
					SpriteDeAura chama = _cena233.ChamaDaCenaDeTeste;
					bool acesa = chama.Visible && (chama.ForcaNoMaterialDeTeste ?? 0f) > 0.3f;
					if (acesa && _marca233 < 0) _marca233 = _t;
					if (!acesa) _marca233 = -1;
					if (_marca233 < 0 || _t - _marca233 < 0.5) return;
					_fotografou233 = true;
					_chamaDaCena233 = chama.CorNoMaterialDeTeste;
					_forcaDaCena233 = chama.ForcaNoMaterialDeTeste;
					_corDosAneis234 = _cena233.CorDosAneisDeTeste;
					_aneisNaFoto234 = _cena233.AneisDeTeste;
					_tintaDaCena233 = _cena233.CorDaChamaDaCenaDeTeste;
					_calou233 = carga.CaladaPelaCenaDeTeste;
					RetratoDePerto("chama-jogo-233-6-cena-do-mistico-chama-viva");
				}
				// (2026-11-14, o pedido 234b) UM ANEL DE CHOQUE da mesma cena, fotografado um instante depois de abrir: o proximo anel depois da
				// chama. Se o banho chegar antes de anel nenhum, a foto fica sem sair (a regua 234d nao depende dela: le a cor que a cena guarda).
				if (cenaViva && _cena233!.Rodando && _fotografou233 && !_fotografouOAnel234 && _banho233 == null && _t < 40)
				{
					var lavagemAgora = corpo.GetNodeOrNull<CharacterVisual>("Visual")?.LavagemDeTeste;
					if (!(lavagemAgora is { } la && la.Mistura >= 0.3f))
					{
						if (_marcaDoAnel234 < 0 && _cena233.AneisDeTeste > _aneisNaFoto234) _marcaDoAnel234 = _t;
						if (_marcaDoAnel234 < 0 || _t - _marcaDoAnel234 < 0.15) return;
						RetratoDePerto("chama-jogo-234-2-cena-do-potential-unleashed-anel-na-cor-da-aura");
					}
					_fotografouOAnel234 = true;
				}
				// O BANHO DE COR da mesma cena (o corpo inteiro lavado na cor da chama, perto do fim dela): espera ele subir, mede e fotografa
				if (cenaViva && _cena233!.Rodando && _fotografou233 && !_fotografouOBanho233 && _t < 40)
				{
					if (_banho233 == null)
					{
						var lavagem = corpo.GetNodeOrNull<CharacterVisual>("Visual")?.LavagemDeTeste;
						if (lavagem is not { } lv || lv.Mistura < 0.3f) return;
						_banho233 = lv.Cor;
						_quadrosDoBanho233 = 0;
					}
					// a foto dois quadros depois: a imagem da tela e a do quadro ANTERIOR, e o banho nasce cheio e escoa em 1,2 s
					if (_quadrosDoBanho233++ < 2) return;
					_fotografouOBanho233 = true;
					RetratoDePerto("chama-jogo-233-6b-cena-do-mistico-banho-de-cor");
				}
				if (_cena233 != null)
					// A FORCA NO SHADER NAO PASSA DE 1: a tinta certa nao basta -- acima de 1 o `Aura.gdshader` multiplica a cor, e a cor viva desvia
					// de tom (a primeira foto desta cena saiu CIANO num corpo de aura verde, com a tinta certa no material).
					Conferir(_fotografou233 && _chamaDaCena233 is { } cc && MesmaCor(cc, CorVivaEsperada) && MesmaCor(_tintaDaCena233, CorVivaEsperada)
						  && _forcaDaCena233 is { } fc && fc <= 1f + FolgaDeForca,
							 "233l. A CINEMATICA DA FORMA QUE USA A COR DO JOGADOR (o Mistico) acende a chama grande da cena na cor individual VIVA, e "
						   + "SEM ESTOURAR a cor (a forca no shader nao passa de 1) "
						   + $"(material #{_chamaDaCena233?.ToHtml(false) ?? "a chama da cena nao acendeu"}, forca "
						   + $"{_forcaDaCena233?.ToString("0.###") ?? "-"}, a cena guarda #{_tintaDaCena233.ToHtml(false)}; esperado "
						   + $"#{CorVivaEsperada.ToHtml(false)}; a chama de carga calada pela cena: {_calou233})");
				if (_cena233 != null)
					Conferir(_banho233 is { } cbanho && MesmaCor(cbanho, CorVivaEsperada),
							 "233o. e o BANHO DE COR da mesma cena (o corpo inteiro lavado na cor da chama) sai na cor individual viva "
						   + $"(#{_banho233?.ToHtml(false) ?? "a cena acabou sem o banho"}; esperado #{CorVivaEsperada.ToHtml(false)})");
				if (_cena233 != null)
				{
					// (2026-11-14, o pedido 234b) OS ANEIS E O CLARAO DA CENA: a cor que a cena guarda pra eles (`_corAura`), lida na foto da chama.
					// As duas cores esperadas estao escritas a mao: a viva do personagem, e o lilas `d8c8ff` da entrada da forma, que era a de antes.
					Conferir(_fotografou233 && MesmaCor(_corDosAneis234, CorVivaEsperada) && !MesmaCor(_corDosAneis234, new Color("d8c8ff")),
							 "234d. OS ANEIS DE CHOQUE E O CLARAO DA CINEMATICA DO POTENTIAL UNLEASHED saem na COR DA AURA do personagem (a individual, "
						   + $"viva) e nao no lilas da forma (#{_corDosAneis234.ToHtml(false)}; esperado #{CorVivaEsperada.ToHtml(false)}; o lilas e #d8c8ff)");
					// O CONTRA-EXEMPLO, pela MESMA funcao que o `Rodar` chama: as outras formas de chama do jogador ficam com os aneis na cor delas
					// (2026-11-15, o pedido 234c) O FROST DEMON MUDOU DE LADO: o dono mandou levar os aneis dele pra cor da aura. O contra-exemplo
					// ficou com quem nao foi pedido: a God Fury (chama do jogador, sem cena) e o Super Saiyajin (cor propria, `ffd24a`).
					FormaDef? frost = Catalogo.Def("frost1"), furia = Catalogo.Def("god_fury"), ssj = Catalogo.Def("ssj1");
					Conferir(frost != null && furia != null && ssj != null
						  && MesmaCor(Transformacao.CorDosAneisDaForma(corpo, frost), CorVivaEsperada) && !MesmaCor(new Color(frost.Aura), CorVivaEsperada)
						  && MesmaCor(Transformacao.CorDosAneisDaForma(corpo, furia), new Color(furia.Aura)) && !MesmaCor(new Color(furia.Aura), CorVivaEsperada)
						  && MesmaCor(Transformacao.CorDosAneisDaForma(corpo, ssj), new Color("ffd24a")),
							 "234e. pela mesma funcao, os aneis do FROST DEMON tambem saem na cor da aura do personagem (e nao no "
						   + $"#{frost?.Aura ?? "-"} da entrada do frost1); o contra-exemplo: a God Fury (#{furia?.Aura ?? "-"}) e o Super Saiyajin "
						   + "(#ffd24a) continuam com a cor da entrada deles");
				}
				if (cenaViva) _cena233!.Free();   // a virada entrega a forma; a volta pra base vem logo abaixo
				_cena233 = null;
				mundo.AoMudarForma(eu, Catalogo.Rede(Catalogo.IdMistico), Catalogo.Rede(Catalogo.IdBase), DegrauDeCena.Nenhuma);
				_etapa233 = 4;
				_t = 0;
				return;
			}

			// ---- 233m. a aura base da cena do Oozaru ----
			case 4:
			{
				if (_t < 0.8) return;   // o brilho da volta pra base escoa
				FormaDef? oozaru = Catalogo.Def("oozaru");
				if (oozaru == null)
				{
					Conferir(false, "233p. (premissa) a forma `oozaru` existe no catalogo");
					_etapa233 = 0;
					_fez233Cenas = true;
					Virar(5);
					return;
				}
				_cena233 = Transformacao.Rodar(corpo.GetParent(), corpo, oozaru, Cinematicas.Oozaru, souEu: false);
				_etapa233 = 5;
				_t = 0;
				return;
			}

			// ---- 234g. a cena de uma forma do Frost Demon (o pedido 234c): o anel do primeiro beat, e a cena sai antes de o corpo virar ----
			case 6:
			{
				if (_t < 0.6) return;
				FormaDef? frost1 = Catalogo.Def("frost1");
				DegrauDeCena grau = frost1 == null ? DegrauDeCena.Nenhuma : Cinematicas.Degrau(frost1, estreia: false, maestriaDaForma: 0);
				if (grau == DegrauDeCena.Nenhuma) grau = DegrauDeCena.Estreia;
				Cinematica? cenaDoFrost = frost1 == null ? null : Cinematicas.NoDegrau(frost1, grau);
				if (frost1 == null || cenaDoFrost == null)
				{
					Conferir(false, "233p. (premissa) a forma `frost1` tem cena no catalogo");
					_etapa233 = 0;
					_fez233Cenas = true;
					Virar(5);
					return;
				}
				_cena233 = Transformacao.Rodar(corpo.GetParent(), corpo, frost1, cenaDoFrost, souEu: false);
				_etapa233 = 7;
				_t = 0;
				return;
			}

			case 7:
			{
				if (cenaViva && _t < 0.3) return;   // o anel do primeiro beat abre
				Color aneisDoFrost = cenaViva ? _cena233!.CorDosAneisDeTeste : default;
				int quantos = cenaViva ? _cena233!.AneisDeTeste : 0;
				RetratoDePerto("chama-jogo-234-3-cena-do-frost-demon-anel-na-cor-da-aura");
				if (cenaViva) _cena233!.Free();
				_cena233 = null;
				aura.Folha(FolhaDeAura.Base);
				aura.Preparar(null, false);
				carga.Folha(FolhaDeAura.Base);
				Conferir(quantos >= 1 && MesmaCor(aneisDoFrost, CorVivaEsperada) && !MesmaCor(aneisDoFrost, new Color("8fd0ff")),
						 "234g. NA CENA DE UMA FORMA DO FROST DEMON os aneis de choque saem na cor da aura do personagem, e nao no azul fixo da forma "
					   + $"({quantos} anel(is) em #{aneisDoFrost.ToHtml(false)}; esperado #{CorVivaEsperada.ToHtml(false)}; o da entrada e #8fd0ff)");
				_etapa233 = 0;
				_fez233Cenas = true;
				Virar(5);
				return;
			}

			default:
			{
				if (cenaViva && _t < 0.9) return;
				bool emprestou = cenaViva && _cena233!.AuraBaseDeTeste;
				bool acesa = aura.AcesaDeTeste && aura.DesenhoDeTeste.Visible;
				Color? daAuraBase = aura.DesenhoDeTeste.CorNoMaterialDeTeste;
				float? forcaDaAuraBase = aura.DesenhoDeTeste.ForcaNoMaterialDeTeste;
				Color guardada = aura.CorDaChama;
				bool calou = carga.CaladaPelaCenaDeTeste;
				RetratoDePerto("chama-jogo-233-7-oozaru-aura-base-viva");
				if (cenaViva) _cena233!.Free();   // interrompida antes de o corpo virar: o `Soltar` devolve a aura emprestada
				_cena233 = null;
				bool apagou = !aura.AcesaDeTeste;
				// a bancada devolve o resto: a folha e a chama pessoal da base, nos dois desenhistas
				aura.Folha(FolhaDeAura.Base);
				aura.Preparar(null, false);
				carga.Folha(FolhaDeAura.Base);
				Conferir(emprestou && acesa && calou && daAuraBase is { } cb && MesmaCor(cb, CorVivaEsperada) && MesmaCor(guardada, CorVivaEsperada)
					  && forcaDaAuraBase is { } fb && fb <= 1f + FolgaDeForca,
						 "233m. A AURA BASE DA CENA DO OOZARU acende na cor individual VIVA, sem estourar a cor, no desenho do node `Aura` (a cena cala a "
					   + $"chama de carga) (emprestada: {emprestou}, acesa: {acesa}, carga calada: {calou}, forca {forcaDaAuraBase?.ToString("0.###") ?? "-"}, "
					   + $"material #{daAuraBase?.ToHtml(false) ?? "sem material"}, "
					   + $"guardada #{guardada.ToHtml(false)}; esperado #{CorVivaEsperada.ToHtml(false)})");
				// SO O QUE A CENA FAZ (o `Soltar` apaga a aura emprestada): a folha e a chama pessoal da base quem devolveu, tres linhas acima, foi
				// a bancada -- em jogo e o `World.PrepararAuraDaForma` --, e cobrar a cor aqui seria medir o proprio `Preparar` da bancada.
				Conferir(apagou, "233n. e a cena interrompida APAGA a aura que tomou emprestada (o caminho de limpeza dela)");
				_etapa233 = 6;   // (o pedido 234c) a cena do Frost Demon vem depois
				_t = 0;
				return;
			}
		}
	}

	/// <summary>As cenas vivas em cima deste corpo -- como o `World` as acha (pelo `AlvoDaCena`).</summary>
	private static List<Transformacao> CenasEm(Node2D corpo)
	{
		var l = new List<Transformacao>();
		foreach (Node n in corpo.GetParent().GetChildren())
			if (n is Transformacao t && IsInstanceValid(t) && !t.IsQueuedForDeletion() && t.AlvoDaCena == corpo) l.Add(t);
		return l;
	}

	/// <summary>A cena da etapa de agora da fase das cenas, e o que foi lido dela na hora da foto.</summary>
	private Transformacao? _cena233;

	/// <inheritdoc cref="_cena233"/>
	private bool _fotografou233, _calou233, _fez233Cenas;

	/// <inheritdoc cref="_cena233"/>
	private double _marca233;

	/// <inheritdoc cref="_cena233"/>
	private int _aneis233;

	/// <inheritdoc cref="_cena233"/>
	private Color _corDosAneis233, _tintaDaCena233;

	/// <inheritdoc cref="_cena233"/>
	private Color? _chamaNaFuria233, _chamaDaCena233;

	/// <inheritdoc cref="_cena233"/>
	private float? _forcaDaCena233;

	/// <inheritdoc cref="_cena233"/>
	private Color? _banho233;

	/// <inheritdoc cref="_cena233"/>
	private bool _fotografouOBanho233;

	/// <inheritdoc cref="_cena233"/>
	private int _quadrosDoBanho233;

	/// <summary>(o pedido 234b) A cor e a conta dos aneis da cena do Mistico na hora da foto da chama, e a foto do anel seguinte.</summary>
	private Color _corDosAneis234;

	/// <inheritdoc cref="_corDosAneis234"/>
	private int _aneisNaFoto234;

	/// <inheritdoc cref="_corDosAneis234"/>
	private bool _fotografouOAnel234;

	/// <inheritdoc cref="_corDosAneis234"/>
	private double _marcaDoAnel234;

	// ---------- a tira do antes e do depois, pro dono ----------
	/// <summary>
	/// A FOTO QUE MOSTRA O PULSO (uma foto so nao mostra): quatro linhas de oito instantes, todas no MESMO quadro da fita e com a mesma cor
	/// pessoal cravada -- a 1a e a 2a sao o ANTES (a cor crua do sorteio com a forca da onda de antes, abaixo e acima de 100% de Ki: os oito
	/// pontos de um periodo inteiro), a 3a e a 4a sao o DEPOIS (os numeros que a producao escreveu no material do meu corpo, medidos nas
	/// duas janelas). E registro pro dono, nao regua: quem decide sao as linhas 233b a 233e.
	/// </summary>
	private void ATiraDoAntesEDoDepois()
	{
		if (_chama is not { } lab || _lab == null || _abaixo is not { } abaixo || _acima is not { } acima)
		{
			Nota("sem a tira do antes e do depois: faltou o laboratorio ou uma das duas amostras");
			Fechar();
			return;
		}

		if (_tira == null)
		{
			C?.SendCarregar(false);   // a tira e do laboratorio: o meu corpo ja pode soltar o C
			lab.DefinirFolha(FolhaDeAura.Base);
			_tira = Image.CreateEmpty(TamanhoDoLab * ColunasDaTira, TamanhoDoLab * LinhasDaTira, false, Image.Format.Rgba8);
			_tira.Fill(FundoDaTira);
			_celula = -1;
		}
		else
		{
			// a celula pedida sai com os numeros dela ja desenhados, e sempre no MESMO quadro da fita
			_quadrosDaCelula++;
			_seguidosNoQuadro = lab.QuadroDeTeste == QuadroDaFoto ? _seguidosNoQuadro + 1 : 0;
			if (_quadrosDaCelula < 3 || _seguidosNoQuadro < 2) return;
			if (_lab.GetTexture()?.GetImage() is { } im && im.GetWidth() == TamanhoDoLab && im.GetHeight() == TamanhoDoLab)
				Colar(im, _celula % ColunasDaTira * TamanhoDoLab, _celula / ColunasDaTira * TamanhoDoLab);
			else _tiraFurada = true;
		}

		_celula++;
		if (_celula >= ColunasDaTira * LinhasDaTira)
		{
			lab.Definir(true, CorDaBase);
			if (_tiraFurada) NaoMediu("a tira do antes e do depois (o laboratorio nao devolveu imagem em alguma celula)");
			else Gravar(_tira, "chama-lab-233-3-antes-e-depois.png");
			Nota("a tira: oito instantes por linha -- 1a ANTES abaixo de 100% de Ki (a cor crua, forca 0,70..0,95); 2a ANTES acima de 100% "
			   + "(0,95..1,50: a cor estoura pro branco); 3a DEPOIS abaixo de 100%; 4a DEPOIS acima de 100%");
			Fechar();
			return;
		}

		int linha = _celula / ColunasDaTira, coluna = _celula % ColunasDaTira;
		float onda = 0.5f + 0.5f * Mathf.Sin(Mathf.Tau * coluna / ColunasDaTira);
		switch (linha)
		{
			case 0: lab.Definir(true, CorCravadaNaTela, 0.70f + onda * 0.25f); break;
			case 1: lab.Definir(true, CorCravadaNaTela, 0.95f + onda * 0.55f); break;
			case 2: lab.Definir(true, abaixo.Cor, abaixo.ForcaMax); break;
			default: lab.Definir(true, acima.Cor, acima.ForcaMax); break;
		}
		_quadrosDaCelula = 0;
		_seguidosNoQuadro = 0;
	}

	private const int ColunasDaTira = 8, LinhasDaTira = 4;
	private static readonly Color FundoDaTira = new(0.07f, 0.08f, 0.11f);
	private Image? _tira;
	private int _celula, _quadrosDaCelula, _seguidosNoQuadro;
	private bool _tiraFurada;

	/// <summary>
	/// Cola uma imagem do laboratorio na tira, por cima do fundo escuro. A imagem de uma viewport transparente vem MULTIPLICADA pelo alfa
	/// (a mistura padrao do canvas em cima do vazio), entao a conta e `cor + fundo * (1 - alfa)`.
	/// </summary>
	private void Colar(Image im, int x0, int y0)
	{
		for (int y = 0; y < im.GetHeight(); y++)
			for (int x = 0; x < im.GetWidth(); x++)
			{
				Color p = im.GetPixel(x, y);
				if (p.A <= 0.001f) continue;
				float resto = 1f - p.A;
				_tira!.SetPixel(x0 + x, y0 + y, new Color(Mathf.Min(1f, p.R + FundoDaTira.R * resto),
														   Mathf.Min(1f, p.G + FundoDaTira.G * resto),
														   Mathf.Min(1f, p.B + FundoDaTira.B * resto)));
			}
	}

	/// <summary>
	/// O TOM DO QUE O LABORATORIO DESENHOU: as razoes vermelho/verde e azul/verde somadas nos pixels bem opacos (alfa >= 0,5). Razao, e nao
	/// valor: a imagem vem multiplicada pelo alfa, e a razao entre os canais nao muda com isso. Nulo sem pixel (ou sem verde nenhum).
	/// </summary>
	private static (float Rg, float Bg)? Tom(Image im)
	{
		double r = 0, g = 0, b = 0;
		for (int y = 0; y < im.GetHeight(); y++)
			for (int x = 0; x < im.GetWidth(); x++)
			{
				Color p = im.GetPixel(x, y);
				if (p.A < 0.5f) continue;
				r += p.R;
				g += p.G;
				b += p.B;
			}
		return g <= 0 ? null : ((float)(r / g), (float)(b / g));
	}

	/// <summary>A foto da tela MAIS um recorte de perto do meu corpo, ampliado 2x sem filtro (a chama e do tamanho do boneco).</summary>
	private void RetratoDePerto(string nome)
	{
		Image? img = Retrato(nome + ".png");
		if (img == null) { NaoMediu($"a foto `{nome}` (janela? `--headless` nao fotografa)"); return; }
		if (GetViewport() is not { } v || World.Instancia?.PosicaoLocal is not { } eu) return;
		Vector2 pes = v.GetFinalTransform() * v.CanvasTransform * eu;
		const int Lado = 320;
		Rect2I r = new Rect2I((int)pes.X - Lado / 2, (int)pes.Y - Lado * 2 / 3, Lado, Lado)
			.Intersection(new Rect2I(0, 0, img.GetWidth(), img.GetHeight()));
		if (r.Size.X <= 0 || r.Size.Y <= 0) return;
		Image perto = img.GetRegion(r);
		perto.Resize(r.Size.X * 2, r.Size.Y * 2, Image.Interpolation.Nearest);
		Gravar(perto, nome + "-perto.png");
	}

	// =====================================================================
	// A CAMERA E A REGUA
	// =====================================================================
	private CargaVisual? Carga(World mundo, GameClient cli) =>
		mundo.CorpoDeTeste(cli.LocalId)?.GetNodeOrNull<CargaVisual>("Carga");

	/// <summary>A imagem do LABORATORIO -- so a chama, em fundo transparente.</summary>
	private Image? Foto(string nome)
	{
		Image? img = _lab?.GetTexture()?.GetImage();
		return Gravar(img, nome);
	}

	/// <summary>A foto da TELA -- o corpo no mundo, com cenario e tudo.</summary>
	private Image? Retrato(string nome) => Gravar(GetViewport()?.GetTexture()?.GetImage(), nome);

	private Image? Gravar(Image? img, string nome)
	{
		if (img == null || img.GetWidth() == 0) return null;
		string caminho = $"user://{nome}";
		img.SavePng(caminho);
		Nota($"foto: {ProjectSettings.GlobalizePath(caminho)}");
		return img;
	}

	/// <summary>
	/// O BRILHO MEDIO DOS PIXELS OPACOS -- a medida que separa "a chama acendeu" de "saiu uma
	/// silhueta preta". Zero quando nao ha pixel opaco nenhum (chama apagada), e ai a prova reprova
	/// em vez de passar.
	/// </summary>
	private static double Brilho(Image im)
	{
		double soma = 0;
		long n = 0;
		for (int y = 0; y < im.GetHeight(); y++)
			for (int x = 0; x < im.GetWidth(); x++)
			{
				Color p = im.GetPixel(x, y);
				if (p.A <= 0.05f) continue;
				n++;
				soma += Mathf.Max(Mathf.Max(p.R, p.G), p.B);
			}
		return n == 0 ? 0 : soma / n;
	}

	/// <summary>
	/// A FRACAO DE PIXELS QUE MUDOU entre duas imagens do mesmo tamanho, no recorte do meio.
	///
	/// ============================ POR QUE SO O MEIO ============================
	/// No laboratorio o recorte e quase a imagem toda (a chama ocupa o quadro); em jogo o corpo esta
	/// no centro e a chama cabe num quadro pequeno em volta dele -- um diff da tela inteira diluiria
	/// o sinal em 1280x720 pixels de cenario parado. O recorte e uma FRACAO e nao um numero de
	/// pixels, pra a medida valer em qualquer `--resolution`.
	/// ============================================================================
	///
	/// ============================ E O QUE CONTA COMO "MUDOU" ============================
	/// Diferenca PERCEPTIVEL, nao bit exato: `1/255` em qualquer canal escaparia do dither e do
	/// arredondamento do shader e faria a imagem inteira "mudar" o tempo todo. O corte e 8/255 em
	/// algum canal -- acima do ruido de quantizacao e muito abaixo da diferenca entre duas artes.
	///
	/// O ALFA CONTA JUNTO, e no laboratorio ele e quem manda: duas folhas com silhuetas diferentes
	/// diferem primeiro em ONDE ha pixel, e so depois em cor.
	/// ====================================================================================
	/// </summary>
	private static double Diferenca(Image a, Image b)
	{
		if (a.GetSize() != b.GetSize()) return 1;

		int w = a.GetWidth(), h = a.GetHeight();
		int meiaL = Mathf.Max(1, w / 8), meiaA = Mathf.Max(1, h / 5);
		int x0 = Mathf.Max(0, w / 2 - meiaL), x1 = Mathf.Min(w, w / 2 + meiaL);
		int y0 = Mathf.Max(0, h / 2 - meiaA), y1 = Mathf.Min(h, h / 2 + meiaA);

		long total = 0, mudou = 0;
		const float corte = 8f / 255f;
		for (int y = y0; y < y1; y++)
			for (int x = x0; x < x1; x++)
			{
				total++;
				Color p = a.GetPixel(x, y), q = b.GetPixel(x, y);
				if (Mathf.Abs(p.R - q.R) > corte || Mathf.Abs(p.G - q.G) > corte
					|| Mathf.Abs(p.B - q.B) > corte || Mathf.Abs(p.A - q.A) > corte) mudou++;
			}
		return total == 0 ? 0 : (double)mudou / total;
	}

	// =====================================================================
	// 363) A AURA SEGUE O KI (2026-12-11, o pedido 363)
	// =====================================================================
	/// <summary>(2026-12-11, o pedido 363) Os dois kis que a fase pede pelo `ca_cor`: um verde, e o rosa do texto do dono.</summary>
	private static readonly Jandirus.Core.Appearance.Rgb KiVerde363 = new(0, 120, 50), KiRosa363 = new(200, 40, 160);

	/// <summary>
	/// AS RESPOSTAS, ESCRITAS A MAO (e nao pedidas ao `CorDeAura.DoKi` nem ao `Viva`: a regua que le a conta de producao aprovaria a
	/// conta errada). A faixa e `200 + 55 x c / max` por canal: o verde (0,120,50) vai a (200, 255, 200 + 55 x 50/120 = 222,9 -> 223) e
	/// o rosa (200,40,160) a (255, 200 + 55 x 40/200 = 211, 200 + 55 x 160/200 = 244). A chama viva estica a faixa de volta, `255 x c /
	/// max`: (0, 255, 107 -- o 106,25 do ki, arredondado na faixa) e (255, 51, 204).
	/// </summary>
	private static readonly Jandirus.Core.Appearance.Rgb FaixaDoVerde363 = new(200, 255, 223), VivaDoVerde363 = new(0, 255, 107);

	/// <inheritdoc cref="FaixaDoVerde363"/>
	private static readonly Jandirus.Core.Appearance.Rgb FaixaDoRosa363 = new(255, 211, 244), VivaDoRosa363 = new(255, 51, 204);

	/// <summary>O teto de cada espera da fase 16 (o ki pedido chegando ao servidor e voltando na ficha): uma ida e volta de fio local.</summary>
	private const double EsperaDoKi363 = 6;

	private int _etapa363;
	private bool _fez363, _kiVoltou363;
	private double _inicio363;
	private Jandirus.Core.Appearance.Rgb? _kiDeAntes363;

	/// <summary>Uma `Rgb` como o node `Aura` a guarda (canal / 255).</summary>
	private static Color NaTela363(Jandirus.Core.Appearance.Rgb c) => new(c.R / 255f, c.G / 255f, c.B / 255f);

	private static bool MesmaRgb363(Jandirus.Core.Appearance.Rgb? a, Jandirus.Core.Appearance.Rgb b) =>
		a is { } x && x.R == b.R && x.G == b.G && x.B == b.B;

	/// <summary>O ki pedido esta no servidor (a ficha autoritativa) E na ficha do meu corpo (o `PeerLook` voltou).</summary>
	private static bool Chegou363(Jandirus.Server.GameServer? srv, int eu, Jandirus.Core.Appearance.Appearance? ficha, Jandirus.Core.Appearance.Rgb ki) =>
		MesmaRgb363(srv?.CorDoKiDeFoto(eu), ki) && MesmaRgb363(ficha?.CorKi, ki);

	/// <summary>
	/// PEDE O KI PELO FIO, como o botao "Aplicar" da mesa de tecnicas (`TelaDeTecnicas.DesenharCorDoKi`: o mesmo `SendVerbo`, o mesmo
	/// "R,G,B"), e passa pra etapa seguinte com o relogio da espera zerado.
	/// </summary>
	private void Pedir363(GameClient cli, Jandirus.Core.Appearance.Rgb ki, int etapa)
	{
		cli.SendVerbo("ca_cor", $"{ki.R},{ki.G},{ki.B}");
		_etapa363 = etapa;
		_t = 0;
	}

	/// <summary>
	/// (2026-12-11, o pedido 363) A AURA SEGUE O KI -- o dono: *"sincronize a cor da aura com a cor padrao dos ataques de ki do
	/// personagem, e estranho o a aura ser rosa mas os ataques de ki serem verdes"*; perguntado, escolheu *"Aura segue o ki"*.
	///
	/// A FASE 16 RODA LOGO DEPOIS DE ASSENTAR (0 -> 16 -> 10), ANTES DO PALCO DO 233: o palco crava uma cor pessoal no campo de
	/// OVERRIDE (`CorAura`), e com ele no lugar a aura nao segue ki nenhum -- de proposito, e assim que o NPC e os outros palcos
	/// continuam com a deles. O ki e trocado pelo verb de PRODUCAO, pelo fio (o `ca_cor` do botao "Aplicar"), e o servidor de verdade
	/// grava, reapresenta a ficha e o `PeerLook` volta. Sem relogio de parede e sem acaso: cada espera e pela MUDANCA de estado (o ki
	/// no servidor e na ficha), com teto de 6 s.
	///
	///   363a1-363a5 -- as contas do Core (`CorDeAura.DoKi` e o funil `CorDeAura.DaFicha`), com as respostas escritas por extenso;
	///   363b1       -- a ficha do meu corpo chega com a aura NULA e o ki preenchido, e o node `Aura` acende a aura do ki;
	///   363b2/363b3 -- o ki trocado troca a aura: a pessoal e a chama acesa (a conta mais viva do 233) -- o verde, depois o rosa;
	///   363b4       -- o servidor (a ficha autoritativa, do lado de la do fio) diz a mesma aura;
	///   363z        -- (no `Fechar`) a fase chegou ao fim e o ki da conta da bancada VOLTOU ao de antes: o `ca_cor` grava no save.
	/// As premissas 363p1 e 363p2 conferem que o ki pedido chegou ao servidor e voltou na ficha antes de a aura ser medida.
	/// </summary>
	private void AAuraSegueOKi(World mundo, GameClient cli)
	{
		Jandirus.Server.GameServer? srv = Jandirus.Server.GameServer.Instance;
		int eu = cli.LocalId;
		Jandirus.Core.Appearance.Appearance? ficha = mundo.LookDeTeste(eu)?.Ap;
		Aura? aura = AuraDe(mundo, cli);
		if (_etapa363 == 0)
		{
			// a ficha do meu corpo e o node `Aura` dele: o `PeerLook` do login chega antes do fim do `Assentar`, e a espera e so folga
			if ((ficha == null || aura == null) && _t < 5) return;
			_inicio363 = _vida;
			AsContasDaAuraDoKi();
			Color doKi = ficha?.CorKi is { } k0 ? NaTela363(Jandirus.Core.Appearance.CorDeAura.DoKi(k0)) : Aura.CorDoKiCru;
			Conferir(ficha is { CorAura: null, CorKi: not null } && aura != null && MesmaCor(aura.CorPessoal, doKi),
					 "363b1. A FICHA DO MEU CORPO CHEGA SEM COR DE AURA, E A AURA E A DO KI: o campo da aura veio nulo pelo fio "
				   + $"({ficha?.CorAura?.ToString() ?? "nulo"}), o ki veio preenchido ({ficha?.CorKi?.ToString() ?? "nulo"}) e o node "
				   + $"`Aura` acende #{aura?.CorPessoal.ToHtml(false) ?? "sem node"} (esperado #{doKi.ToHtml(false)}, a faixa do ki)");
			_kiDeAntes363 = srv?.CorDoKiDeFoto(eu);
			if (_kiDeAntes363 == null)
			{
				Nota("363) sem o servidor deste processo (ou sem ki na ficha dele): o ki nao e trocado, e o 363z reprova.");
				Virar(10);
				return;
			}
			Pedir363(cli, KiVerde363, 1);
			return;
		}

		if (_etapa363 == 1)
		{
			if (!Chegou363(srv, eu, ficha, KiVerde363) && _t < EsperaDoKi363) return;
			Conferir(Chegou363(srv, eu, ficha, KiVerde363),
					 $"363p1. (premissa) o ki verde {KiVerde363} pedido pelo `ca_cor` chegou ao servidor ({srv?.CorDoKiDeFoto(eu)?.ToString() ?? "nulo"}) "
				   + $"e voltou na ficha do meu corpo ({ficha?.CorKi?.ToString() ?? "nulo"}), em {_t:0.00} s");
			Conferir(aura != null && MesmaCor(aura.CorPessoal, NaTela363(FaixaDoVerde363))
				  && MesmaCor(aura.CorDaChama, NaTela363(VivaDoVerde363)),
					 $"363b2. O KI TROCADO TROCA A AURA: com o ki verde {KiVerde363} a cor pessoal do meu corpo vai a faixa do ki "
				   + $"(#{aura?.CorPessoal.ToHtml(false) ?? "sem node"}, esperado {FaixaDoVerde363}) e a chama acesa sai no verde do ki, "
				   + $"viva (#{aura?.CorDaChama.ToHtml(false) ?? "sem node"}, esperado {VivaDoVerde363})");
			Pedir363(cli, KiRosa363, 2);
			return;
		}

		if (_etapa363 == 2)
		{
			if (!Chegou363(srv, eu, ficha, KiRosa363) && _t < EsperaDoKi363) return;
			Conferir(Chegou363(srv, eu, ficha, KiRosa363),
					 $"363p2. (premissa) o ki rosa {KiRosa363} pedido pelo `ca_cor` chegou ao servidor ({srv?.CorDoKiDeFoto(eu)?.ToString() ?? "nulo"}) "
				   + $"e voltou na ficha do meu corpo ({ficha?.CorKi?.ToString() ?? "nulo"}), em {_t:0.00} s");
			Conferir(aura != null && MesmaCor(aura.CorPessoal, NaTela363(FaixaDoRosa363))
				  && MesmaCor(aura.CorDaChama, NaTela363(VivaDoRosa363)),
					 $"363b3. ...E TROCA DE NOVO, SEM RELOGAR: com o ki rosa {KiRosa363} (o rosa do texto do dono) a cor pessoal vai a "
				   + $"#{aura?.CorPessoal.ToHtml(false) ?? "sem node"} (esperado {FaixaDoRosa363}) e a chama acesa a "
				   + $"#{aura?.CorDaChama.ToHtml(false) ?? "sem node"} (esperado {VivaDoRosa363}): a aura e o ki sao o mesmo rosa");
			Jandirus.Core.Appearance.Rgb? noServidor = srv?.CorDeAuraDeTeste(eu);
			Conferir(MesmaRgb363(noServidor, FaixaDoRosa363),
					 $"363b4. ...E O SERVIDOR DIZ A MESMA: a aura que a ficha autoritativa guarda pra este corpo, pelo funil, e "
				   + $"{noServidor?.ToString() ?? "NADA"} (esperado {FaixaDoRosa363}) -- a mesma regra nas duas pontas do fio");
			Pedir363(cli, _kiDeAntes363.GetValueOrDefault(), 3);
			return;
		}

		// 3: o ki da conta volta ao de antes (o `ca_cor` grava no save, e a proxima rodada tem de partir da mesma cor)
		bool voltou = _kiDeAntes363 is { } antes && MesmaRgb363(srv?.CorDoKiDeFoto(eu), antes);
		if (!voltou && _t < EsperaDoKi363) return;
		_kiVoltou363 = voltou;
		_fez363 = true;
		Nota($"363) a fase da aura do ki levou {_vida - _inicio363:0.0} s; o ki da conta {(voltou ? "voltou" : "NAO voltou")} a {_kiDeAntes363}.");
		Virar(10);
	}

	/// <summary>
	/// (2026-12-11, o pedido 363) AS CONTAS DO CORE, com as respostas escritas por extenso: a faixa do ki e a chama viva que sai dela, o
	/// ki sem tom, o funil (o override ganha, o nulo vem do ki, sem nada e nulo) e, em quatro mil kis de verdade, a chama no tom do ki.
	/// </summary>
	private void AsContasDaAuraDoKi()
	{
		static Jandirus.Core.Appearance.Rgb K(int r, int g, int b) =>
			Jandirus.Core.Appearance.CorDeAura.DoKi(new Jandirus.Core.Appearance.Rgb((byte)r, (byte)g, (byte)b));
		static Jandirus.Core.Appearance.Rgb V(Jandirus.Core.Appearance.Rgb c) => Jandirus.Core.Appearance.CorDeAura.Viva(c);
		static bool E(Jandirus.Core.Appearance.Rgb? c, int r, int g, int b) => c is { } x && x.R == r && x.G == g && x.B == b;

		Conferir(E(K(0, 120, 50), 200, 255, 223) && E(V(K(0, 120, 50)), 0, 255, 107),
				 $"363a1. o ki VERDE (0,120,50) da a aura na faixa da folha do DM, {K(0, 120, 50)} (esperado #C8FFDF), e a chama acesa no "
			   + $"verde do ki, {V(K(0, 120, 50))} (esperado #00FF6B)");
		Conferir(E(K(200, 40, 160), 255, 211, 244) && E(V(K(200, 40, 160)), 255, 51, 204)
			  && E(K(255, 0, 0), 255, 200, 200) && E(V(K(255, 0, 0)), 255, 0, 0),
				 $"363a2. o ki ROSA do texto do dono (200,40,160) da {K(200, 40, 160)} (esperado #FFD3F4) e a chama {V(K(200, 40, 160))} "
			   + $"(esperado #FF33CC); o vermelho puro da {K(255, 0, 0)} e a chama {V(K(255, 0, 0))} (esperado #FFC8C8 e #FF0000)");
		Conferir(E(K(90, 90, 90), 255, 255, 255) && E(K(255, 255, 255), 255, 255, 255) && E(K(0, 0, 0), 255, 255, 255),
				 $"363a3. ki SEM TOM da a aura BRANCA: o cinza {K(90, 90, 90)}, o branco {K(255, 255, 255)} e o PRETO {K(0, 0, 0)}, sem "
			   + "dividir por zero");

		var comAsDuas = new Jandirus.Core.Appearance.Appearance { CorAura = new Jandirus.Core.Appearance.Rgb(70, 130, 255), CorKi = KiVerde363 };
		var soOKi = new Jandirus.Core.Appearance.Appearance { CorKi = KiVerde363 };
		var semNada = new Jandirus.Core.Appearance.Appearance();
		Jandirus.Core.Appearance.Rgb? daCravada = Jandirus.Core.Appearance.CorDeAura.DaFicha(comAsDuas);
		Jandirus.Core.Appearance.Rgb? doKi = Jandirus.Core.Appearance.CorDeAura.DaFicha(soOKi);
		Jandirus.Core.Appearance.Rgb? deNada = Jandirus.Core.Appearance.CorDeAura.DaFicha(semNada);
		Conferir(E(daCravada, 70, 130, 255) && E(doKi, 200, 255, 223) && deNada is null,
				 $"363a4. o FUNIL: a cor no campo da aura e OVERRIDE e ganha do ki ({daCravada}, esperado #4682FF -- o NPC e os palcos), o "
			   + $"campo nulo vem do ki ({doKi}, esperado #C8FFDF) e a ficha sem nenhum dos dois devolve NULO "
			   + $"({deNada?.ToString() ?? "nulo"}): a reserva e de quem chama");

		const int Kis = 4000;
		int fora = 0;
		double erro = 0;
		for (ulong s = 1; s <= Kis; s++)
		{
			Jandirus.Core.Appearance.Rgb k = Jandirus.Core.Appearance.CorDoTiro.Sortear(s * 0x9E3779B97F4A7C15UL);
			Jandirus.Core.Appearance.Rgb a = Jandirus.Core.Appearance.CorDeAura.DoKi(k);
			Jandirus.Core.Appearance.Rgb v = Jandirus.Core.Appearance.CorDeAura.Viva(a);
			if (Math.Min(a.R, Math.Min(a.G, a.B)) < Jandirus.Core.Appearance.CorDeAura.PicoDaFolha) fora++;
			int m = Math.Max(k.R, Math.Max(k.G, k.B));
			if (m == 0) continue;
			erro = Math.Max(erro, Math.Max(Math.Abs(v.R - 255.0 * k.R / m), Math.Max(Math.Abs(v.G - 255.0 * k.G / m), Math.Abs(v.B - 255.0 * k.B / m))));
		}
		Conferir(fora == 0 && erro <= 3,
				 $"363a5. em {Kis} kis de verdade (o sorteio do tiro) toda aura cai na faixa da folha ({fora} fora) e a chama acesa e o ki "
			   + $"no brilho maximo, no MESMO tom: cada canal a no maximo {erro:0.00} de 255 x canal / maior canal");
	}

	private void Fechar()
	{
		if (_acabou) return;
		_acabou = true;

		// A TECLA E SOLTA. Sair da bancada com o C "em baixo" deixaria o corpo carregando pra sempre.
		C?.SendCarregar(false);

		// (2026-11-14, o pedido 233) FASE PULADA E FALHA, E NAO "SEM MEDIDA": o ciclo so conta OK e FALHA, e as saidas de emergencia das
		// fases de sempre (o Ki que nunca passa dos 100%, o node que some, a paciencia que acaba) pulam as do 233 inteiras -- a bancada
		// fecharia verde sem nenhuma das linhas de cima de 100% e das formas.
		Conferir(_fez233Abaixo && _fez233Acima && _fez233Formas && _fez233Cenas,
				 $"233z. as quatro fases do pedido 233 chegaram ao fim (abaixo de 100% de Ki: {_fez233Abaixo}; acima de 100%: {_fez233Acima}; "
			   + $"as formas e o Kaio-ken: {_fez233Formas}; as cenas: {_fez233Cenas}) -- fase pulada nao pode sair so como SEM MEDIDA");

		// (2026-12-11, o pedido 363) A FASE DA AURA DO KI TAMBEM: pulada (sem servidor, a paciencia), ela sai FALHA -- e o ki da conta da
		// bancada tem de ter voltado ao de antes: o `ca_cor` grava no save, e a proxima rodada partiria de outra cor.
		Conferir(_fez363 && _kiVoltou363,
				 $"363z. a fase da aura do ki chegou ao fim ({_fez363}) e o ki da conta da bancada VOLTOU ao de antes "
			   + $"({_kiDeAntes363?.ToString() ?? "nao lido"}: {_kiVoltou363}) -- o `ca_cor` grava no save");

		GD.Print("[chama] ================ A FOTO DA CHAMA ================");
		foreach (string p in _passos) GD.Print("[chama] " + p);
		GD.Print($"[chama] ===== FIM: {_verdes} OK, {_falhas.Count} FALHA(S), "
			   + $"{_semMedida.Count} SEM MEDIDA =====");
		foreach (string f in _falhas) GD.PrintErr("[chama] FALHA: " + f);
		foreach (string s in _semMedida) GD.PrintErr("[chama] SEM MEDIDA: " + s);
		GD.Print("[chama] as fotos estao em " + ProjectSettings.GlobalizePath("user://"));
	}
}
