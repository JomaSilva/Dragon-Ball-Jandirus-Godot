using Godot;
using Jandirus.Net;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

/// <summary>
/// O ROBO DO TEMPO PARADO DO GULDO (`--diagtempo`, 2026-11-05, o pedido 230) -- *"todos ficam com as cores do jogo (menos a UI do jogo)
/// puxado pro marrom, ao parar o tempo so ele pode se mover"*. Na Terra, num corredor limpo: a foto de antes; o Guldo nasce ja parando o tempo
/// (a porta de producao, `PararOTempo`); a foto parada -- o mundo virou o sepia do que era, e a barra de Ki do HUD continua a mesma (amarela
/// desde o pedido 277, 2026-12-01; era azul); a tecla de andar nao move o meu boneco, e o Guldo anda;
/// quando o tempo volta, a cor volta e eu ando. A REGUA DE PIXEL: a media de um trecho do mundo
/// (acima do fotografo, longe dos paineis e do caminho do Guldo) contra o sepia da mesma media na foto de antes (a conta do shader), e a da
/// barra de Ki contra ela mesma.
/// </summary>
public partial class RoboDoTempoParado : Node
{
	private readonly List<string> _linhas = [];
	private readonly List<string> _falhas = [];

	private static GameClient? C => GameClient.Instance;
	private static Jandirus.Server.GameServer? S => Jandirus.Server.GameServer.Instance;
	private const float T = 32f;

	/// <summary>O trecho do mundo medido, na tela de 1280x720: acima do fotografo (dois tiles e pouco), entre os dois paineis do alto.</summary>
	private static readonly Rect2I TrechoDoMundo = new(400, 175, 500, 50);

	/// <summary>A forca do marrom (a `forca` do `TempoParado.gdshader`).</summary>
	private const float Forca = 0.85f;

	private void Conferir(bool ok, string oque)
	{
		_linhas.Add((ok ? "  ok    " : "  FALHA ") + oque);
		if (!ok) _falhas.Add(oque);
	}

	public override void _Ready() => _ = Rodar();

	private async Tarefa Rodar()
	{
		try { await Percurso(); }
		catch (Exception e) { Conferir(false, $"o roteiro correu ate o fim sem excecao ({e.GetType().Name}: {e.Message})"); GD.Print(e.ToString()); }
		Fechar();
	}

	private async Tarefa Percurso()
	{
		bool pronto = await Ate(() => C is { Connected: true, LocalId: > 0 } && World.Instancia != null && S != null && Hud.Instancia != null, 60);
		Conferir(pronto, "em 60 s o cliente conectou, o mundo nasceu, e o servidor esta neste processo");
		if (!pronto || C is not { } cli || S is not { } srv) return;
		int eu = cli.LocalId;
		// O AQUECIMENTO ANTES DA CENA: no c3 o ensaio dos efeitos de ki (9 s de pipelines) caiu no meio da parada, os quadros ficaram longos
		// e a espera da volta acabou antes de o cliente ler o desliga
		await Ate(() => Aquecimento.Terminou && Aquecimento.Ensaiou, 45);
		await Segundos(1.5);
		GD.Print("[dtempo] ===== O TEMPO PARADO DO GULDO (dono, 2026-11-05, o pedido 230) =====");
		srv.EmbateDeFoto_CeuLimpo(eu);
		bool foi = srv.PalcoTP_Preparar(eu);
		// A ZONA NA TELA ANTES DA FOTO DE ANTES: na segunda passada do c3 ela saiu preta (a tela de carregamento ainda no ar)
		var terra = Jandirus.Core.World.ZoneKey.Premade("Earth");
		foi = foi && await Ate(() => cli.Zone.Equals(terra) && World.Instancia?.ZonaMontadaDeTeste == terra.Hash && TelaDeCarregamento.Instancia?.NoAr != true, 25);
		await Segundos(3.0);   // a zona nova assenta na tela
		Conferir(foi, "(montagem) o fotografo foi pra um corredor limpo da Terra");

		// ---------------------------------------------------------------- T1: antes
		Fotografar("user://dtempo-1-antes.png");
		Image? antes = Tela();
		Rect2I barra = TrechoDaBarraDeKi(antes);

		// ---------------------------------------------------------------- T2: o Guldo para o tempo
		int guldo = srv.PalcoTP_GuldoParaOTempo(eu);
		bool efeito = guldo != 0 && await Ate(() => cli.EfeitosAtivos.Contains(Protocol.EfeitoDoTempoParado), 3);
		await Ate(() => Remoto(guldo) != null, 2);
		Vector2 guldoDe = Remoto(guldo)?.GlobalPosition ?? default;
		await Segundos(0.4);
		Fotografar("user://dtempo-2-o-tempo-para.png");
		Image? parada = Tela();
		if (antes == null || parada == null) { Conferir(false, "(montagem) a tela foi lida (headless nao renderiza)"); return; }
		Color mundoAntes = Media(antes, TrechoDoMundo), mundoParado = Media(parada, TrechoDoMundo), esperado = Sepia(mundoAntes);
		Color barraAntes = Media(antes, barra), barraParada = Media(parada, barra);
		Conferir(efeito && Distancia(mundoParado, esperado) < 0.06f && Distancia(mundoParado, mundoAntes) > 0.04f,
				 "T2a. **O MUNDO PUXADO PRO MARROM** (*\"todos ficam com as cores do jogo [...] puxado pro marrom\"*): o efeito chegou, e o trecho do mundo "
				 + $"virou o sepia do que era [efeito {efeito}; antes {Rgb(mundoAntes)}; parado {Rgb(mundoParado)}; o sepia de antes {Rgb(esperado)}]");
		// (2026-12-01, o pedido 277) a barra de Ki virou AMARELA (cinco gomos; o trecho e o miolo do primeiro, `Tema.KiDeLutaFundo`): a cor
		// cobrada na foto de antes passou de azul a amarelo (o vermelho e o verde bem acima do azul -- prova que o trecho e mesmo a barra), e
		// a foto parada continua tendo de ser a MESMA (< 0,03): o sepia levaria o azul do miolo de 0,10 a ~0,44
		Conferir(efeito && barraAntes.R > barraAntes.B + 0.15f && barraAntes.G > barraAntes.B + 0.15f && Distancia(barraParada, barraAntes) < 0.03f,
				 "T2b. **...MENOS A UI DO JOGO** (*\"(menos a UI do jogo)\"*): a barra de Ki do HUD continua do amarelo de antes "
				 + $"[antes {Rgb(barraAntes)}; parada {Rgb(barraParada)}; trecho {barra}]");

		// ---------------------------------------------------------------- T3: eu nao ando
		float andei = await SegurarD(0.5);
		string porQue = World.Instancia?.PorQueOCorpoNaoAnda ?? "";
		Conferir(andei < 2f && porQue.Contains("tempo parou", StringComparison.Ordinal),
				 "T3. **EU NAO ANDO** (*\"so ele pode se mover\"*): a tecla de andar nao move o meu boneco, e ele sabe por que "
				 + $"[andei {andei:0.#} px; por que nao anda \"{porQue}\"]");

		// ---------------------------------------------------------------- T4: o Guldo anda
		await Segundos(0.3);
		Vector2 guldoAgora = Remoto(guldo)?.GlobalPosition ?? guldoDe;
		Fotografar("user://dtempo-3-o-guldo-anda.png");
		Conferir(guldoAgora.DistanceTo(guldoDe) >= T,
				 $"T4. **SO O GULDO SE MOVE**: com o tempo parado ele anda ate as minhas costas [{guldoAgora.DistanceTo(guldoDe) / T:0.##} tiles]");

		// ---------------------------------------------------------------- T5: o tempo volta
		// (c4) ATE 12 S, medindo: no c3 o servidor escreveu "o tempo volta a correr" e o efeito nao saiu do cliente em 5 s
		double esperouDe = Time.GetTicksMsec() / 1000.0;
		bool voltou = await Ate(() => !cli.EfeitosAtivos.Contains(Protocol.EfeitoDoTempoParado), 12);
		double esperou = Time.GetTicksMsec() / 1000.0 - esperouDe;
		_linhas.Add($"  --     a espera da volta: {esperou:0.0} s de parede; {srv.PalcoTP_SegundosDaParada():0.0} s do mundo desde a parada; "
					+ $"tempo parado no servidor {srv.PalcoTP_TempoParado()}; efeitos no cliente [{string.Join(", ", cli.EfeitosAtivos)}]");
		srv.PalcoTP_TirarOGuldo();
		await Segundos(1.0);
		Fotografar("user://dtempo-4-o-tempo-volta.png");
		Image? depois = Tela();
		Color mundoDepois = depois != null ? Media(depois, TrechoDoMundo) : default;
		float andeiDepois = await SegurarD(0.5);
		Conferir(voltou && depois != null && Distancia(mundoDepois, mundoAntes) < 0.05f && andeiDepois > 8f,
				 "T5. **EM TRES SEGUNDOS O TEMPO VOLTA**: o efeito sai, a cor do mundo volta a de antes e a tecla anda de novo "
				 + $"[voltou {voltou}; antes {Rgb(mundoAntes)}; depois {Rgb(mundoDepois)}; andei {andeiDepois:0.#} px]");
	}

	// =====================================================================
	// A REGUA DE PIXEL
	// =====================================================================
	private Image? Tela()
	{
		Image? img = GetViewport()?.GetTexture()?.GetImage();
		return img == null || img.IsEmpty() ? null : img;
	}

	/// <summary>
	/// A cor da barra de Ki do HUD, em pixels da foto: o MIOLO do primeiro gomo (cheio em qualquer Ki acima de um quinto, e de uma cor so,
	/// `Tema.KiDeLutaFundo`, que o halo do Ki a 100% nao alcanca). (2026-12-01, o pedido 277) Era a ponta esquerda do no da barra (x+4, 6 px
	/// acima do pe, 36 x 4), o trilho azul; a barra virou cinco gomos, e aquele trecho agora mistura a capsula, o miolo e o vao entre os
	/// dois primeiros gomos, onde o halo pulsa.
	/// </summary>
	private Rect2I TrechoDaBarraDeKi(Image? foto)
	{
		Hud h = Hud.Instancia!;
		Rect2 r = h.BarraDeKi.MioloDoGomoNaTelaDeTeste(0);
		r.Position -= h.Offset;   // a porta conta a camada do HUD; aqui o lugar do painel e o de sempre (a `Offset` e zero fora da cutscene)
		Vector2 visivel = GetViewport().GetVisibleRect().Size;
		float kx = foto != null ? foto.GetWidth() / visivel.X : 1f, ky = foto != null ? foto.GetHeight() / visivel.Y : 1f;
		return new Rect2I((int)(r.Position.X * kx), (int)(r.Position.Y * ky), Math.Max(1, (int)(r.Size.X * kx)), Math.Max(1, (int)(r.Size.Y * ky)));
	}

	private static Color Media(Image img, Rect2I r)
	{
		double rr = 0, gg = 0, bb = 0;
		int n = 0;
		for (int y = r.Position.Y; y < r.End.Y; y++)
			for (int x = r.Position.X; x < r.End.X; x++)
			{
				if (x < 0 || y < 0 || x >= img.GetWidth() || y >= img.GetHeight()) continue;
				Color c = img.GetPixel(x, y);
				rr += c.R;
				gg += c.G;
				bb += c.B;
				n++;
			}
		return n == 0 ? new Color(0, 0, 0) : new Color((float)(rr / n), (float)(gg / n), (float)(bb / n));
	}

	/// <summary>A conta do `TempoParado.gdshader`: a matriz do sepia, misturada `Forca` com a cor de antes.</summary>
	private static Color Sepia(Color c)
	{
		float r = Math.Min(1f, 0.393f * c.R + 0.769f * c.G + 0.189f * c.B);
		float g = Math.Min(1f, 0.349f * c.R + 0.686f * c.G + 0.168f * c.B);
		float b = Math.Min(1f, 0.272f * c.R + 0.534f * c.G + 0.131f * c.B);
		return new Color(c.R + (r - c.R) * Forca, c.G + (g - c.G) * Forca, c.B + (b - c.B) * Forca);
	}

	private static float Distancia(Color a, Color b) => Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));

	private static string Rgb(Color c) => $"({(int)(c.R * 255)},{(int)(c.G * 255)},{(int)(c.B * 255)})";

	private static Node2D? Remoto(int id) => World.Instancia?.FindChild($"Remoto{id}", true, false) as Node2D;

	// =====================================================================
	// AS MAOS
	// =====================================================================
	private static void Tecla(Key k, bool apertada) =>
		Input.ParseInputEvent(new InputEventKey { Keycode = k, PhysicalKeycode = k, Pressed = apertada });

	/// <summary>Segura o D e devolve o maior deslocamento do meu boneco na tela (o passo previsto e o corrigido contam).</summary>
	private async System.Threading.Tasks.Task<float> SegurarD(double segundos)
	{
		Vector2 de = World.Instancia?.PosicaoLocal ?? default;
		float maior = 0;
		Tecla(Key.D, true);
		double fim = Time.GetTicksMsec() / 1000.0 + segundos;
		while (Time.GetTicksMsec() / 1000.0 < fim)
		{
			maior = Math.Max(maior, (World.Instancia?.PosicaoLocal ?? de).DistanceTo(de));
			await Quadros(1);
		}
		Tecla(Key.D, false);
		await Quadros(2);
		return maior;
	}

	private void Fotografar(string destino)
	{
		Image? img = Tela();
		if (img == null) { _linhas.Add("  --     sem foto (headless nao renderiza)"); return; }
		string caminho = ProjectSettings.GlobalizePath(destino);
		img.SavePng(caminho);
		_linhas.Add("  --     foto salva em " + caminho);
	}

	private async Tarefa Quadros(int n)
	{
		for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
	}

	private async Tarefa Segundos(double s)
	{
		double fim = Time.GetTicksMsec() / 1000.0 + s;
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

	private void Fechar()
	{
		foreach (string l in _linhas) GD.Print("[dtempo] " + l);
		GD.Print(_falhas.Count == 0 ? "[dtempo] ===== TUDO OK =====" : $"[dtempo] ===== {_falhas.Count} FALHA(S) =====");
		foreach (string f in _falhas) GD.Print("[dtempo]   - " + f);
		GetTree().Quit(_falhas.Count == 0 ? 0 : 1);
	}
}
