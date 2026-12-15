using Godot;
using Jandirus.Core.Skills;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

/// <summary>
/// O ROBO DA JANELA DE ESCOLHA (<c>--diagtelepatia</c>, 2026-12-07, o pedido 312). O dono: "Telepathy e outras skills como na imagem n
/// estao funcionando como deveriam". Aperta cada skill que mandava DIGITAR `Skill:argumento` pelo mesmo caminho da tecla (o `Acionar` do
/// botao) e confere a janela que o servidor manda (<see cref="TelaDeEscolha"/>): a Telepathy (a lista das mentes, a caixa da mensagem,
/// a mensagem de mais de 48 letras chegando ao Ouvinte do palco), o ESC, o Expand_Body (os graus), o Magic_Words (gravar e dizer), o
/// Observe, o Restore_Youth (o teclado direto da idade) e a janela direta da Telepathy. Cada passo fotografa; os contra-exemplos sao a
/// janela que nao abre e a opcao de texto que manda sem perguntar.
///
///     Godot --path . --janela --resolution 1280x720 --host --rede 13321 --campoteste 12 --horateste 0.5 --semfauna --diagtelepatia
///         --raca Human --conta bancada_telepatia --nome Telepata
///
/// O palco e o `GameServer.TelepatiaPalco.cs` (as cinco skills, o Ki cheio e o Ouvinte a 3 tiles, que conta como mente). O menu P roda no
/// ARRANJO DE FABRICA, so na memoria (o `ArranjoDeFabrica` do `RoboDoDiagrama`): o `config.json` desta maquina pode ter o menu
/// destacado, e a T1e mede o menu NA FRENTE do jogo. Fim:
/// `[diagtelepatia] PLACAR: N OK, M FALHA(S)` e `[diagtelepatia] ===== TUDO OK =====` (ou `===== N FALHA(S) =====`).
/// </summary>
public partial class RoboDaTelepatia : Node
{
	private readonly List<string> _linhas = [];
	private readonly List<string> _falhas = [];
	private int _ok;
	private ArranjoDaInterface? _arranjoAntes;
	private bool _naoGravavaAntes;

	private static GameClient? C => GameClient.Instance;
	private static Jandirus.Server.GameServer? S => Jandirus.Server.GameServer.Instance;

	/// <summary>As skills que o palco da (o botao de cada uma tem de chegar ao cliente).</summary>
	private static readonly string[] Ids = ["Telepathy", "Expand_Body", "Magic_Words", "Observe", "Restore_Youth"];

	/// <summary>A mensagem do T3: com o `Telepathy:#id:` na frente passa das 48 letras do fio de antes; o fim e o que o Ouvinte tem de ouvir.</summary>
	private const string Mensagem = "oi do robo da telepatia, com mais de quarenta letras pra provar o fio";
	private const string FimDaMensagem = "mais de quarenta letras pra provar o fio";

	/// <summary>A mensagem do T9, pela janela direta; o fim passa da 40a letra.</summary>
	private const string MensagemDireta = "segunda mensagem, pela janela direta da telepatia";
	private const string FimDaMensagemDireta = "pela janela direta da telepatia";

	private const string Frase = "abre-te sesamo";

	public override void _Ready() => _ = Rodar();

	public override void _ExitTree() => DesligarOsDefeitos();

	private static void DesligarOsDefeitos() =>
		TelaDeEscolha.NaoAbreDeTeste = TelaDeEscolha.SemTextoDeTeste = TelaDeEscolha.LetraDePainelDeTeste = false;

	private async Tarefa Rodar()
	{
		bool pronto = await Ate(() => C is { Connected: true, LocalId: > 0 } && World.Instancia != null && S != null && MenuJogo.Instancia != null
									  && TelaDeEscolha.Instancia != null && TelaDoKaiKai.Instancia != null, 20);
		if (!pronto || C is not { } cli || S is not { } srv || MenuJogo.Instancia is not { } menu || TelaDeEscolha.Instancia is not { } tela
			|| TelaDoKaiKai.Instancia is not { } kk)
		{
			Conferir(false, "(montagem) o host entrou, com mundo, servidor, menu, a janela de escolha e a tela de destinos");
			Fechar();
			return;
		}
		try
		{
			ArranjoDeFabrica();
			Conferir(srv.PalcoTele_Montar(cli.LocalId), "(montagem) o palco deu as cinco skills, o Ki cheio e o Ouvinte a 3 tiles");
			Conferir(await Ate(() => Ids.All(id => Verbos.PorChave("hab:" + id) != null), 8), "(montagem) os botoes das cinco skills chegaram ao cliente");
			await Quadros(10);
			int ouvinte = srv.PalcoTele_Ouvinte();

			await AListaDaTelepatia(tela, kk, menu, ouvinte);
			await ACaixaEOEnvio(srv, tela, ouvinte);
			await OEscFecha(tela, kk);
			await OsGrausDaExpansao(cli, tela);
			await AsFrases(tela);
			await AObservacao(tela, ouvinte);
			await AIdade(srv, cli, tela);
			await AJanelaDireta(srv, cli, tela);
			await OsContraExemplos(tela, ouvinte);
		}
		catch (Exception e)
		{
			Conferir(false, "(montagem) o robo rodou inteiro: " + e.Message);
		}
		finally
		{
			DesligarOsDefeitos();
			tela.Fechar();
			if (MenuJogo.Aberto) menu.Fechar();
			srv.PalcoTele_Limpar(cli.LocalId);
			DevolverOArranjo();
		}
		Fechar();
	}

	/// <summary>
	/// O MENU NA JANELA DE FABRICA (copia do `RoboDoDiagrama.ArranjoDeFabrica`): um arranjo NOVO, so na memoria (`NaoGravaDeTeste`); o da
	/// maquina nao e tocado, e o <see cref="DevolverOArranjo"/> o devolve inteiro.
	/// </summary>
	private void ArranjoDeFabrica()
	{
		_arranjoAntes = Janelas.Arranjo;
		_naoGravavaAntes = Janelas.NaoGravaDeTeste;
		Janelas.NaoGravaDeTeste = true;
		Boot.Config.Arranjo = new ArranjoDaInterface();
		Janelas.Avisar();
	}

	private void DevolverOArranjo()
	{
		if (_arranjoAntes == null) return;
		Boot.Config.Arranjo = _arranjoAntes;
		Janelas.Avisar();
		Janelas.NaoGravaDeTeste = _naoGravavaAntes;
	}

	// =====================================================================
	// T1. A LISTA DAS MENTES
	// =====================================================================
	private async Tarefa AListaDaTelepatia(TelaDeEscolha tela, TelaDoKaiKai kk, MenuJogo menu, int ouvinte)
	{
		// a tela de destinos e o menu P abertos antes: a janela os tira da frente (uma janela por vez)
		kk.Abrir(KaiKai.TelaKaiKai.Verbo, []);
		menu.Abrir();
		await Quadros(3);
		bool antes = kk.NaTela && MenuJogo.NaFrenteDoJogo;
		bool abriu = await Apertar("Telepathy", tela);
		await Quadros(4);
		Conferir(abriu && tela.ListaNaTela && tela.TituloNaTela == "Telepatia" && tela.SubtituloNaTela == "Escolha a mente; depois escreva a mensagem.",
				 $"T1. o botao Telepatia ABRE a janela de escolha, com o titulo e o subtitulo dela [na tela {tela.Visivel}; '{tela.TituloNaTela}']");
		int i = IndiceDoPedido(tela, $"Telepathy:#{ouvinte}:");
		List<Label> textos = i >= 0 ? TelaDeEscolha.TextosDe(tela.Botoes[i]) : [];
		Conferir(textos.Count >= 1 && textos[0].Text == "Ouvinte",
				 $"T1b. ...com um botao Ouvinte, a mente do palco, que pede pelo id do corpo [{tela.Botoes.Count} botao(oes)]");
		Conferir(textos.Count >= 1 && textos[0].AutoTranslateMode == Node.AutoTranslateModeEnum.Disabled,
				 "T1c. ...e o nome vai cru: o tradutor nao mexe em nome de gente");
		Conferir(await Ate(() => ChatTem("escolha na janela de Telepatia."), 2), "T1d. o chat diz onde esta a janela -- e nao manda digitar nada");
		Conferir(antes && !kk.NaTela && !MenuJogo.NaFrenteDoJogo,
				 $"T1e. ...e a janela tira da frente a tela de destinos e o menu P, que estavam abertos [antes {antes}; destinos {kk.NaTela}]");
		Fotografar("user://telepatia-1-lista.png");
	}

	// =====================================================================
	// T2/T3. A CAIXA DA MENSAGEM E O ENVIO
	// =====================================================================
	private async Tarefa ACaixaEOEnvio(Jandirus.Server.GameServer srv, TelaDeEscolha tela, int ouvinte)
	{
		string antes = tela.UltimoPedido;
		int i = IndiceDoPedido(tela, $"Telepathy:#{ouvinte}:");
		if (i >= 0) tela.ClicarDeTeste(i);
		CaixaDeTexto? caixa = tela.CaixaAberta;   // a caixa nasce no proprio clique
		Conferir(caixa != null && !tela.ListaNaTela && tela.PerguntaAberta.Contains("Ouvinte") && tela.UltimoPedido == antes,
				 $"T2. o clique no Ouvinte abre a CAIXA da mensagem, com o nome na pergunta, sem mandar nada ainda ['{tela.PerguntaAberta}']");
		await Quadros(3);
		Fotografar("user://telepatia-2-caixa.png");

		// a caixa VAZIA nao vai: o servidor so mandaria a janela direta de novo
		caixa?.DigitarDeTeste("   ");
		caixa?.ConfirmarDeTeste();
		Conferir(caixa != null && tela.CaixaAberta == caixa && tela.UltimoPedido == antes,
				 "T2b. ...e o Gravar com a caixa VAZIA nao manda nada: a caixa continua aberta");

		caixa?.DigitarDeTeste(Mensagem);
		caixa?.ConfirmarDeTeste();
		string pedido = $"Telepathy:#{ouvinte}:{Mensagem}";
		Conferir(caixa != null && tela.UltimoPedido == pedido && !tela.Visivel,
				 $"T3. o Gravar manda o pedido com a mensagem inteira e a janela fecha ['{tela.UltimoPedido}']");
		bool ouviu = await Ate(() => srv.PalcoTele_OuvinteOuviu(FimDaMensagem), 3);
		Conferir(caixa != null && ouviu, $"T3b. ...e o OUVINTE ouve a mensagem inteira: {pedido.Length} letras no fio, mais que as 48 de antes");
		Conferir(await Ate(() => ChatTem("diz na mente de Ouvinte, '" + Mensagem + "'"), 2), "T3c. ...e o chat de quem manda diz o que foi dito");
		await Quadros(4);
		Fotografar("user://telepatia-3-enviado.png");
	}

	// =====================================================================
	// T4. O ESC, E UMA JANELA POR VEZ
	// =====================================================================
	private async Tarefa OEscFecha(TelaDeEscolha tela, TelaDoKaiKai kk)
	{
		string antes = tela.UltimoPedido;
		bool abriu = await Apertar("Telepathy", tela) && await Ate(() => tela.ListaNaTela, 2);
		Tecla(Key.Escape);
		await Quadros(3);
		Conferir(abriu && !tela.Visivel && tela.UltimoPedido == antes, "T4. o ESC fecha a janela sem mandar nada");

		bool aberta = await Apertar("Telepathy", tela) && await Ate(() => tela.ListaNaTela, 2);
		kk.Abrir(KaiKai.TelaKaiKai.Verbo, []);
		await Quadros(2);
		Conferir(aberta && kk.NaTela && !tela.Visivel, "T4b. ...e a tela de destinos, quando abre, fecha a janela de escolha (uma janela por vez)");
		kk.Fechar();
		await Quadros(2);
	}

	// =====================================================================
	// T5. OS GRAUS DA EXPANSAO DO CORPO
	// =====================================================================
	private async Tarefa OsGrausDaExpansao(GameClient cli, TelaDeEscolha tela)
	{
		bool abriu = await Apertar("Expand_Body", tela);
		await Quadros(3);
		string rotulos = tela.Escolha is { } e ? string.Join("|", e.Opcoes.Select(o => o.Rotulo)) : "";
		bool comConta = tela.Botoes.Count == 4 && tela.Botoes.Take(3).All(b => TelaDeEscolha.TextosDe(b).Count == 2);
		Conferir(abriu && tela.ListaNaTela && rotulos == "Grau 1|Grau 2|Grau 3|Relaxar" && comConta,
				 $"T5. o botao Expansao do Corpo abre a janela com os tres graus, cada um com o custo embaixo, e o Relaxar [{rotulos}]");
		Fotografar("user://telepatia-5-expandir.png");
		// (2026-12-08, o pedido 312) A LETRA DAS OPCOES: a de painel, sem contorno, sumia na chapa azul clara do botao (a calibracao cb1).
		// O contra-exemplo redesenha a mesma escolha com o defeito e devolve a de verdade antes do clique do T5b.
		Conferir(LetrasDeBotao(tela), "T5c. ...e as letras das opcoes sao as do botao, claras e com contorno escuro: legiveis na chapa azul");
		if (tela.Escolha is { } expansao)
		{
			TelaDeEscolha.LetraDePainelDeTeste = true;
			try
			{
				tela.Abrir(expansao);
				Conferir(!LetrasDeBotao(tela), "T5d. (defeito injetado: a letra de painel, sem contorno) a regua de T5c REPROVA");
			}
			finally { TelaDeEscolha.LetraDePainelDeTeste = false; }
			tela.Abrir(expansao);
		}
		int i = IndiceDoPedido(tela, "Expand_Body:1");
		if (i >= 0) tela.ClicarDeTeste(i);
		Conferir(i >= 0 && tela.UltimoPedido == "Expand_Body:1" && !tela.Visivel,
				 $"T5b. o clique no Grau 1 manda o grau e a janela fecha ['{tela.UltimoPedido}']");
		await Quadros(10);
		cli.SendHabilidade("Expand_Body:0");   // o corpo relaxa: o resto do robo nao precisa dele inflado
		await Quadros(10);
	}

	// =====================================================================
	// T6. GRAVAR E DIZER UMA FRASE
	// =====================================================================
	private async Tarefa AsFrases(TelaDeEscolha tela)
	{
		bool abriu = await Apertar("Magic_Words", tela);
		await Quadros(3);
		int i = IndiceDoPedido(tela, "Magic_Words:1:");
		if (abriu && i >= 0) tela.ClicarDeTeste(i);
		CaixaDeTexto? caixa = tela.CaixaAberta;
		caixa?.DigitarDeTeste(Frase);
		caixa?.ConfirmarDeTeste();
		bool gravou = await Ate(() => ChatTem("frase 1 gravada: '" + Frase + "'"), 3);
		Conferir(caixa != null && gravou, "T6. Palavras Magicas: o Gravar a frase 1 abre a caixa, e o que se escreve nela fica gravado");

		abriu = await Apertar("Magic_Words", tela);
		await Quadros(3);
		int d = IndiceDoPedido(tela, "Phrase_1");
		List<Label> textos = d >= 0 ? TelaDeEscolha.TextosDe(tela.Botoes[d]) : [];
		Conferir(abriu && textos.Count == 2 && textos[0].Text == "Dizer a frase 1" && textos[1].Text == Frase
				 && textos[1].AutoTranslateMode == Node.AutoTranslateModeEnum.Disabled,
				 $"T6b. ...e o aperto seguinte tem o botao Dizer a frase 1, com a frase embaixo, crua [{textos.Count} texto(s)]");
		Fotografar("user://telepatia-6-frases.png");
		tela.Fechar();
		await Quadros(2);
	}

	// =====================================================================
	// T7. OBSERVAR
	// =====================================================================
	private async Tarefa AObservacao(TelaDeEscolha tela, int ouvinte)
	{
		bool abriu = await Apertar("Observe", tela);
		await Quadros(3);
		int i = IndiceDoPedido(tela, "Observe:#" + ouvinte);
		Fotografar("user://telepatia-7-observar.png");
		if (abriu && i >= 0) tela.ClicarDeTeste(i);
		bool projetou = await Ate(() => ChatTem("voce projeta a mente ate Ouvinte"), 3);
		Conferir(i >= 0 && projetou, "T7. Observar: a janela tem o Ouvinte, e o clique nele projeta a mente ate ele");

		int antes = tela.Recebidas;
		Verbos.PorChave("hab:Observe")?.Acionar?.Invoke();
		bool soltou = await Ate(() => ChatTem("voce volta a olhar pelos proprios olhos."), 3);
		await Quadros(4);
		Conferir(projetou && soltou && tela.Recebidas == antes && !tela.Visivel,
				 "T7b. ...e apertar Observar de novo solta a projecao, sem abrir janela");
	}

	// =====================================================================
	// T8. A IDADE DO RESTORE_YOUTH (a janela direta com o teclado)
	// =====================================================================
	private async Tarefa AIdade(Jandirus.Server.GameServer srv, GameClient cli, TelaDeEscolha tela)
	{
		Conferir(srv.PalcoTele_Marcar(cli.LocalId), "(montagem) quem joga marca o Ouvinte, colado nele");
		await Quadros(10);
		bool abriu = await Apertar("Restore_Youth", tela);
		await Quadros(3);
		TecladoNumerico? teclado = tela.TecladoAberto;
		bool faixa = tela.Escolha is { Direta: true, Opcoes: [{ Min: 0, Max: 25 }] };
		Conferir(abriu && teclado != null && tela.Visivel && !tela.ListaNaTela && faixa,
				 "T8. Restaurar a Juventude com o Ouvinte marcado: a janela DIRETA abre o teclado da idade, de 0 a 25, sem lista");
		Fotografar("user://telepatia-8-idade.png");
		teclado?.ApertarTecla("1");
		teclado?.ApertarTecla("4");
		teclado?.ApertarTecla("Confirmar");
		bool ofereceu = await Ate(() => ChatTem("voce oferece a Ouvinte voltar aos 14 anos"), 3);
		Conferir(teclado != null && tela.UltimoPedido == "Restore_Youth:14" && !tela.Visivel && ofereceu,
				 $"T8b. ...e o 14 confirmado manda a idade, a janela fecha e a oferta vai ['{tela.UltimoPedido}']");
	}

	// =====================================================================
	// T9. A JANELA DIRETA DA TELEPATHY
	// =====================================================================
	private async Tarefa AJanelaDireta(Jandirus.Server.GameServer srv, GameClient cli, TelaDeEscolha tela)
	{
		// a caixa da LISTA aberta antes: a janela direta chega por cima dela, e a caixa velha sai no mesmo quadro em que a nova entra
		bool comCaixa = await Apertar("Telepathy", tela);
		int i = IndiceDoPedido(tela, $"Telepathy:#{srv.PalcoTele_Ouvinte()}:");
		if (comCaixa && i >= 0) tela.ClicarDeTeste(i);
		CaixaDeTexto? daLista = tela.CaixaAberta;

		// o nome sem a mensagem -- o caminho por nome que as bancadas antigas usam: o servidor responde com a janela direta
		int antes = tela.Recebidas;
		cli.SendHabilidade("Telepathy:Ouvinte");
		bool chegou = await Ate(() => tela.Recebidas > antes, 3);
		await Quadros(3);
		CaixaDeTexto? caixa = tela.CaixaAberta;
		Conferir(chegou && caixa != null && !tela.ListaNaTela && tela.Escolha?.Direta == true,
				 "T9. o nome sem mensagem volta a janela DIRETA da Telepatia: a caixa abre sem a lista");
		Conferir(daLista != null && caixa != null && caixa != daLista && !IsInstanceValid(daLista) && CaixaDeTexto.Digitando,
				 $"T9c. ...por cima da caixa da lista, e a caixa nova continua calando os atalhos do jogo [digitando {CaixaDeTexto.Digitando}]");
		Fotografar("user://telepatia-9-direta.png");
		caixa?.DigitarDeTeste(MensagemDireta);
		caixa?.ConfirmarDeTeste();
		bool ouviu = await Ate(() => srv.PalcoTele_OuvinteOuviu(FimDaMensagemDireta), 3);
		Conferir(caixa != null && ouviu, "T9b. ...e a mensagem escrita nela chega ao Ouvinte");
	}

	// =====================================================================
	// T10. OS CONTRA-EXEMPLOS
	// =====================================================================
	private async Tarefa OsContraExemplos(TelaDeEscolha tela, int ouvinte)
	{
		// comeca com a janela fechada: o que um passo de antes deixou aberto nao conta como "nada abriu"
		tela.Fechar();
		await Quadros(2);
		TelaDeEscolha.NaoAbreDeTeste = true;
		try
		{
			bool chegou = await Apertar("Telepathy", tela);
			await Quadros(4);
			Conferir(chegou && !tela.Visivel, "T10. (defeito injetado: a escolha chega e a janela nao abre) a regua de T1 REPROVA -- chegou e nada abriu");
		}
		finally { TelaDeEscolha.NaoAbreDeTeste = false; }

		TelaDeEscolha.SemTextoDeTeste = true;
		try
		{
			bool abriu = await Apertar("Telepathy", tela);
			await Quadros(3);
			int i = IndiceDoPedido(tela, $"Telepathy:#{ouvinte}:");
			if (abriu && i >= 0) tela.ClicarDeTeste(i);
			Conferir(i >= 0 && tela.CaixaAberta == null && tela.UltimoPedido == $"Telepathy:#{ouvinte}:",
					 "T10b. (defeito injetado: a opcao de texto manda o pedido sem perguntar) a regua de T2 REPROVA -- nenhuma caixa, e o pedido vai vazio");
			// o servidor responde ao pedido vazio com a janela direta: ela chega, e o robo a fecha
			int antes = tela.Recebidas;
			await Ate(() => tela.Recebidas > antes, 3);
			tela.Fechar();
		}
		finally { TelaDeEscolha.SemTextoDeTeste = false; }
		await Quadros(2);
	}

	// =====================================================================
	// AS PORTAS
	// =====================================================================
	/// <summary>A skill, pelo mesmo caminho da tecla ligada (o `Acionar` do botao); verdade quando a escolha do servidor chegou.</summary>
	private async System.Threading.Tasks.Task<bool> Apertar(string id, TelaDeEscolha tela)
	{
		int antes = tela.Recebidas;
		Verbos.PorChave("hab:" + id)?.Acionar?.Invoke();
		return await Ate(() => tela.Recebidas > antes, 4);
	}

	/// <summary>A opcao da escolha aberta que manda este pedido (-1 = nenhuma).</summary>
	private static int IndiceDoPedido(TelaDeEscolha tela, string pedido) =>
		tela.Escolha is { } e ? e.Opcoes.FindIndex(o => o.Pedido == pedido) : -1;

	private static bool ChatTem(string trecho) => Chat.LinhasDeTeste().Exists(l => l.Texto.Contains(trecho, StringComparison.Ordinal));

	private static void Tecla(Key k)
	{
		Input.ParseInputEvent(new InputEventKey { Keycode = k, PhysicalKeycode = k, Pressed = true });
		Input.ParseInputEvent(new InputEventKey { Keycode = k, PhysicalKeycode = k, Pressed = false });
	}

	private void Conferir(bool ok, string oque)
	{
		if (ok) { _ok++; _linhas.Add("  OK    " + oque); return; }
		_falhas.Add(oque);
		_linhas.Add("  FALHA " + oque);
	}

	/// <summary>(2026-12-08, o pedido 312) Toda letra das opcoes na tela tem o contorno do botao e e clara (sem opcao, nada a reprovar:
	/// quem cobra a janela aberta e o T5).</summary>
	private static bool LetrasDeBotao(TelaDeEscolha tela) =>
		tela.Botoes.SelectMany(b => TelaDeEscolha.TextosDe(b))
			.All(l => l.GetThemeConstant("outline_size") >= 3 && l.GetThemeColor("font_color").Luminance > 0.7f);

	private void Fotografar(string destino)
	{
		Image? img = GetViewport()?.GetTexture()?.GetImage();
		if (img == null || img.IsEmpty()) { _linhas.Add("  --     sem foto (headless nao renderiza)"); return; }
		string caminho = ProjectSettings.GlobalizePath(destino);
		img.SavePng(caminho);
		_linhas.Add("  --     foto salva em " + caminho);
	}

	private async Tarefa Quadros(int n)
	{
		for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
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

	private void Fechar()
	{
		foreach (string l in _linhas) GD.Print("[diagtelepatia] " + l);
		GD.Print($"[diagtelepatia] PLACAR: {_ok} OK, {_falhas.Count} FALHA(S)");
		GD.Print(_falhas.Count == 0
			? "[diagtelepatia] ===== TUDO OK ====="
			: $"[diagtelepatia] ===== {_falhas.Count} FALHA(S) =====");
		foreach (string f in _falhas) GD.Print("[diagtelepatia]   - " + f);
		GetTree().Quit(_falhas.Count == 0 ? 0 : 1);
	}
}
