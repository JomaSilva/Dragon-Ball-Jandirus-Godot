using Godot;
using Jandirus.Core.Verbos;

namespace Jandirus.Client;

/// <summary>
/// **AS SUGESTOES DE COMANDO DO CHAT** (2026-11-26, o pedido 257). O dono: *"o jogo vai auto completar os comandos com base no q a
/// pessoa ja digitou"*.
///
/// Com a linha de digitar aberta e uma barra na frente, um painel pequeno aparece EM CIMA dela com ate oito sugestoes: primeiro os
/// nomes dos comandos; depois do nome, os valores do argumento em que se esta (quem esta online, as formas, os climas...). TAB
/// aceita a marcada; as SETAS escolhem. O ENTER continua mandando o que esta escrito, sem completar -- o "/s oi" de quem fala
/// nao vira "/sagas".
///
/// SO PRA ADMIN: as sugestoes saem do <see cref="ComandosDoChat.Visiveis"/>, que e vazio pra quem nao e -- e sem sugestao o painel
/// nem aparece, e o TAB e as setas nao sao tocados (o chat de quem nao e admin e o de sempre).
///
/// O PAINEL NAO PEGA FOCO NEM MOUSE: um controle que ganhasse o foco tiraria o do campo, e o campo que perde o foco FECHA a linha
/// (`AoPerderOCampo`). Quem conta o que ele mostra e a linha de digitar.
/// </summary>
public partial class Chat
{
	private const int MaxDeSugestoes = 8;

	private PanelContainer _painelDasSugestoes = null!;
	private VBoxContainer _linhasDasSugestoes = null!;
	private List<Sugestao> _sugestoes = [];
	private int _marcada;

	/// <summary>A lista de quem esta online ja foi pedida nesta abertura da linha? (uma vez por abertura: ela muda devagar)</summary>
	private bool _pediOsNomes;

	/// <summary>Ja ha um refazer das sugestoes marcado pro fim deste quadro? (a rajada do `Verbos.Mudou`: um refazer so)</summary>
	private bool _refazerMarcado;

	// SO PRA BANCADA: quantas vezes as sugestoes foram refeitas, e quantas teclas esta metade consumiu (nao chegaram ao campo nem ao foco)
	private int _refeitas, _teclasConsumidas;

	private readonly StyleBoxFlat _fundoDaMarcada = Tema.Caixa(Tema.PainelAceso, Tema.BordaViva, 3);
	private readonly StyleBoxEmpty _fundoDasOutras = new() { ContentMarginLeft = 4, ContentMarginRight = 4, ContentMarginTop = 4, ContentMarginBottom = 4 };

	/// <summary>Os canais do chat que se escolhem pela barra (sem ela) -- nenhum comando de admin pode ter um destes nomes.</summary>
	internal static IEnumerable<string> NomesDosCanais => Comandos.Select(c => c.Cmd[1..]).Concat(["cargos", "rank"]);

	private void MontarAsSugestoes(Control raiz)
	{
		_painelDasSugestoes = new PanelContainer { Name = "SugestoesDoChat", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
		_painelDasSugestoes.AddThemeStyleboxOverride("panel", Tema.Caixa(new Color(0.05f, 0.06f, 0.09f, 0.94f), Tema.Borda, 6));
		raiz.AddChild(_painelDasSugestoes);

		_linhasDasSugestoes = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		_linhasDasSugestoes.AddThemeConstantOverride("separation", 1);
		_painelDasSugestoes.AddChild(_linhasDasSugestoes);

		_entrada.TextChanged += _ => AtualizarAsSugestoes();
		// QUEM DEIXA DE SER ADMIN COM A LINHA ABERTA deixa de ver no mesmo quadro (o `Verbos.Mudou` dispara na troca do bit)
		Verbos.Mudou += AoMudaremOsVerbs;
		if (GameClient.Instance is { } cli)
		{
			cli.OnlineMudou += AtualizarAsSugestoes;
			cli.ContasMudaram += AtualizarAsSugestoes;
		}
	}

	/// <summary>
	/// O REGISTRO DE VERBS MUDOU. Ele muda em RAJADA: o `Habilidades.Montar` limpa tudo e registra o catalogo inteiro de novo, um
	/// `Mudou` por verb (centenas, a cada skill ou marco ganho). Refazer o painel a cada um engasgava o quadro e devolvia a marca das
	/// setas pra primeira sugestao; aqui a rajada inteira vira UM refazer, no fim do quadro. Com a linha fechada nao ha o que refazer.
	/// </summary>
	private void AoMudaremOsVerbs()
	{
		if (_refazerMarcado || !Digitando) return;
		_refazerMarcado = true;
		Callable.From(() =>
		{
			_refazerMarcado = false;
			AtualizarAsSugestoes();
		}).CallDeferred();
	}

	/// <summary>O `_ExitTree` desta metade.</summary>
	private void SoltarAsSugestoes()
	{
		Verbos.Mudou -= AoMudaremOsVerbs;
		if (GameClient.Instance is not { } cli) return;
		cli.OnlineMudou -= AtualizarAsSugestoes;
		cli.ContasMudaram -= AtualizarAsSugestoes;
	}

	/// <summary>
	/// REFAZ AS SUGESTOES pro que esta escrito agora. Chamado quando o texto muda (pelo teclado, e por quem escreve por codigo: o
	/// `Text =` nao dispara o `TextChanged`), quando a linha abre, quando chega a lista de quem esta online e quando os verbs mudam.
	/// </summary>
	private void AtualizarAsSugestoes()
	{
		if (!IsInstanceValid(_painelDasSugestoes)) return;
		_refeitas++;
		string linha = _entrada.Text;
		List<ComandoDeAdmin> visiveis = Digitando && linha.StartsWith('/') ? ComandosDoChat.Visiveis() : [];
		_sugestoes = visiveis.Count == 0 ? [] : ComandosDeAdmin.Sugerir(linha, visiveis, ComandosDoChat.Valores, MaxDeSugestoes);
		_marcada = 0;

		// QUEM ESTA ONLINE (e as contas): pedido ao servidor na primeira barra de cada abertura. So admin chega aqui com comando visivel.
		if (visiveis.Count > 0 && !_pediOsNomes && GameClient.Instance is { } cli)
		{
			_pediOsNomes = true;
			cli.SendVerbo("admin_online");
			if (cli.Contas.Count == 0) cli.SendVerbo("admin_contas");
		}

		foreach (Node velha in _linhasDasSugestoes.GetChildren()) { _linhasDasSugestoes.RemoveChild(velha); velha.QueueFree(); }
		// DEPOIS DO NOME, o uso do comando em cima da lista: o admin ve o que ainda falta escrever -- MESMO SEM SUGESTAO NENHUMA (a
		// mensagem do `/pm`, a forca do `/weather`): e onde nao ha o que escolher que o uso mais faz falta.
		bool noNome = !linha.Contains(' ');
		ComandoDeAdmin? lido = noNome ? null : ComandosDeAdmin.Ler(linha, visiveis).Comando;
		_painelDasSugestoes.Visible = _sugestoes.Count > 0 || lido != null;
		if (!_painelDasSugestoes.Visible) return;
		if (lido != null)
			_linhasDasSugestoes.AddChild(LetraDaSugestao($"{ComandosDoChat.Uso(lido)}  --  {Idioma.T(lido.Descricao)}", Tema.TextoFraco, 12, doJogo: true));

		foreach (Sugestao s in _sugestoes)
		{
			var caixa = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
			var dentro = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
			dentro.AddThemeConstantOverride("separation", 10);
			// o nome de um comando leva os argumentos dele ao lado (na lingua da tela); um valor vai como e
			dentro.AddChild(LetraDaSugestao(s.Comando is { } doNome ? s.Texto + ComandosDoChat.Argumentos(doNome) : s.Texto, Tema.Texto, 14));
			// a explicacao de um comando e texto do jogo (passa pelo tradutor); a dica de um valor ja vem pronta (a zona, o nome de um planeta)
			if (s.Detalhe.Length > 0) dentro.AddChild(LetraDaSugestao(noNome ? Idioma.T(s.Detalhe) : s.Detalhe, Tema.TextoFraco, 12, doJogo: noNome));
			caixa.AddChild(dentro);
			_linhasDasSugestoes.AddChild(caixa);
		}
		if (_sugestoes.Count > 0) _linhasDasSugestoes.AddChild(LetraDaSugestao(Idioma.T("Tab completa  ·  setas escolhem"), Tema.TextoFraco, 11));
		PintarAMarcada();
		// A POSICAO DEPOIS DO ARRANJO: a linha de digitar acabou de aparecer (ou de mudar), e o retangulo dela so vale no fim do quadro.
		CallDeferred(nameof(PorAsSugestoesNoLugar));
	}

	private static Label LetraDaSugestao(string texto, Color cor, int tamanho, bool doJogo = false)
	{
		// TEXTO PRONTO: o nome de um jogador nao e pra o tradutor da engine mexer
		var l = new Label { Text = texto, AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled, MouseFilter = Control.MouseFilterEnum.Ignore };
		// (2026-12-17, o pedido 424) So o uso e a descricao do comando permitem ajustar a pontuacao. Os nomes permanecem literais.
		if (doJogo) l.AutoTranslateMode = Node.AutoTranslateModeEnum.Inherit;
		l.AddThemeColorOverride("font_color", cor);
		l.AddThemeFontSizeOverride("font_size", tamanho);
		return l;
	}

	/// <summary>As caixas das sugestoes, na ordem delas (sem a linha do uso e sem o rodape).</summary>
	private IEnumerable<PanelContainer> CaixasDasSugestoes() => _linhasDasSugestoes.GetChildren().OfType<PanelContainer>();

	private void PintarAMarcada()
	{
		int i = 0;
		foreach (PanelContainer caixa in CaixasDasSugestoes())
			caixa.AddThemeStyleboxOverride("panel", i++ == _marcada ? _fundoDaMarcada : _fundoDasOutras);
	}

	/// <summary>O painel fica colado EM CIMA da linha de digitar, do tamanho do que mostra.</summary>
	private void PorAsSugestoesNoLugar()
	{
		if (!IsInstanceValid(_painelDasSugestoes) || !_painelDasSugestoes.Visible) return;
		Vector2 tamanho = _painelDasSugestoes.GetCombinedMinimumSize();
		Rect2 linha = _rodape.GetGlobalRect();
		_painelDasSugestoes.Size = tamanho;
		_painelDasSugestoes.GlobalPosition = new Vector2(linha.Position.X, Math.Max(0, linha.Position.Y - tamanho.Y - 4));
	}

	private void EsconderAsSugestoes()
	{
		_sugestoes = [];
		_pediOsNomes = false;
		_painelDasSugestoes.Visible = false;
	}

	/// <summary>
	/// TAB E AS SETAS, com sugestao na tela. Verdadeiro = a tecla era daqui (quem chama a consome, e ela nao chega ao campo nem ao
	/// foco da interface). A tecla SEGURADA (a repeticao) tambem passa por aqui: a seta anda de novo; o Tab so e engolido.
	///
	/// SEM SUGESTAO NENHUMA as teclas seguem como sempre -- menos o TAB na linha de comando de um admin ("/pm Goku ", onde nao ha o que
	/// completar): o chat ensina "Tab completa", e o Tab solto ia pro foco da interface, que tira o foco do campo e fecha a linha.
	/// </summary>
	private bool TeclaDasSugestoes(InputEventKey k)
	{
		bool daqui = TeclaEDasSugestoes(k);
		if (daqui) _teclasConsumidas++;
		return daqui;
	}

	private bool TeclaEDasSugestoes(InputEventKey k)
	{
		if (_sugestoes.Count == 0) return k.Keycode == Key.Tab && _entrada.Text.StartsWith('/') && Verbos.SouAdmin;
		switch (k.Keycode)
		{
			case Key.Tab:
				if (!k.Echo) AceitarASugestao();
				return true;
			case Key.Up:
				_marcada = (_marcada + _sugestoes.Count - 1) % _sugestoes.Count;
				PintarAMarcada();
				return true;
			case Key.Down:
				_marcada = (_marcada + 1) % _sugestoes.Count;
				PintarAMarcada();
				return true;
			default:
				return false;
		}
	}

	/// <summary>
	/// A sugestao marcada vira a linha (ate onde ela vai), e as sugestoes se refazem pro argumento seguinte. So com o cursor NO FIM
	/// da linha: as sugestoes completam o fim dela, e quem voltou pra corrigir o meio perderia o que vem depois.
	/// </summary>
	private void AceitarASugestao()
	{
		string nova = _sugestoes[_marcada].Linha;
		if (_entrada.CaretColumn != _entrada.Text.Length || nova.Length > _entrada.MaxLength) return;
		_entrada.Text = nova;
		_entrada.CaretColumn = nova.Length;
		AtualizarAsSugestoes();
	}

	// =====================================================================
	// SUPERFICIE DE BANCADA (`--diagadmin`)
	// =====================================================================
	/// <summary>As sugestoes na tela agora, na ordem (vazia = o painel esta escondido).</summary>
	public IReadOnlyList<Sugestao> SugestoesDeTeste => _sugestoes;

	/// <summary>Qual esta marcada.</summary>
	public int MarcadaDeTeste => _marcada;

	/// <summary>Quantas vezes as sugestoes foram refeitas desde que o chat nasceu.</summary>
	public int RefeitasDeTeste => _refeitas;

	/// <summary>Quantas teclas (Tab, setas) as sugestoes consumiram desde que o chat nasceu.</summary>
	public int TeclasConsumidasDeTeste => _teclasConsumidas;

	/// <summary>Qual caixa de sugestao esta PINTADA como a marcada (-1 = nenhuma, ou mais de uma).</summary>
	public int CaixaPintadaDeTeste
	{
		get
		{
			List<int> pintadas = [.. CaixasDasSugestoes().Select((caixa, i) => (caixa, i))
				.Where(x => x.caixa.GetThemeStylebox("panel") == _fundoDaMarcada).Select(x => x.i)];
			return pintadas.Count == 1 ? pintadas[0] : -1;
		}
	}

	/// <summary>O retangulo do painel das sugestoes na tela, ou nulo com ele escondido.</summary>
	public Rect2? PainelDasSugestoesDeTeste => _painelDasSugestoes.Visible ? _painelDasSugestoes.GetGlobalRect() : null;

	/// <summary>O que o painel das sugestoes ESCREVE na tela, rotulo por rotulo e de cima pra baixo (vazio com ele escondido).</summary>
	public List<string> TextosDasSugestoesDeTeste()
	{
		var textos = new List<string>();
		if (!_painelDasSugestoes.Visible) return textos;
		foreach (Node linha in _linhasDasSugestoes.GetChildren())
		{
			if (linha is Label solta) textos.Add(solta.Text);
			else textos.AddRange(linha.GetChild(0).GetChildren().OfType<Label>().Select(l => l.Text));
		}
		return textos;
	}

	/// <summary>O retangulo da linha de digitar na tela.</summary>
	public Rect2 LinhaDeDigitarDeTeste => _rodape.GetGlobalRect();

	/// <summary>Manda o que esta escrito, como o ENTER no campo.</summary>
	public void EnviarDeTeste() { if (Digitando) Enviar(_entrada.Text); }

	/// <summary>Tira o foco do campo, como o clique fora dele: a linha fecha e o que estava escrito fica guardado (`AoPerderOCampo`).</summary>
	public void SoltarOFocoDeTeste() => _entrada.ReleaseFocus();

	/// <summary>Poe o cursor da linha de digitar nesta coluna.</summary>
	public void CursorDeTeste(int coluna) => _entrada.CaretColumn = coluna;

	/// <summary>Abre a linha de digitar com este comeco, como a tecla que a abre.</summary>
	public void AbrirDeTeste(string comeco) => Abrir(comeco);

	/// <summary>O gesto inteiro de quem digita uma linha e aperta ENTER: abre (com a barra, se a linha comeca com ela), escreve e manda.</summary>
	public void DigitarEEnviarDeTeste(string linha)
	{
		Abrir(linha.StartsWith('/') ? "/" : "");
		_entrada.Text = linha;
		_entrada.CaretColumn = linha.Length;
		Enviar(linha);
	}
}
