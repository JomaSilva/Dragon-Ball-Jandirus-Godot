using Godot;
using Jandirus.Core.Lingua;

namespace Jandirus.Client;

/// <summary>
/// (2026-12-14, o pedido 376) A aba, a tecla e o verb abrem o mesmo livro. O texto vale pra todos os personagens.
/// A marca de leitura fica neste menu, entre uma abertura e outra, e vai embora com ele ao sair do mundo.
/// </summary>
public partial class MenuJogo
{
	public const string AbaDoGuia = "Guia";
	public const string VerboDoGuia = "Guia do Jogo";
	public const string FraseDoVerboDoGuia = "Abre o guia do jogo com dicas sobre os atributos, as raças e o que fazer no mundo.";
	public const string VoltarDoGuia = "‹  todas as seções";
	public const string AnteriorDoGuia = "‹  Anterior";
	public const string ProximaDoGuia = "Próxima  ›";
	public const string ArquivoDoGuia = "res://Assets/Data/guia.json";

	public static GuiaDoJogo LerOGuia() => GuiaDoJogo.Parse(Godot.FileAccess.GetFileAsString(ArquivoDoGuia));

	private static GuiaDoJogo? _guia;
	private static GuiaDoJogo Guia => _guia ??= LerOGuia();
	private string _secaoDoGuia = "";
	public string SecaoDoGuiaDeTeste => _secaoDoGuia;

	// AoFicha ja pede o redesenho. Andar e virar deixam o texto intacto, religar uma tecla citada muda a assinatura.
	private static string NomesDasTeclasDoGuia() => string.Join(",", Guia.TeclasCitadas().Select(Teclas.NomeDaAcao));
	private string ExtraDaAssinaturaDoGuia() => $"{_busca.Text.Trim()}|{_secaoDoGuia}|{NomesDasTeclasDoGuia()}" + BuscaNaAbaDoGuia();

	// Uma busca tambem mostra acoes e tecnicas, que podem mudar com a aba aberta. A leitura por si so nao as enumera.
	private string BuscaNaAbaDoGuia()
	{
		string termo = _busca.Text.Trim();
		if (termo.Length == 0) return "";
		string acoes = string.Join("|", Verbos.Buscar(termo).Select(v => v.Nome + (v.PodeAgora ? '+' : '-')));
		return "|" + acoes + "|" + AssinaturaDeSkills("Skills");
	}

	private void AlternarOGuia()
	{
		if (Visible && _aba == AbaDoGuia && _busca.Text.Trim().Length == 0) Fechar();
		else AbrirNoGuia();
	}

	/// <summary>A busca indica uma secao. A tecla e o verb retomam a leitura sem montar a aba anterior no caminho.</summary>
	public void AbrirNoGuia(string secao = "")
	{
		bool mudou = secao.Length > 0 || _aba != AbaDoGuia || _busca.Text.Length > 0;
		_busca.ReleaseFocus();
		_busca.Text = "";
		if (secao.Length > 0) _secaoDoGuia = secao;
		if (_aba != AbaDoGuia)
		{
			FecharArvore();
			_aba = AbaDoGuia;
		}
		if (Visible) Redesenhar(); else Abrir();
		if (mudou) _ = TopoDoGuia(_secaoDoGuia);
	}

	private void AbrirSecaoDoGuia(string id)
	{
		_busca.ReleaseFocus();
		_secaoDoGuia = id;
		Redesenhar();
		_ = TopoDoGuia(id);
	}

	// A barra serve ao menu inteiro. Depois de assentar a pagina, so a movemos se o leitor ainda esta aqui.
	private async System.Threading.Tasks.Task TopoDoGuia(string id)
	{
		await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		if (!IsInstanceValid(this) || !Visible || _aba != AbaDoGuia || _secaoDoGuia != id || _busca.Text.Trim().Length > 0) return;
		_rolagemDaPagina.ScrollVertical = 0;
	}

	private void AbaGuia()
	{
		GuiaDoJogo guia = Guia;
		int posicao = Array.FindIndex(guia.Secoes, s => s.Id == _secaoDoGuia);
		if (posicao < 0)
		{
			Aviso(guia.Abertura);
			GridContainer grade = Colunas();
			foreach (SecaoDoGuia item in guia.Secoes)
			{
				var corpo = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
				corpo.AddThemeConstantOverride("separation", 2);
				corpo.AddChild(Titulo(item.Titulo));
				Nota(item.Resumo, corpo);
				PanelContainer cartao = CartaoRico(corpo, Tema.Caixa(Tema.PainelClaro, Tema.Borda, 8), () => AbrirSecaoDoGuia(item.Id));
				cartao.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
				cartao.SetMeta("cartao", "guia");
				cartao.SetMeta("guia", item.Id);
				grade.AddChild(cartao);
			}
			return;
		}

		SecaoDoGuia secao = guia.Secoes[posicao];
		var topo = new HBoxContainer();
		topo.AddThemeConstantOverride("separation", 12);
		var voltar = new Button { Text = VoltarDoGuia };
		voltar.Pressed += () => AbrirSecaoDoGuia("");
		topo.AddChild(voltar);
		Label titulo = Titulo(secao.Titulo, Tema.Destaque, 18);
		titulo.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
		titulo.VerticalAlignment = VerticalAlignment.Center;
		topo.AddChild(titulo);
		_conteudo.AddChild(topo);

		foreach (ParteDoGuia parte in secao.Partes)
		{
			VBoxContainer corpo = Cartao(parte.Titulo);
			foreach (TextoDoGuia texto in parte.Textos) Paragrafo(texto, corpo);
		}

		var rodape = new HBoxContainer();
		var anterior = new Button { Text = AnteriorDoGuia, Disabled = posicao == 0 };
		var proxima = new Button { Text = ProximaDoGuia, Disabled = posicao == guia.Secoes.Length - 1 };
		if (!anterior.Disabled) anterior.Pressed += () => AbrirSecaoDoGuia(guia.Secoes[posicao - 1].Id);
		if (!proxima.Disabled) proxima.Pressed += () => AbrirSecaoDoGuia(guia.Secoes[posicao + 1].Id);
		rodape.AddChild(anterior);
		rodape.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
		rodape.AddChild(proxima);
		_conteudo.AddChild(rodape);
	}

	// O rotulo comum acompanha a troca de idioma. O molde identifica o paragrafo mesmo quando muda a tecla.
	private static void Paragrafo(TextoDoGuia t, Control pai)
	{
		var rotulo = new Label
		{
			Text = GuiaDoJogo.Montado(t, Teclas.NomeDaAcao),
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
		};
		rotulo.AddThemeFontSizeOverride("font_size", 13);
		rotulo.AddThemeColorOverride("font_color", Tema.Texto);
		rotulo.SetMeta("guia_texto", t.Molde);
		pai.AddChild(rotulo);
	}

	// A primeira busca prepara os textos, sem criar controles. Cada letra seguinte reaproveita a mesma lista ate mudar a lingua ou uma tecla.
	private string _versaoDaBuscaDoGuia = "";
	private readonly List<(SecaoDoGuia Secao, List<string> Linhas)> _linhasDoGuia = [];

	// Cada aba guarda seus proprios achados, inclusive a busca sem resultados. Mudar a lingua ou uma tecla os invalida.
	// A entrada e a saida da busca continuam por conta da assinatura da aba (inclusive a contraprova da Sense).
	private readonly Dictionary<string, string> _buscasDoGuiaPorAba = [];
	private static string VersaoDaBuscaDoGuia() => Idioma.Atual + "|" + NomesDasTeclasDoGuia();
	private bool BuscaDoGuiaEmDia() => !_buscasDoGuiaPorAba.TryGetValue(_aba, out var versao) || versao == VersaoDaBuscaDoGuia();

	private void PrepararBuscaDoGuia()
	{
		string versao = VersaoDaBuscaDoGuia();
		_buscasDoGuiaPorAba[_aba] = versao;
		if (_versaoDaBuscaDoGuia == versao) return;
		_linhasDoGuia.Clear();
		foreach (SecaoDoGuia secao in Guia.Secoes)
		{
			var linhas = new List<string>();
			void Incluir(string texto)
			{
				linhas.Add(RastroDoSense.Normalizar(texto));
				if (Idioma.EmIngles) linhas.Add(RastroDoSense.Normalizar(Idioma.T(texto)));
			}

			Incluir(secao.Titulo);
			Incluir(secao.Resumo);
			foreach (var parte in secao.Partes)
			{
				Incluir(parte.Titulo);
				foreach (TextoDoGuia texto in parte.Textos) Incluir(GuiaDoJogo.Montado(texto, Teclas.NomeDaAcao));
			}
			_linhasDoGuia.Add((secao, linhas));
		}
		_versaoDaBuscaDoGuia = versao;
	}

	private int AchadosDoGuia(string termo)
	{
		string busca = RastroDoSense.Normalizar(termo);
		if (busca.Length == 0) return 0;
		PrepararBuscaDoGuia();
		int achados = 0;
		foreach ((SecaoDoGuia secao, List<string> linhas) in _linhasDoGuia)
		{
			if (!linhas.Any(linha => linha.Contains(busca, StringComparison.Ordinal))) continue;
			if (achados == 0) Secao(AbaDoGuia);
			var botao = new Button { Text = secao.Titulo, Alignment = HorizontalAlignment.Left, AutowrapMode = TextServer.AutowrapMode.WordSmart };
			botao.Pressed += () => AbrirNoGuia(secao.Id);
			_conteudo.AddChild(botao);
			achados++;
		}
		return achados;
	}
}
