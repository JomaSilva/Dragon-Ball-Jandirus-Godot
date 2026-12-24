using System.Threading.Tasks;
using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Client;

/// <summary>
/// BANCADA DA COR DO RASTRO, DA MIRAGEM E DO RABO (`--diagcorrastro`) -- o item 6 do playtest de 2026-10-10:
///
///   *"o borrao do dash usa a cor base do personagem, entao em Majins que mudaram de cor o efeito fica na cor
///   antiga. O rabo de saiyajin tem o mesmo problema. Os dois devem usar a cor atual e acompanhar mudancas de
///   cor, em todos os clientes. Veja se outros elementos visuais leem a cor base do mesmo jeito."*
///
/// ============================ ELA MEDE PIXEL, E POR ISSO PRECISA DE JANELA ============================
/// A cor de um corpo nao esta na textura: esta nos uniforms de tinta do material de cada camada e no modulate
/// dela. Conferir que "o uniform foi copiado" seria medir a intencao -- este projeto ja catalogou esse cego
/// (uniform escrito nao e pixel desenhado). Aqui o corpo e desenhado num palco proprio (uma `SubViewport` com
/// mundo 2D proprio: sem chao, sem a luz do dia), fotografado, e a COPIA que o jogo larga -- pela mesma
/// `RastroDeCorrida.Largar` e pela mesma `Zanzoken.Deixar` -- e fotografada no mesmo lugar, com o corpo
/// escondido. As duas fotos tem que ser a mesma imagem.
///
/// Rumo ZERO na copia do rastro: as sete amostras do borrao caem no mesmo texel, e o que sobra do shader e so
/// a cor. E a arvore fica PAUSADA: nenhum quadro de animacao troca entre uma foto e a outra, e o esmaecer da
/// copia nao anda.
/// (CORRIGIDO em 2026-12-02: a pausa NAO para o palco -- este robo processa sempre (`ProcessMode.Always`) e os filhos herdam. A
/// familia K mediu a piscada do boneco parado entre duas fotos: quem para o boneco e o `Parar`, e so a familia K o chama (os tres
/// corpos de cima rodam como sempre rodaram). E a MIRAGEM, que se desfaz com o relogio, e parada no nascimento em toda a bancada:
/// ver `DeixarAMiragem`.)
///
/// TRES CORPOS, um por canal de cor que a folha nao tem:
///   * o MAJIN AZUL de roupa tingida ...... (2026-12-17, o pedido 419) pele neutra no corpo, MATIZ na roupa
///   * o MESTICO de cabelo roxo, com rabo .. tinta de soma no cabelo, e a metade dela no rabo
///   * o NAMEKUSEIJIN claro ................ o modulate (o `Brilho` 1,18 do catalogo)
///
/// CADA REGRA TEM O SEU DEFEITO INJETADO: o rastro sem cor, a miragem sem cor e o rabo cru sao o jogo de
/// antes, e a regua tem que reprovar os tres.
///
/// ============================ O RUBRO DO KAIO-KEN (o pedido 279, 2026-12-01) ============================
/// O dono: *"...personagens ao utilizarem qualquer kaioken (mesmo em blue ou na base) fiquem com a cor do
/// personagem (cabelo, corpo, roupas etc) avermelhado pra mostrar q esta no kaioken, alem da aura vermelha q ja
/// tem no jogo"*. A familia K (`ORubroDoKaioken`) chama `vis.Kaioken(true/false)` DIRETO, sem servidor, e mede a
/// CONTA pixel a pixel: `luz = 0,299 r + 0,587 g + 0,114 b; alvo = clamp((1,0 0,16 0,10) * (luz * 1,7 + 0,10));
/// aceso = apagado * 0,3 + alvo * 0,7` -- as constantes escritas A MAO aqui, nunca lidas da producao:
///   * K1/K1b/K1c a conta no corpo inteiro (Saiyajin de cabelo azul-claro -- o que mede o teto do alvo --, roupa em matiz e
///     rabo; (2026-12-17, o pedido 419) Majin de pele neutra; Saiyajin de cabelo preto e gi laranja, o da foto do dono); K2 apagou, voltou;
///   * K3/K3b o rastro sai vermelho e, apagado, volta; K4 a miragem sai vermelha;
///   * K5/K5b a camada que nasce com ele aceso (o rabo, as luvas) ja nasce vermelha;
///   * K6a-d o que nao e o personagem (aureola, barco, colada, silhueta de cena) nao avermelha, nas duas ordens;
///   * K7 o contorno da forma, K8 o lampejo e K11 a ferida (hematoma) ficam na cor deles, por cima do rubro;
///   * K9 o modulate multiplica depois do rubro; K9b o rastro e K9c a miragem do mesmo Namekuseijin escuro tambem (o `brilho` do
///     `Borrao.gdshader` e do `Zanzoken.gdshader` depois do rubro);
///   * K10 a constante da producao e o uniform de cada camada.
/// OS BONECOS DA FAMILIA FICAM PARADOS (`Parar`): o `_Process` deles nao roda. O que a familia usa escreve na hora (o `Kaioken`, o
/// `AuraDaForma` pela fase zero do pulso, o nascimento das camadas); o lampejo, que vive no `_Process`, e escrito
/// direto no material pela K8, e a ferida (que o `World` traz do servidor) direto no material do corpo pela K11.
///
///     Godot --path . --position 1920,0 --resolution 640x360 --semfoco --diagcorrastro
/// </summary>
public partial class RoboDaCorDoRastro : Node
{
	private const int Lado = 192;
	private const float Zoom = 4f;
	private static readonly Vector2 Centro = new(400, 300);
	private static readonly Color Cinza = new(0.5f, 0.5f, 0.5f);

	/// <summary>Niveis (de 255) que um canal pode variar entre duas fotos da MESMA coisa: o arredondamento de 8 bits.</summary>
	private const int Folga = 3;

	private SubViewport _tela = null!;
	private Node2D _palco = null!;
	private VisualCatalog _cat = null!;
	private int _ok, _falhou;

	private void Conferir(bool passou, string oque, string detalhe = "")
	{
		GD.Print($"[corrastro]  {(passou ? "ok   " : "FALHA")}  {oque}{(detalhe.Length == 0 ? "" : $"   [{detalhe}]")}");
		if (passou) _ok++; else _falhou++;
	}

	public override async void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always;
		GD.Print("[corrastro] ==== A COR DO RASTRO, DA MIRAGEM E DO RABO ====");

		if (DisplayServer.GetName() == "headless")
		{
			GD.Print("[corrastro]  FALHA  esta bancada mede PIXEL e precisa de janela: headless nao desenha");
			GD.Print("[corrastro] ===== 1 FALHA(S) =====");
			GetTree().Quit(1);
			return;
		}
		if (VistosDeGente.Catalogo is not { } cat)
		{
			GD.Print("[corrastro]  FALHA  sem visual.json nao ha corpo pra vestir");
			GD.Print("[corrastro] ===== 1 FALHA(S) =====");
			GetTree().Quit(1);
			return;
		}
		_cat = cat;

		try
		{
			MontarOPalco();
			GetTree().Paused = true;
			await Quadros(3);
#if DEBUG
			ProvarRetratos430();
			await Pele419();
			await Roupa470();
#endif
			await OMajinAzul();
			await OMestico();
			await ONamekuseijin();
			await ORubroDoKaioken();
		}
		catch (Exception e)
		{
			Conferir(false, "a bancada rodou ate o fim", e.ToString());
		}
		finally
		{
			BorraoDirecional.SemACorDoCorpoDeTeste = false;
			Zanzoken.MiragemSemACorDoCorpoDeTeste = false;
			CharacterVisual.RaboSemACorDoCabeloDeTeste = false;
			GetTree().Paused = false;
		}

		GD.Print(_falhou == 0
			? $"[corrastro] ===== TUDO OK ({_ok} provas) ====="
			: $"[corrastro] ===== {_falhou} FALHA(S) em {_ok + _falhou} provas =====");
		GetTree().Quit(_falhou == 0 ? 0 : 1);
	}

#if DEBUG
	// (2026-12-18, o pedido 430) Os mesmos bytes do cache antigo, sem tocar no arquivo de quem esta jogando.
	private void ProvarRetratos430()
	{
		try
		{
			var antigo = new LiteNetLib.Utils.NetDataWriter();
			antigo.Put(1);
			antigo.Put(2);
			void Retrato(string nome, string raca, byte corpo, Rgb ki)
			{
				antigo.Put(nome); antigo.Put(raca); antigo.Put("Male");
				antigo.Put(corpo); antigo.Put((byte)0); antigo.PutRgb(null);
				antigo.Put("Bald"); antigo.PutRgb(null); antigo.PutRgb(null);
				antigo.Put((byte)0); antigo.Put((byte)0);
				antigo.PutRgb(null); antigo.PutRgb(ki);
			}
			Retrato("Nilo", "Demon", 113, new Rgb(77, 83, 13));
			Retrato("Taro", "Human", 1, new Rgb(31, 42, 53));
			var lidos = new Dictionary<string, VistosDeGente.Visto>();
			VistosDeGente.LerRetratos430(antigo.CopyData(), lidos);
			bool migrou = lidos.Count == 2 && lidos.TryGetValue("Nilo", out var a) && a.Aparencia is
				{ Corpo: 113, CorKi: { R: 77, G: 83, B: 13 }, CorJanemba: null, CorJanemba2: null }
				&& lidos.TryGetValue("Taro", out var b) && b.Raca == "Human" && b.Aparencia.CorKi is { R: 31, G: 42, B: 53 };
			Conferir(migrou, "(V430.1) os dois retratos do arquivo v1 conservam nome, corpo, Ki e cores padrao");
			if (!migrou) return;

			var ap = lidos["Nilo"].Aparencia;
			ap.CorJanemba = new Rgb(40, 51, 62);
			ap.CorJanemba2 = Rgb.Preto;
			ap.Jovem480 = true;   // (2026-12-23, o pedido 481) a v3 guarda tambem se o corpo e jovem, no fim de cada retrato
			ap.Tamanho = Jandirus.Core.Races.Tamanho.Grande;   // (o pedido 482) e a v4, o tamanho escolhido
			ap.Bebe = ap.CabeloDeVelho = true;   // no mesmo byte dele
			byte[] atual = VistosDeGente.GravarRetratos430(lidos);
			var v2 = new LiteNetLib.Utils.NetDataWriter();   // os mesmos retratos como a v2 os gravava, sem a idade
			v2.Put(2);
			v2.Put(lidos.Count);
			var v3 = new LiteNetLib.Utils.NetDataWriter();   // e como a v3, sem o tamanho
			v3.Put(3);
			v3.Put(lidos.Count);
			foreach ((string nome, VistosDeGente.Visto v) in lidos)
			{
				v2.Put(nome); v2.Put(v.Raca); v2.Put(v.Genero);
				v2.PutAppearance(v.Aparencia);
				v3.Put(nome); v3.Put(v.Raca); v3.Put(v.Genero);
				v3.PutAppearance(v.Aparencia);
				v3.Put(v.Aparencia.Jovem480);
			}
			lidos.Clear();
			VistosDeGente.LerRetratos430(atual, lidos);
			Conferir(new LiteNetLib.Utils.NetDataReader(atual).GetInt() == 4 && lidos.Count == 2
				&& lidos.TryGetValue("Nilo", out var novo) && novo.Aparencia is
				{ Corpo: 113, Jovem480: true, Tamanho: Jandirus.Core.Races.Tamanho.Grande, CorJanemba: { R: 40, G: 51, B: 62 }, CorJanemba2: { R: 0, G: 0, B: 0 } }
				&& lidos.TryGetValue("Taro", out var outro) && outro.Aparencia is
				{ Corpo: 1, Jovem480: false, Tamanho: Jandirus.Core.Races.Tamanho.Medio, CorJanemba: null },
				"(V430.2) a gravacao em v4 guarda as cores personalizadas, a idade e o tamanho sem alterar o retrato seguinte");
			Conferir(lidos.TryGetValue("Nilo", out var bebe) && bebe.Aparencia is { Bebe: true, CabeloDeVelho: true }
				&& lidos.TryGetValue("Taro", out var crescido) && crescido.Aparencia is { Bebe: false, CabeloDeVelho: false },
				"(V430.5) e as marcas de bebe e de cabelo branco, so em quem as tem");
			lidos.Clear();
			VistosDeGente.LerRetratos430(v3.CopyData(), lidos);
			Conferir(lidos.Count == 2 && lidos.TryGetValue("Nilo", out var terceiro) && terceiro.Aparencia is
				{ Corpo: 113, Jovem480: true, Tamanho: Jandirus.Core.Races.Tamanho.Medio, CorJanemba: { R: 40, G: 51, B: 62 } }
				&& lidos.TryGetValue("Taro", out var tres) && tres.Raca == "Human" && tres.Aparencia is { Corpo: 1, Jovem480: false },
				"(V430.4) o arquivo v3, gravado sem o tamanho, ainda abre com a idade dos dois retratos");
			lidos.Clear();
			VistosDeGente.LerRetratos430(v2.CopyData(), lidos);
			Conferir(lidos.Count == 2 && lidos.TryGetValue("Nilo", out var segundo) && segundo.Aparencia is
				{ Corpo: 113, Jovem480: false, CorJanemba: { R: 40, G: 51, B: 62 }, CorJanemba2: { R: 0, G: 0, B: 0 } }
				&& lidos.TryGetValue("Taro", out var ultimo) && ultimo.Raca == "Human"
				&& ultimo.Aparencia is { Corpo: 1, Jovem480: false, CorJanemba: null },
				"(V430.3) o arquivo v2, gravado sem a idade, ainda abre com as cores dos dois retratos");
		}
		catch (Exception e) { Conferir(false, "(V430.1) leitura dos retratos consecutivos", e.ToString()); }
	}
#endif

	// =====================================================================
	// O PALCO
	// =====================================================================
	private void MontarOPalco()
	{
		// MUNDO PROPRIO: sem ele a copia entraria no canvas do jogo e herdaria o que estiver la. Aqui a unica
		// coisa que mexe no pixel e o shader de cada camada.
		_tela = new SubViewport { Name = "PalcoDaCor", World2D = new World2D() };
		AddChild(_tela);
		// AS PROPRIEDADES DEPOIS DE ENTRAR NA ARVORE: fora de um `SubViewportContainer` o modo padrao
		// (`WhenVisible`) quer dizer NUNCA (a licao do `RoboDeForma`).
		_tela.Size = new Vector2I(Lado, Lado);
		// O FILTRO DO JOGO, e ele nao vem sozinho: uma `SubViewport` nasce em LINEAR, e a janela do jogo usa o do
		// projeto (`default_texture_filter=0`, nearest). As camadas do corpo vivo HERDAM o filtro do viewport e
		// as copias o cravam em nearest -- no palco linear o corpo saia interpolado e a copia nao, e a primeira
		// rodada desta bancada reprovou 80% dos pixels de um rastro que estava certo.
		_tela.CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest;
		_tela.TransparentBg = false;
		_tela.Disable3D = true;
		_tela.RenderTargetClearMode = SubViewport.ClearMode.Always;
		_tela.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;

		// O FUNDO E UM CINZA MEDIO OPACO: nem preto (o cabelo), nem branco (o realce), e sem alfa pra a
		// leitura da foto nao depender de como o viewport guarda transparencia.
		_palco = new Node2D { Name = "Palco" };
		_tela.AddChild(_palco);
		_palco.AddChild(new ColorRect
		{
			Name = "Fundo", Color = Cinza, Position = Centro - new Vector2(200, 200), Size = new Vector2(400, 400), ZIndex = -100,
		});
		_tela.AddChild(new Camera2D { Name = "Camera", Position = Centro, Zoom = new Vector2(Zoom, Zoom) });
	}

	private (Node2D Corpo, CharacterVisual Visual, RastroDeCorrida Rastro) NovoCorpo(Appearance ap, string raca, bool comRabo, Facing olhar)
	{
		var corpo = new Node2D { Name = "Corpo", Position = Centro };
		var vis = new CharacterVisual { Name = "Visual" };
		var rastro = new RastroDeCorrida { Name = "Rastro" };
		corpo.AddChild(vis);
		corpo.AddChild(rastro);
		_palco.AddChild(corpo);
		vis.Vestir(_cat, ap, raca, "Male");
		if (comRabo) vis.MostrarRabo(true);
		vis.SetMotion(olhar, false);
		return (corpo, vis, rastro);
	}

	private async Task Quadros(int n)
	{
		for (int i = 0; i < n; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
	}

	private async Task<Image> Foto()
	{
		await Quadros(3);
		Image img = _tela.GetTexture().GetImage();
		img.Convert(Image.Format.Rgba8);
		return img;
	}

	private void TirarAsCopias()
	{
		foreach (Node n in GetTree().GetNodesInGroup(RastroDeCorrida.GrupoDoRastro)) n.Free();
		foreach (Node n in _palco.GetChildren())
			if (n is Zanzoken) n.Free();
	}

	/// <summary>
	/// A MIRAGEM, PARADA NO NASCIMENTO. Ela e filha do palco, e o `_Process` dela a desfaz e a faz subir com o relogio de verdade; a foto
	/// vem tres quadros depois, e o que a regua lia dependia de quanto esses quadros levaram. Medido em 2026-12-02 na regua do Majin (a
	/// mais sensivel), com o jogo igual: de 0 px fora da folga (0,0/255 na cor media) a 4968 px (2,7/255), e 3,2/255 numa rodada do ciclo
	/// `am1` (a segunda do binario ea16, cuja troca nao mexe em miragem apagada), contra a folga de 2,5. Parada antes do primeiro
	/// `_Process`, o `desfeito` fica no zero do shader e ela nao sobe: e o corpo que ficou pra tras, na cor que a miragem lhe da.
	/// </summary>
	private void DeixarAMiragem(Node2D corpo)
	{
		Zanzoken.Deixar(_palco, corpo);
		foreach (Node n in _palco.GetChildren())
			if (n is Zanzoken) n.ProcessMode = ProcessModeEnum.Disabled;
	}

	// =====================================================================
	// A REGUA
	// =====================================================================
	private static int C8(float v) => Mathf.RoundToInt(Mathf.Clamp(v, 0f, 1f) * 255f);

	private static bool EhFundo(Color c)
		=> Math.Abs(C8(c.R) - C8(Cinza.R)) <= Folga && Math.Abs(C8(c.G) - C8(Cinza.G)) <= Folga && Math.Abs(C8(c.B) - C8(Cinza.B)) <= Folga;

	/// <summary>
	/// DUAS FOTOS, PIXEL A PIXEL. `Desenho` e quantos pixels nao sao fundo em pelo menos uma das duas (o que ha
	/// pra comparar); `Diferentes`, em quantos deles algum canal passa da folga; `Medio`, o desvio medio de
	/// canal (em niveis de 255) dentro do desenho.
	/// </summary>
	private static (int Desenho, int Diferentes, float Medio) Comparar(Image a, Image b)
	{
		int desenho = 0, diferentes = 0;
		double soma = 0;
		for (int y = 0; y < a.GetHeight(); y++)
			for (int x = 0; x < a.GetWidth(); x++)
			{
				Color pa = a.GetPixel(x, y), pb = b.GetPixel(x, y);
				if (EhFundo(pa) && EhFundo(pb)) continue;
				desenho++;
				int d = Math.Max(Math.Abs(C8(pa.R) - C8(pb.R)), Math.Max(Math.Abs(C8(pa.G) - C8(pb.G)), Math.Abs(C8(pa.B) - C8(pb.B))));
				soma += (Math.Abs(C8(pa.R) - C8(pb.R)) + Math.Abs(C8(pa.G) - C8(pb.G)) + Math.Abs(C8(pa.B) - C8(pb.B))) / 3.0;
				if (d > Folga) diferentes++;
			}
		return (desenho, diferentes, desenho == 0 ? 0f : (float)(soma / desenho));
	}

	private static string Ler((int Desenho, int Diferentes, float Medio) m)
		=> $"{m.Diferentes} de {m.Desenho} px fora da folga, desvio medio {m.Medio:0.0}/255";

	/// <summary>A cor media do que nao e fundo, em niveis de 255, e quantos pixels entraram nela.</summary>
	private static (Vector3 Cor, int Pixels) MediaDe(Image img)
	{
		double r = 0, g = 0, b = 0;
		int n = 0;
		for (int y = 0; y < img.GetHeight(); y++)
			for (int x = 0; x < img.GetWidth(); x++)
			{
				Color c = img.GetPixel(x, y);
				if (EhFundo(c)) continue;
				r += C8(c.R); g += C8(c.G); b += C8(c.B); n++;
			}
		return n == 0 ? (Vector3.Zero, 0) : (new Vector3((float)(r / n), (float)(g / n), (float)(b / n)), n);
	}

	private static string Media(Image img)
	{
		(Vector3 c, int n) = MediaDe(img);
		return n == 0 ? "(vazia)" : $"({c.X:0} {c.Y:0} {c.Z:0}) em {n} px";
	}

	/// <summary>A distancia entre as cores medias de duas fotos, em niveis de 255.</summary>
	private static float Distancia(Image a, Image b) => MediaDe(a).Cor.DistanceTo(MediaDe(b).Cor);

	/// <summary>
	/// A PROVA DE UM CORPO: o rastro e a miragem dele saem na cor que ele tem, e saem na cor da FOLHA quando o
	/// defeito de cada um volta.
	/// </summary>
	private async Task ORastroEAMiragem(string quem, Node2D corpo, CharacterVisual vis, RastroDeCorrida rastro, bool aCorMudaAFolha = true)
	{
		Image vivo = await Foto();
		int pixels = Comparar(vivo, await FotoSoDoFundo(vis)).Desenho;
		Conferir(pixels > 400, $"(montagem) {quem} esta desenhado no palco", $"{pixels} px de corpo");

		// ---- o rastro, pela `Largar` do jogo
		vis.Visible = false;
		rastro.LargarDeTeste(vis.GlobalPosition, Vector2.Zero, 1f, 600);
		Image copia = await Foto();
		(int Desenho, int Diferentes, float Medio) certo = Comparar(vivo, copia);
		Conferir(certo.Desenho > 400 && certo.Diferentes == 0,
			$"**O RASTRO DE {quem} SAI NA COR QUE ELE TEM**: a copia da corrida e o corpo, pixel a pixel", Ler(certo));
		TirarAsCopias();

		BorraoDirecional.SemACorDoCorpoDeTeste = true;
		rastro.LargarDeTeste(vis.GlobalPosition, Vector2.Zero, 1f, 600);
		Image crua = await Foto();
		BorraoDirecional.SemACorDoCorpoDeTeste = false;
		(int Desenho, int Diferentes, float Medio) errado = Comparar(vivo, crua);
		if (aCorMudaAFolha)
			Conferir(errado.Diferentes > 100,
				$"(defeito injetado: o borrao sem a cor do corpo) o rastro de {quem} sai na cor da FOLHA -- o relato do playtest, reproduzido", Ler(errado));
		TirarAsCopias();

		// ---- a miragem do Zanzoken, pela `Deixar` do jogo
		DeixarAMiragem(corpo);
		Image miragem = await Foto();
		(int Desenho, int Diferentes, float Medio) mCerta = Comparar(vivo, miragem);
		TirarAsCopias();

		Zanzoken.MiragemSemACorDoCorpoDeTeste = true;
		DeixarAMiragem(corpo);
		Image miragemCrua = await Foto();
		Zanzoken.MiragemSemACorDoCorpoDeTeste = false;
		(int Desenho, int Diferentes, float Medio) mErrada = Comparar(vivo, miragemCrua);
		TirarAsCopias();

		GD.Print($"[corrastro]  --     miragem de {quem}: com a cor {Ler(mCerta)} | sem a cor {Ler(mErrada)}");
		GD.Print($"[corrastro]  --     cores medias de {quem}: corpo {Media(vivo)} | rastro {Media(copia)} | rastro cru {Media(crua)} "
			   + $"| miragem {Media(miragem)} | miragem crua {Media(miragemCrua)}");
		// A MIRAGEM DO JOGO NAO E UMA COPIA PARADA: a silhueta ondula e se desfaz (o `Zanzoken.gdshader`), e desfeita ela
		// nao bate pixel a pixel com o corpo -- a primeira rodada mostrou ~18% dos pixels fora, com a cor
		// certa em todos. O que se cobra dela e a COR: a media da miragem tem que ser a do corpo, e a da
		// miragem crua (o defeito de antes) nao. (Desde 2026-12-02 a bancada a para no nascimento -- ver
		// `DeixarAMiragem` --; a regua e a folga destas tres sao as mesmas.)
		float certa = Distancia(miragem, vivo), errada = Distancia(miragemCrua, vivo);
		if (aCorMudaAFolha)
			Conferir(mCerta.Desenho > 400 && certa <= 2.5f && errada > 5f,
				$"**A MIRAGEM DE {quem} NASCE NA COR DELE** (o vulto do Zanzoken lia a folha do mesmo jeito): a cor media dela e a do corpo",
				$"a {certa:0.0}/255 da cor do corpo; a miragem crua (defeito injetado) fica a {errada:0.0}/255");

		vis.Visible = true;
	}

	private async Task<Image> FotoSoDoFundo(CharacterVisual vis)
	{
		vis.Visible = false;
		Image img = await Foto();
		vis.Visible = true;
		return img;
	}

	// =====================================================================
	// OS TRES CORPOS
	// =====================================================================
	private async Task OMajinAzul()
	{
		GD.Print("[corrastro] -- o Majin que mudou de cor, de roupa tingida --");
		string roupa = _cat.Roupas.Find(r => r.Contains("Blue suit", StringComparison.Ordinal)) ?? _cat.Roupas[0];
		var ap = new Appearance { CorPele = new Rgb(40, 110, 255) };
		ap.Roupa.Add(new PecaDeRoupa(roupa, new Rgb(230, 40, 40)));
		Conferir(_cat.CorposDe("Majin").CorLivre, "(montagem) o Majin e raca de cor livre: a cor dele e TINTA, nao arquivo");

		(Node2D corpo, CharacterVisual vis, RastroDeCorrida rastro) = NovoCorpo(ap, "Majin", comRabo: false, Facing.South);
		await ORastroEAMiragem("UM MAJIN AZUL", corpo, vis, rastro);

		// ============================ UMA MEDIDA, E NAO UMA COBRANCA: O ALFA DA COPIA ============================
		// O rastro larga cada copia com `Modulate.a` baixo (0,26 na corrida) e um `Tween` que o leva a zero. O
		// `Borrao.gdshader` escreve o `COLOR` sem le-lo, e neste motor quem faz isso joga o modulate fora (o
		// `Personagem.gdshader` documenta o mesmo tombo). Aqui a copia sai com alfa 0,3 sobre o cinza: se a cor
		// media dela for a do corpo, o alfa NAO chegou ao pixel. Fica dito no log e no relatorio -- nao e o
		// pedido deste item (a cor), e ligar o alfa mudaria a cara do rastro que o dono ja conhece.
		// =========================================================================================================
		{
			Image corpoInteiro = await Foto();
			vis.Visible = false;
			rastro.LargarDeTeste(vis.GlobalPosition, Vector2.Zero, 0.3f, 600);
			Image translucida = await Foto();
			vis.Visible = true;
			TirarAsCopias();
			float d = Distancia(translucida, corpoInteiro);
			GD.Print($"[corrastro]  --     o alfa da copia do rastro chega ao pixel? {(d < 3f ? "NAO" : "SIM")}: pedida com alfa 0,30, "
				   + $"ela sai a {d:0.0}/255 da cor do corpo opaco -- corpo {Media(corpoInteiro)}, copia {Media(translucida)}");
		}

		// "ACOMPANHAR MUDANCAS DE COR": a ficha muda (o guarda-roupa, o pacote de aparencia), e a proxima
		// copia ja sai na cor nova -- nao ha cor guardada em lugar nenhum pra ficar velha.
		ap.CorPele = new Rgb(60, 220, 90);
		vis.Vestir(_cat, ap, "Majin", "Male");
		Image verde = await Foto();
		vis.Visible = false;
		rastro.LargarDeTeste(vis.GlobalPosition, Vector2.Zero, 1f, 600);
		Image copiaVerde = await Foto();
		vis.Visible = true;
		TirarAsCopias();
		(int Desenho, int Diferentes, float Medio) m = Comparar(verde, copiaVerde);
		Conferir(m.Desenho > 400 && m.Diferentes == 0,
			"**MUDOU DE COR, O RASTRO MUDA JUNTO**: o Majin passa de azul a verde e a copia seguinte ja e verde", Ler(m));

		corpo.Free();
	}

	private async Task OMestico()
	{
		GD.Print("[corrastro] -- o mestico de cabelo roxo, com rabo --");
		var roxo = new Rgb(170, 60, 210);
		var ap = new Appearance { Cabelo = "Goku", CorCabelo = roxo };
		(Node2D corpo, CharacterVisual vis, RastroDeCorrida rastro) = NovoCorpo(ap, "Halfbreed", comRabo: true, Facing.East);

		// (2026-12-18, o pedido 449) O quadro do corpo fica preso, o mesmo em todas as cores. A comparacao continua contando TODOS os pixels
		// que mudaram.
		// (2026-12-23, o pedido 481) O corpo novo nao pisca, e os dois quadros da piscada viraram o mesmo desenho. O segundo quadro da cauda
		// agora e o do passo de lado, em que as pernas se abrem e a raiz dela desce um ponto.
		vis.QuadroDoCorpoPresoDeTeste = 3;
		Image comCor = await Foto();
		vis.QuadroDoCorpoPresoDeTeste = 1;
		vis.SetMotion(Facing.East, true);
		using Image andando = await Foto();
		int passo = Comparar(comCor, andando).Diferentes;
		vis.QuadroDoCorpoPresoDeTeste = 3;
		vis.SetMotion(Facing.East, false);
		CharacterVisual.RaboSemACorDoCabeloDeTeste = true;
		vis.Vestir(_cat, ap, "Halfbreed", "Male");
		Image cru = await Foto();
		vis.QuadroDoCorpoPresoDeTeste = 1;
		vis.SetMotion(Facing.East, true);
		using Image cruAndando = await Foto();
		vis.QuadroDoCorpoPresoDeTeste = 3;
		vis.SetMotion(Facing.East, false);
		(int cauda, int certa) = ContarSoma(cruAndando, andando, roxo);
		Conferir(passo > 500 && cauda > 30 && certa == cauda, "C449. O RABO NO PASSO tambem recebe metade do roxo",
			$"{certa} de {cauda} px; o passo muda {passo} px do parado (piso 500)");
		CharacterVisual.RaboSemACorDoCabeloDeTeste = false;
		vis.Vestir(_cat, ap, "Halfbreed", "Male");

		// O RABO E A UNICA COISA QUE MUDA ENTRE AS DUAS FOTOS (o cabelo tem a mesma tinta nas duas), entao os
		// pixels que diferem SAO o rabo -- e em cada um deles a foto com cor tem que ser a crua MAIS metade
		// da cor do cabelo, canal a canal: o `icon += rgb(HairR/2, HairG/2, HairB/2)` do original.
		(int rabo, int certos) = ContarSoma(cru, comCor, roxo);
		Conferir(rabo > 30 && certos == rabo,
			"**O RABO TEM METADE DA COR DO CABELO**, somada (`SaiyanObjects.dm:99`): em cada pixel do rabo, cru + metade do roxo",
			$"{certos} de {rabo} px do rabo batem a conta");
		Conferir(rabo > 30,
			"(defeito injetado: o rabo e o sprite cru) o rabo do mestico de cabelo roxo sai no marrom do arquivo -- o jogo de antes",
			$"{rabo} px mudam entre o rabo cru e o tingido");

		// TROCOU A COR DO CABELO (o guarda-roupa): o rabo que JA EXISTIA tem que acompanhar.
		var loiro = new Rgb(230, 200, 40);
		ap.CorCabelo = loiro;
		vis.Vestir(_cat, ap, "Halfbreed", "Male");
		Image deLoiro = await Foto();
		CharacterVisual.RaboSemACorDoCabeloDeTeste = true;
		vis.Vestir(_cat, ap, "Halfbreed", "Male");
		Image cruDeLoiro = await Foto();
		CharacterVisual.RaboSemACorDoCabeloDeTeste = false;
		vis.Vestir(_cat, ap, "Halfbreed", "Male");
		(int rabo2, int certos2) = ContarSoma(cruDeLoiro, deLoiro, loiro);
		Conferir(rabo2 > 30 && certos2 == rabo2,
			"**MUDOU A COR DO CABELO, O RABO MUDA JUNTO**: de roxo a loiro, o rabo que ja existia e repintado",
			$"{certos2} de {rabo2} px do rabo batem a conta com o loiro");

		vis.QuadroDoCorpoPresoDeTeste = null;
		await ORastroEAMiragem("UM MESTICO DE CABELO LOIRO E RABO", corpo, vis, rastro);
		corpo.Free();
	}

	/// <summary>
	/// Nos pixels em que as duas fotos diferem: quantos sao, e em quantos a foto tingida e a crua MAIS metade de
	/// <paramref name="cabelo"/>, canal a canal (com o teto de 255 da soma).
	/// </summary>
	private static (int Mudaram, int BatemAConta) ContarSoma(Image crua, Image tingida, Rgb cabelo)
	{
		int mudaram = 0, batem = 0;
		for (int y = 0; y < crua.GetHeight(); y++)
			for (int x = 0; x < crua.GetWidth(); x++)
			{
				Color a = crua.GetPixel(x, y), b = tingida.GetPixel(x, y);
				int dr = C8(b.R) - C8(a.R), dg = C8(b.G) - C8(a.G), db = C8(b.B) - C8(a.B);
				if (Math.Abs(dr) <= Folga && Math.Abs(dg) <= Folga && Math.Abs(db) <= Folga) continue;
				mudaram++;
				bool ok = Math.Abs(Math.Min(C8(a.R) + cabelo.R / 2, 255) - C8(b.R)) <= Folga
					   && Math.Abs(Math.Min(C8(a.G) + cabelo.G / 2, 255) - C8(b.G)) <= Folga
					   && Math.Abs(Math.Min(C8(a.B) + cabelo.B / 2, 255) - C8(b.B)) <= Folga;
				if (ok) batem++;
			}
		return (mudaram, batem);
	}

	private async Task ONamekuseijin()
	{
		GD.Print("[corrastro] -- o Namekuseijin claro (a cor mora no modulate) --");
		var ap = new Appearance { Tom = 0 };
		(_, float brilho) = _cat.TintaDoCorpo(ap, "Namekian");
		Conferir(Math.Abs(brilho - 1f) > 0.05f, "(montagem) o tom claro do Namekuseijin e um brilho diferente de 1", $"{brilho:0.00}");

		(Node2D corpo, CharacterVisual vis, RastroDeCorrida rastro) = NovoCorpo(ap, "Namekian", comRabo: false, Facing.South);
		await ORastroEAMiragem("UM NAMEKUSEIJIN CLARO", corpo, vis, rastro);
		corpo.Free();
	}

	// =====================================================================
	// O RUBRO DO KAIO-KEN (o pedido 279, 2026-12-01)
	// =====================================================================
	// A CONTA ESPERADA, ESCRITA A MAO: a cor do rubro (a luz do Kaio-ken), a forca da mistura, o ganho e o piso da luminancia.
	// Nada daqui e lido da producao -- quem le a constante dela e so a K10, que diz QUAL numero mudou.
	private const float RubroR = 1.0f, RubroG = 0.16f, RubroB = 0.10f, ForcaDoRubro = 0.7f, GanhoDoRubro = 1.7f, PisoDoRubro = 0.10f;
	private const float LuzR = 0.299f, LuzG = 0.587f, LuzB = 0.114f;

	/// <summary>O fundo da foto que separa o desenho do fundo: um verde-agua que nenhum pixel do cinza tem.</summary>
	private static readonly Color FundoDaMascara = new(0.05f, 0.95f, 0.30f);

	/// <summary>Um pixel do personagem com o Kaio-ken aceso, pela conta escrita a mao. `brilho` e o modulate do node (1 = nenhum).</summary>
	private static Color Rubro(Color p, float brilho = 1f)
	{
		float r = Mathf.Clamp(p.R / brilho, 0f, 1f), g = Mathf.Clamp(p.G / brilho, 0f, 1f), b = Mathf.Clamp(p.B / brilho, 0f, 1f);
		float k = (LuzR * r + LuzG * g + LuzB * b) * GanhoDoRubro + PisoDoRubro;
		float ar = Mathf.Clamp(RubroR * k, 0f, 1f), ag = Mathf.Clamp(RubroG * k, 0f, 1f), ab = Mathf.Clamp(RubroB * k, 0f, 1f);
		return new Color((r * (1f - ForcaDoRubro) + ar * ForcaDoRubro) * brilho, (g * (1f - ForcaDoRubro) + ag * ForcaDoRubro) * brilho,
						 (b * (1f - ForcaDoRubro) + ab * ForcaDoRubro) * brilho, p.A);
	}

	/// <summary>
	/// A FOTO QUE O CORPO DEVERIA TER ACESO: a conta em cada pixel do desenho (a mascara), e o fundo como esta. Com
	/// <paramref name="brilho"/> diferente de 1 a conta e feita ANTES do modulate (o pixel e dividido por ele, lavado e multiplicado de
	/// volta) -- e a ordem do `Personagem.gdshader`: rubro, depois `COLOR = c * cor_do_node`.
	/// </summary>
	private static Image Lavar(Image antes, bool[] mascara, float brilho = 1f)
	{
		var r = (Image)antes.Duplicate();
		int w = antes.GetWidth();
		for (int y = 0; y < antes.GetHeight(); y++)
			for (int x = 0; x < w; x++)
				if (mascara[y * w + x]) r.SetPixel(x, y, Rubro(antes.GetPixel(x, y), brilho));
		return r;
	}

	/// <summary>
	/// QUAIS PIXELS SAO DESENHO: os que NAO mudam quando o fundo troca de cor. Pelo `EhFundo` um pixel do corpo perto do cinza
	/// passaria por fundo e ficaria fora da conta; trocando o fundo, so o fundo muda. (As folhas da familia K sao opacas: medido
	/// em 2026-12-01 nos PNG do corpo, do cabelo, da roupa, do rabo e das luvas, nenhum pixel de alfa parcial.)
	/// </summary>
	private async Task<(bool[] Mascara, int Pixels)> Mascara(Image comCinza)
	{
		var fundo = _palco.GetNode<ColorRect>("Fundo");
		fundo.Color = FundoDaMascara;
		Image outra = await Foto();
		fundo.Color = Cinza;
		int w = comCinza.GetWidth(), n = 0;
		var m = new bool[w * comCinza.GetHeight()];
		for (int y = 0; y < comCinza.GetHeight(); y++)
			for (int x = 0; x < w; x++)
			{
				Color a = comCinza.GetPixel(x, y), b = outra.GetPixel(x, y);
				bool igual = Math.Abs(C8(a.R) - C8(b.R)) <= Folga && Math.Abs(C8(a.G) - C8(b.G)) <= Folga && Math.Abs(C8(a.B) - C8(b.B)) <= Folga;
				m[y * w + x] = igual;
				if (igual) n++;
			}
		return (m, n);
	}

	/// <summary>
	/// O UNIFORM `kaioken` de uma camada. O motor devolve um Variant VAZIO pro uniform que nunca foi escrito, e o shader o le como o
	/// padrao dele (tudo zero) -- entao vazio e zero, e nao o `AsColor()` cru (preto opaco).
	/// </summary>
	private static Color RubroLido(CanvasItem s)
	{
		if (s.Material is not ShaderMaterial m) return new Color(-1f, -1f, -1f, -1f);
		Variant v = m.GetShaderParameter("kaioken");
		return v.VariantType == Variant.Type.Nil ? new Color(0f, 0f, 0f, 0f) : v.AsColor();
	}

	private static bool Igual(Color c, float r, float g, float b, float a) =>
		Math.Abs(c.R - r) <= 0.001f && Math.Abs(c.G - g) <= 0.001f && Math.Abs(c.B - b) <= 0.001f && Math.Abs(c.A - a) <= 0.001f;

	private static bool EhORubro(Color c) => Igual(c, RubroR, RubroG, RubroB, ForcaDoRubro);
	private static bool EhZero(Color c) => Igual(c, 0f, 0f, 0f, 0f);
	private static string Cor4(Color c) => $"({c.R:0.000} {c.G:0.000} {c.B:0.000} {c.A:0.000})";

	/// <summary>As camadas do boneco: os `AnimatedSprite2D` filhos com a meta `ordem` (o `NovaCamada`).</summary>
	private static List<AnimatedSprite2D> Camadas(CharacterVisual vis)
	{
		var r = new List<AnimatedSprite2D>();
		foreach (Node n in vis.GetChildren())
			if (n is AnimatedSprite2D s && s.HasMeta("ordem")) r.Add(s);
		return r;
	}

	private static AnimatedSprite2D? CamadaDoCorpo(CharacterVisual vis) =>
		Camadas(vis).Find(s => s.GetMeta("ordem").AsInt32() == 0);

	/// <summary>Esconde as camadas visiveis que NAO estao em <paramref name="ficam"/>; devolve as escondidas, pra o `Mostrar`.</summary>
	private static List<AnimatedSprite2D> EsconderMenos(CharacterVisual vis, Predicate<AnimatedSprite2D> ficam)
	{
		var escondidas = new List<AnimatedSprite2D>();
		foreach (AnimatedSprite2D s in Camadas(vis))
			if (s.Visible && !ficam(s)) { s.Visible = false; escondidas.Add(s); }
		return escondidas;
	}

	private static void Mostrar(List<AnimatedSprite2D> escondidas)
	{
		foreach (AnimatedSprite2D s in escondidas)
			if (IsInstanceValid(s)) s.Visible = true;
	}

	/// <summary>
	/// O BONECO PARADO DE VERDADE. Este robo processa SEMPRE (a arvore pausada nao o para, nem aos filhos dele), e o `_Process` do boneco
	/// anda o ciclo do parado: os tres primeiros quadros dele sao a piscada (0,3 s), e as camadas de efeito tem relogio proprio. Medido em
	/// 2026-12-02, na calibracao `al1`: a mascara da K1 saiu com 6912 px num desenho de 6976 -- os 64 dos dois olhos, que mudaram entre a
	/// foto e a da mascara -- e a da K5 com 32 a menos (um olho, de lado), nas duas rodadas; a K6c (5072 px) e a K6d (2880 px) passaram numa
	/// rodada e cairam na outra, com a colada e a silhueta noutro quadro. Parado, so muda o que a regua muda: tudo o que a familia K usa
	/// escreve na hora da chamada, e as copias (o rastro, a miragem) nascem no palco e nao no boneco.
	/// </summary>
	private static void Parar(Node no) => no.ProcessMode = ProcessModeEnum.Disabled;

	private async Task ORubroDoKaioken()
	{
		GD.Print("[corrastro] -- o rubro do Kaio-ken (o pedido 279): a conta pixel a pixel, com `vis.Kaioken` chamado direto --");
		var gi = _cat.Roupas.Find(r => r.Contains("Blue suit", StringComparison.Ordinal)) ?? _cat.Roupas[0];

		// ---------------- O SAIYAJIN DE CABELO AZUL-CLARO (A COR DO BLUE), ROUPA EM MATIZ E RABO ----------------
		// O CABELO CLARO E SEM VERMELHO E O QUE MEDE O TETO DA CONTA (o `clamp` do alvo): no pixel dele a luminancia passa de 0,53, o
		// alvo vermelho estouraria 1 e, sem o teto, o pixel sairia mais vermelho do que a conta manda. A regua exige esses pixels.
		var apGoku = new Appearance { Cabelo = "Goku", CorCabelo = new Rgb(60, 220, 255) };
		apGoku.Roupa.Add(new PecaDeRoupa(gi, new Rgb(40, 200, 90)));
		(Node2D corpo, CharacterVisual vis, RastroDeCorrida rastro) = NovoCorpo(apGoku, "Saiyan", comRabo: true, Facing.South);
		Parar(corpo);
		(Image antes, Image durante) = await AConta("K1", "UM SAIYAJIN DE CABELO AZUL-CLARO, ROUPA EM MATIZ E RABO", vis, minimoNoTeto: 30);
		AConstante(vis);
		await ORastroEAMiragemVermelhos(corpo, vis, rastro, antes, durante);
		await OContornoPorCima(vis);
		await OLampejoPorCima(vis);
		await AFeridaPorCima(vis);
		corpo.Free();
		TirarAsCopias();

		// ---------------- O MAJIN AZUL: a pele em SOMA ----------------
		var apMajin = new Appearance { CorPele = new Rgb(40, 110, 255) };
		apMajin.Roupa.Add(new PecaDeRoupa(gi, new Rgb(230, 40, 40)));
		(corpo, vis, _) = NovoCorpo(apMajin, "Majin", comRabo: false, Facing.South);
		Parar(corpo);
		await AConta("K1b", "UM MAJIN AZUL (A PELE TINGIDA EM SOMA)", vis);
		vis.Kaioken(false);
		corpo.Free();

		// ---------------- O SAIYAJIN DE CABELO PRETO E GI LARANJA: o da foto que o dono mandou ----------------
		var apPreto = new Appearance { Cabelo = "Goku" };
		apPreto.Roupa.Add(new PecaDeRoupa(gi, new Rgb(230, 120, 30)));
		(corpo, vis, _) = NovoCorpo(apPreto, "Saiyan", comRabo: false, Facing.South);
		Parar(corpo);
		await AConta("K1c", "UM SAIYAJIN DE CABELO PRETO E GI LARANJA (O DA FOTO DO DONO)", vis);
		vis.Kaioken(false);
		corpo.Free();

		// ---------------- A CAMADA QUE NASCE ACESA, E O QUE NAO E O PERSONAGEM ----------------
		// DE LADO, como o mestico: e de lado que o rabo aparece inteiro.
		(corpo, vis, _) = NovoCorpo(apGoku, "Saiyan", comRabo: false, Facing.East);
		Parar(corpo);
		await ACamadaQueNasceAcesa(vis, apGoku);
		await OQueNaoEOPersonagem(vis, apGoku);
		corpo.Free();

		// ---------------- O NAMEKUSEIJIN ESCURO: a ordem do modulate ----------------
		await OModulateDepois();
	}

	/// <summary>
	/// (K1) A CONTA NO CORPO INTEIRO: apagado, aceso, e o aceso tem de ser a foto apagada lavada pela conta. Deixa o Kaio-ken ACESO.
	/// Com <paramref name="minimoNoTeto"/>, o corpo tem de ter ao menos esse tanto de pixels em que o TETO do alvo faz diferenca (ver
	/// <see cref="NoTeto"/>): sem eles a regua nao distingue a conta com teto da conta sem.
	/// </summary>
	private async Task<(Image Antes, Image Durante)> AConta(string id, string quem, CharacterVisual vis, int minimoNoTeto = 0)
	{
		Image antes = await Foto();
		(bool[] mascara, int n) = await Mascara(antes);
		vis.Kaioken(true);
		Image durante = await Foto();
		(int Desenho, int Diferentes, float Medio) m = Comparar(Lavar(antes, mascara), durante);
		(int Desenho, int Diferentes, float Medio) mudou = Comparar(antes, durante);
		int noTeto = NoTeto(antes, mascara);
		Conferir(n > 400 && m.Desenho > 400 && m.Diferentes == 0 && mudou.Diferentes > n / 2 && noTeto >= minimoNoTeto,
			$"({id}) A CONTA DO RUBRO NO CORPO INTEIRO de {quem}: a foto acesa e a apagada lavada pela conta (depois da tinta), pixel a pixel",
			$"conta: {Ler(m)}; {n} px de desenho; o corpo mudou em {mudou.Diferentes} px (tem de passar de {n / 2}); "
			+ $"{noTeto} px em que o teto do alvo pesa (pedidos {minimoNoTeto}); cor media apagado {Media(antes)} -> aceso {Media(durante)}");
		return (antes, durante);
	}

	/// <summary>
	/// Em quantos pixels do desenho o TETO do alvo vermelho faz diferenca na foto: o vermelho da conta com o alvo preso em 1 e o da
	/// conta sem prender (o resultado, esse sim, preso no 255 da foto) ficam a mais que a folga um do outro.
	/// </summary>
	private static int NoTeto(Image antes, bool[] mascara)
	{
		int w = antes.GetWidth(), n = 0;
		for (int y = 0; y < antes.GetHeight(); y++)
			for (int x = 0; x < w; x++)
			{
				if (!mascara[y * w + x]) continue;
				Color p = antes.GetPixel(x, y);
				float k = (LuzR * p.R + LuzG * p.G + LuzB * p.B) * GanhoDoRubro + PisoDoRubro;
				float semTeto = p.R * (1f - ForcaDoRubro) + RubroR * k * ForcaDoRubro;
				if (Math.Abs(C8(semTeto) - C8(Rubro(p).R)) > Folga) n++;
			}
		return n;
	}

	/// <summary>(K10) A CONSTANTE DA PRODUCAO, e o uniform que o `Kaioken(true)` escreveu em cada camada do personagem.</summary>
	private void AConstante(CharacterVisual vis)
	{
		Color k = CharacterVisual.RubroDoKaioken;
		int camadas = 0, certas = 0, marcadas = 0;
		var erradas = new List<string>();
		foreach (AnimatedSprite2D s in Camadas(vis))
		{
			if (s.HasMeta("sem_rubro")) { marcadas++; continue; }
			camadas++;
			Color lido = RubroLido(s);
			if (EhORubro(lido)) certas++;
			else erradas.Add($"ordem {s.GetMeta("ordem").AsInt32()}: {Cor4(lido)}");
		}
		Conferir(EhORubro(k) && camadas >= 4 && certas == camadas && marcadas == 0,
			"(K10) A CONSTANTE DO RUBRO: `CharacterVisual.RubroDoKaioken` e (1,0 0,16 0,10 0,7), e o uniform de cada camada e ela",
			$"a da producao {Cor4(k)}; {certas} de {camadas} camadas do personagem com o rubro escrito a mao, {marcadas} marcadas sem rubro"
			+ (erradas.Count == 0 ? "" : $"; erradas: {string.Join(", ", erradas)}"));
	}

	/// <summary>
	/// (K2, K3, K3b, K4) COM O KAIO-KEN ACESO: o rastro e o corpo aceso, pixel a pixel, e a miragem (parada no nascimento) tambem. Apaga:
	/// o corpo volta a foto de antes, e a copia seguinte do rastro volta a ser a do corpo apagado. Entra ACESO e sai APAGADO.
	/// </summary>
	private async Task ORastroEAMiragemVermelhos(Node2D corpo, CharacterVisual vis, RastroDeCorrida rastro, Image antes, Image durante)
	{
		vis.Visible = false;
		rastro.LargarDeTeste(vis.GlobalPosition, Vector2.Zero, 1f, 600);
		Image copia = await Foto();
		TirarAsCopias();
		(int Desenho, int Diferentes, float Medio) r = Comparar(durante, copia);
		Conferir(r.Desenho > 400 && r.Diferentes == 0,
			"(K3) O RASTRO DE QUEM CORRE COM O KAIO-KEN SAI VERMELHO: a copia da corrida e o corpo aceso, pixel a pixel",
			$"{Ler(r)}; cor media corpo aceso {Media(durante)}, copia {Media(copia)}");

		DeixarAMiragem(corpo);
		Image miragem = await Foto();
		TirarAsCopias();
		(int Desenho, int Diferentes, float Medio) mz = Comparar(durante, miragem);
		float errada = Distancia(miragem, antes), separa = Distancia(durante, antes);
		// PARADA NO NASCIMENTO, A MIRAGEM E O CORPO: cobra-se o PIXEL, como no rastro. Pela cor media a conta sem o teto passava
		// (medido no ciclo `am1`, 2026-12-02: com o `clamp` tirado do `Zanzoken.gdshader` a regua de entao saiu verde; o mesmo `clamp`
		// tirado do `Borrao.gdshader` mexe em 592 px do rastro deste corpo). O piso de 30/255 da distancia ao corpo APAGADO foi
		// escolhido pela conta (o rubro leva uma pele de (240 200 170) a (250 102 78)), e nao medido: o numero sai no detalhe.
		Conferir(mz.Desenho > 400 && mz.Diferentes == 0 && errada > 30f,
			"(K4) A MIRAGEM DE QUEM SOME COM O KAIO-KEN SAI VERMELHA: parada no nascimento, e o corpo aceso, pixel a pixel, e nao o apagado",
			$"{Ler(mz)}; a {errada:0.0}/255 do apagado (piso 30); o aceso fica a {separa:0.0}/255 do apagado; miragem {Media(miragem)}");
		vis.Visible = true;

		vis.Kaioken(false);
		Image depois = await Foto();
		(int Desenho, int Diferentes, float Medio) v = Comparar(antes, depois);
		Conferir(v.Desenho > 400 && v.Diferentes == 0,
			"(K2) APAGOU, VOLTOU: com o Kaio-ken apagado o corpo e a foto de antes (o uniform em zero desenha como o nunca escrito)",
			Ler(v));

		vis.Visible = false;
		rastro.LargarDeTeste(vis.GlobalPosition, Vector2.Zero, 1f, 600);
		Image copiaApagada = await Foto();
		vis.Visible = true;
		TirarAsCopias();
		(int Desenho, int Diferentes, float Medio) ra = Comparar(antes, copiaApagada);
		Conferir(ra.Desenho > 400 && ra.Diferentes == 0,
			"(K3b) APAGADO, O RASTRO VOLTA: a copia seguinte da corrida e o corpo apagado, pixel a pixel (o rubro nao fica grudado)",
			$"{Ler(ra)}; copia {Media(copiaApagada)}");
	}

	/// <summary>
	/// (K7) O CONTORNO DA FORMA FICA NA COR DELE, POR CIMA. Pelo `AuraDaForma` com um azul puro (0, 0, 1) e forca 1: com o boneco
	/// parado o pulso nao anda, e a escrita da troca de cor e a da fase zero (o topo) -- conferida no material do corpo. Os pixels de
	/// borda saem exatamente azuis; aceso, ESSES MESMOS continuam azuis (o rubro vem antes do contorno) e o resto segue a conta.
	/// </summary>
	private async Task OContornoPorCima(CharacterVisual vis)
	{
		vis.AuraDaForma(new Color(0f, 0f, 1f), 1f, null);
		AnimatedSprite2D? corpo = CamadaDoCorpo(vis);
		float aura = corpo?.Material is ShaderMaterial mc ? mc.GetShaderParameter("aura").AsSingle() : -1f;
		Color auraCor = corpo?.Material is ShaderMaterial mc2 ? mc2.GetShaderParameter("aura_cor").AsColor() : new Color(-1f, -1f, -1f);

		Image apagado = await Foto();
		(bool[] mascara, int n) = await Mascara(apagado);
		vis.Kaioken(true);
		Image aceso = await Foto();
		vis.Kaioken(false);
		vis.AuraDaForma(Colors.White, 0f, null);

		int w = apagado.GetWidth(), azuis = 0, ficaram = 0;
		var esperado = (Image)apagado.Duplicate();
		for (int y = 0; y < apagado.GetHeight(); y++)
			for (int x = 0; x < w; x++)
			{
				if (!mascara[y * w + x]) continue;
				Color p = apagado.GetPixel(x, y);
				if (EhAzul(p))
				{
					azuis++;
					if (EhAzul(aceso.GetPixel(x, y))) ficaram++;
				}
				else esperado.SetPixel(x, y, Rubro(p));
			}
		(int Desenho, int Diferentes, float Medio) m = Comparar(esperado, aceso);
		Conferir(Math.Abs(aura - 1f) <= 0.001f && Igual(auraCor, 0f, 0f, 1f, 1f) && azuis > 40 && ficaram == azuis && m.Diferentes == 0 && n > 400,
			"(K7) O CONTORNO DA FORMA FICA AZUL POR CIMA DO RUBRO: os pixels de borda continuam azuis e o miolo segue a conta",
			$"material do corpo: aura {aura:0.000}, aura_cor {Cor4(auraCor)}; {ficaram} de {azuis} px azuis continuam azuis; "
			+ $"a foto inteira contra a esperada: {Ler(m)}");
	}

	private static bool EhAzul(Color c) => C8(c.R) <= Folga && C8(c.G) <= Folga && C8(c.B) >= 255 - Folga;
	private static bool EhVerde(Color c) => C8(c.R) <= Folga && C8(c.G) >= 255 - Folga && C8(c.B) <= Folga;

	/// <summary>
	/// (K8) O LAMPEJO FICA NA COR DELE. O lampejo do golpe vive no `_Process` do boneco (`AplicarImpacto`), que o boneco parado nao
	/// roda: `flash = 1` e `flash_cor` = verde puro sao escritos DIRETO no material de cada camada. O corpo inteiro e verde, apagado e
	/// aceso.
	/// </summary>
	private async Task OLampejoPorCima(CharacterVisual vis)
	{
		List<AnimatedSprite2D> camadas = Camadas(vis);
		foreach (AnimatedSprite2D s in camadas)
			if (s.Material is ShaderMaterial m)
			{
				m.SetShaderParameter("flash", 1f);
				m.SetShaderParameter("flash_cor", new Color(0f, 1f, 0f, 1f));
			}
		Image apagado = await Foto();
		(bool[] mascara, int n) = await Mascara(apagado);
		vis.Kaioken(true);
		Image aceso = await Foto();
		bool aceso2 = CamadaDoCorpo(vis) is { } c && EhORubro(RubroLido(c));
		vis.Kaioken(false);
		foreach (AnimatedSprite2D s in camadas)
			if (s.Material is ShaderMaterial m) m.SetShaderParameter("flash", 0f);

		int w = aceso.GetWidth(), verdes = 0;
		for (int y = 0; y < aceso.GetHeight(); y++)
			for (int x = 0; x < w; x++)
				if (mascara[y * w + x] && EhVerde(aceso.GetPixel(x, y))) verdes++;
		(int Desenho, int Diferentes, float Medio) d = Comparar(apagado, aceso);
		Conferir(aceso2 && n > 400 && verdes == n && d.Diferentes == 0,
			"(K8) O LAMPEJO DO GOLPE FICA VERDE POR CIMA DO RUBRO: o corpo inteiro e o verde do lampejo, apagado e aceso",
			$"{verdes} de {n} px do desenho verdes com ele aceso; apagado contra aceso: {Ler(d)}; o corpo estava aceso: {aceso2}");
	}

	/// <summary>Algum canal das duas cores passa da folga (em niveis de 255).</summary>
	private static bool Longe(Color a, Color b) =>
		Math.Abs(C8(a.R) - C8(b.R)) > Folga || Math.Abs(C8(a.G) - C8(b.G)) > Folga || Math.Abs(C8(a.B) - C8(b.B)) > Folga;

	/// <summary>
	/// (K11) A FERIDA ENTRA POR CIMA DO RUBRO: a ordem do `Personagem.gdshader` e tinta, RUBRO, contorno, FERIDAS, lampejo. A ferida vem do
	/// servidor pelo `World` e o palco nao tem servidor: ela e escrita DIRETO no material da camada do corpo, com os nomes e os tipos do
	/// `CharacterVisual.AplicarFerida` (`ferida_modo` 1 = pele, `f_hema` cinco 1, `f_sang` cinco 0, `ferida_semente` fixa). A caixa do
	/// quadro (`quadro_min`/`quadro_max`, que as faixas da ferida usam) ja esta no material: o `AtualizarCaixa` a escreve na troca de pose.
	/// Fotos: C apagado sem ferida, A apagado com ferida, B aceso com ferida. F = os pixels do desenho em que A difere de C. Em F, com o
	/// rubro DEPOIS das feridas, B seria Rubro(A) em todos; com ele antes, o hematoma (cor propria, misturada a 0,88) fica por cima e
	/// B se afasta de Rubro(A) na maior parte de F. Fora de F o corpo segue a conta (B e Rubro(C)). Entra e sai apagado, sem ferida.
	///
	/// (2026-12-23, o pedido 481) FORA DA FERIDA E ONDE ELA NAO PINTA NADA. A borda da mancha e mole: num ponto escuro (o olho e a linha da
	/// base nova) ela muda ate 3 niveis do corpo apagado, que a folga esconde, e mais do que isso do corpo aceso, que e mais claro. Esses
	/// pontos caiam no resto e a conta reprovava com o shader na ordem certa. Uma quarta foto pinta a MESMA ferida de verde: o ponto que muda
	/// nela e nao esta em F e a BEIRA, contada a parte e com teto. O mapa dos membros vai junto, como o jogo faz na folha nova
	/// (`CharacterVisual.PorMembros481`).
	/// </summary>
	private async Task AFeridaPorCima(CharacterVisual vis)
	{
		if (CamadaDoCorpo(vis) is not { Material: ShaderMaterial m })
		{
			Conferir(false, "(K11) A FERIDA POR CIMA DO RUBRO -- SEM MEDIDA", "o boneco nao tem a camada do corpo (ordem 0) com material de shader");
			return;
		}
		Vector2 caixaMin = m.GetShaderParameter("quadro_min").AsVector2(), caixaMax = m.GetShaderParameter("quadro_max").AsVector2();

		Image semFerida = await Foto();
		(bool[] mascara, int n) = await Mascara(semFerida);
		m.SetShaderParameter("ferida_modo", 1);
		m.SetShaderParameter("f_hema", new float[] { 1f, 1f, 1f, 1f, 1f });
		m.SetShaderParameter("f_sang", new float[] { 0f, 0f, 0f, 0f, 0f });
		m.SetShaderParameter("ferida_semente", 3.7f);
		bool membros = CamadaDoCorpo(vis)?.SpriteFrames.HasMeta("g480") == true;
		m.SetShaderParameter("membros_tem", membros);
		if (membros) m.SetShaderParameter("membros", Geracoes480.Membros(vis.Jovem480).Textura);
		Image comFerida = await Foto();
		Variant roxo = m.GetShaderParameter("cor_hematoma"), roxo2 = m.GetShaderParameter("cor_hematoma2");
		m.SetShaderParameter("cor_hematoma", new Color(0f, 1f, 0f));
		m.SetShaderParameter("cor_hematoma2", new Color(0f, 1f, 0f));
		Image mancha = await Foto();
		m.SetShaderParameter("cor_hematoma", roxo);
		m.SetShaderParameter("cor_hematoma2", roxo2);
		vis.Kaioken(true);
		Image acesoFerido = await Foto();
		vis.Kaioken(false);
		m.SetShaderParameter("ferida_modo", 0);
		m.SetShaderParameter("f_hema", new float[] { 0f, 0f, 0f, 0f, 0f });
		m.SetShaderParameter("f_sang", new float[] { 0f, 0f, 0f, 0f, 0f });
		m.SetShaderParameter("ferida_semente", 0f);
		m.SetShaderParameter("membros_tem", false);

		int w = semFerida.GetWidth(), ferida = 0, longeDoLavado = 0, beira = 0, resto = 0, restoFora = 0;
		for (int y = 0; y < semFerida.GetHeight(); y++)
			for (int x = 0; x < w; x++)
			{
				if (!mascara[y * w + x]) continue;
				Color c = semFerida.GetPixel(x, y), a = comFerida.GetPixel(x, y), b = acesoFerido.GetPixel(x, y);
				if (Longe(a, c))
				{
					ferida++;
					if (Longe(b, Rubro(a))) longeDoLavado++;
				}
				else if (mancha.GetPixel(x, y) != c) beira++;
				else
				{
					resto++;
					if (Longe(b, Rubro(c))) restoFora++;
				}
			}
		Conferir(n > 400 && ferida > 60 && longeDoLavado * 2 > ferida && beira * 2 < ferida && resto > 400 && restoFora == 0,
			"(K11) A FERIDA FICA POR CIMA DO RUBRO: o hematoma aceso nao e o hematoma lavado, e o resto do corpo segue a conta",
			$"caixa do quadro {caixaMin} a {caixaMax}; {n} px de desenho; a ferida acende em {ferida} px (piso 60); neles a foto acesa "
			+ $"fica longe de Rubro(ferido apagado) em {longeDoLavado} (tem de passar de {ferida / 2}); na beira mole, {beira} px (teto "
			+ $"{ferida / 2}); fora da ferida, {restoFora} de {resto} px longe de Rubro(apagado sem ferida)");
	}

	/// <summary>
	/// (K5, K5b) A CAMADA QUE NASCE COM O KAIO-KEN ACESO JA NASCE VERMELHA: o rabo que aparece e as luvas de dreno vestidas no meio
	/// dele. A referencia e o MESMO corpo com a camada nova, apagado (o `Kaioken(false)` passa por todas): a foto acesa tem de ser ela
	/// lavada. Entra sem rabo e apagado; sai com rabo, sem luvas e apagado.
	/// </summary>
	private async Task ACamadaQueNasceAcesa(CharacterVisual vis, Appearance ap)
	{
		Image semRabo = await Foto();
		vis.Kaioken(true);
		vis.MostrarRabo(true);
		Image aceso = await Foto();
		vis.Kaioken(false);
		Image comRabo = await Foto();
		(bool[] mascara, int n) = await Mascara(comRabo);
		int rabo = Comparar(semRabo, comRabo).Diferentes;
		(int Desenho, int Diferentes, float Medio) m = Comparar(Lavar(comRabo, mascara), aceso);
		Conferir(rabo > 30 && n > 400 && m.Diferentes == 0,
			"(K5) O RABO QUE NASCE COM O KAIO-KEN ACESO JA NASCE VERMELHO: o corpo com o rabo novo e o apagado lavado",
			$"o rabo ocupa {rabo} px; conta: {Ler(m)}");

		Image semLuvas = await Foto();
		vis.Kaioken(true);
		ap.LuvasDeDreno = true;
		vis.Vestir(_cat, ap, "Saiyan", "Male");
		Image acesoLuvas = await Foto();
		vis.Kaioken(false);
		Image comLuvas = await Foto();
		(bool[] mascaraL, int nl) = await Mascara(comLuvas);
		int luvas = Comparar(semLuvas, comLuvas).Diferentes;
		(int Desenho, int Diferentes, float Medio) ml = Comparar(Lavar(comLuvas, mascaraL), acesoLuvas);
		Conferir(luvas > 30 && nl > 400 && ml.Diferentes == 0,
			"(K5b) AS LUVAS VESTIDAS COM O KAIO-KEN ACESO JA NASCEM VERMELHAS: o corpo com as luvas novas e o apagado lavado",
			$"as luvas ocupam {luvas} px; conta: {Ler(ml)}");
		ap.LuvasDeDreno = false;
		vis.Vestir(_cat, ap, "Saiyan", "Male");
	}

	/// <summary>
	/// (K6a-d) O QUE NAO E O PERSONAGEM NAO AVERMELHA: a aureola, o barco, uma colada da forma e a silhueta de cena.
	/// </summary>
	private async Task OQueNaoEOPersonagem(CharacterVisual vis, Appearance ap)
	{
		await NaoAvermelha("K6a", "A AUREOLA DO MORTO", vis, () => vis.MostrarAureola(true), () => vis.MostrarAureola(false));
		await NaoAvermelha("K6b", "O BARCO DE QUEM VELEJA", vis,
			() => { ap.NoBarco = true; vis.Vestir(_cat, ap, "Saiyan", "Male"); },
			() => { ap.NoBarco = false; vis.Vestir(_cat, ap, "Saiyan", "Male"); });

		Jandirus.Core.Forms.FormaDef? comColada = null;
		foreach (string id in new[] { "legendary", "ssg", "blue", "rose" })
			if (Jandirus.Core.Forms.Catalogo.Def(id) is { } d && Jandirus.Core.Forms.Catalogo.Coladas(d).Length > 0) { comColada = d; break; }
		if (comColada == null)
			Conferir(false, "(K6c) A COLADA DA FORMA NAO AVERMELHA -- SEM MEDIDA", "nenhuma de legendary/ssg/blue/rose tem colada no catalogo");
		else
			await NaoAvermelha("K6c", $"A COLADA DA FORMA `{comColada.Id}`", vis,
				() => vis.ColadasDaForma(comColada), () => vis.ColadasDaForma(null));

		string? silhueta = SilhuetasDeCena.CaminhoDa(Jandirus.Core.Forms.FolhaDeSilhueta.BioSemiPerfeito);
		if (silhueta == null)
			Conferir(false, "(K6d) A SILHUETA DE CENA NAO AVERMELHA -- SEM MEDIDA", "o `SilhuetasDeCena.CaminhoDa(BioSemiPerfeito)` devolveu nulo");
		else
			await NaoAvermelha("K6d", "A SILHUETA DE CENA (bioto2)", vis, () => vis.SilhuetaDeCena(silhueta), () => vis.SilhuetaDeCena(null));
	}

	/// <summary>
	/// UMA CAMADA QUE NAO E O PERSONAGEM, NAS DUAS ORDENS: (1) ela ja existia quando o Kaio-ken acendeu; (2) ela nasceu com ele aceso.
	/// A medida e a camada SOZINHA na foto (as outras escondidas pelo `Visible`): algumas destas folhas tem alfa parcial (a silhueta
	/// `bioto2`, medido em 2026-12-01: 1807 pixels), e por cima do corpo vermelho o pixel delas mudaria mesmo sem avermelhar. Sozinha
	/// sobre o cinza, a foto acesa tem de ser a apagada. E o uniform dela tem de estar em zero, com a meta `sem_rubro` -- e, pra a regua
	/// nao passar com o Kaio-ken apagado, o corpo (escondido) tem de estar com o rubro no uniform nas duas ordens.
	/// </summary>
	private async Task NaoAvermelha(string id, string oque, CharacterVisual vis, Action acender, Action apagar)
	{
		var velhas = new HashSet<ulong>();
		foreach (AnimatedSprite2D s in Camadas(vis)) velhas.Add(s.GetInstanceId());
		Predicate<AnimatedSprite2D> nova = s => !velhas.Contains(s.GetInstanceId());

		// (1) JA EXISTIA QUANDO ACENDEU
		acender();
		List<AnimatedSprite2D> novas1 = Camadas(vis).FindAll(nova);
		List<AnimatedSprite2D> escondidas = EsconderMenos(vis, nova);
		Image apagado = await Foto();
		vis.Kaioken(true);
		Image aceso1 = await Foto();
		bool corpo1 = CamadaDoCorpo(vis) is { } c1 && EhORubro(RubroLido(c1));
		string lido1 = LerAsNovas(novas1, out bool limpas1);
		Mostrar(escondidas);
		apagar();

		// (2) NASCEU COM ELE ACESO
		acender();
		List<AnimatedSprite2D> novas2 = Camadas(vis).FindAll(nova);
		escondidas = EsconderMenos(vis, nova);
		Image aceso2 = await Foto();
		bool corpo2 = CamadaDoCorpo(vis) is { } c2 && EhORubro(RubroLido(c2));
		string lido2 = LerAsNovas(novas2, out bool limpas2);
		Mostrar(escondidas);
		apagar();
		vis.Kaioken(false);

		int desenho = MediaDe(apagado).Pixels;
		(int Desenho, int Diferentes, float Medio) m1 = Comparar(apagado, aceso1), m2 = Comparar(apagado, aceso2);
		Conferir(novas1.Count > 0 && novas2.Count > 0 && desenho >= 40 && m1.Diferentes == 0 && m2.Diferentes == 0
				 && limpas1 && limpas2 && corpo1 && corpo2,
			$"({id}) {oque} NAO AVERMELHA, nas duas ordens (ja existia quando acendeu / nasceu com ele aceso)",
			$"{desenho} px dela sozinha; ja existia: {m1.Diferentes} px fora, uniform {lido1}; nasceu acesa: {m2.Diferentes} px fora, "
			+ $"uniform {lido2}; o corpo com o rubro nas duas: {corpo1}/{corpo2}");
	}

	/// <summary>O uniform e a marca de cada camada nova; `limpas` = todas em zero e marcadas `sem_rubro`.</summary>
	private static string LerAsNovas(List<AnimatedSprite2D> novas, out bool limpas)
	{
		limpas = novas.Count > 0;
		var partes = new List<string>();
		foreach (AnimatedSprite2D s in novas)
		{
			Color lido = RubroLido(s);
			bool marca = s.HasMeta("sem_rubro");
			if (!EhZero(lido) || !marca) limpas = false;
			partes.Add($"ordem {s.GetMeta("ordem").AsInt32()} {Cor4(lido)}{(marca ? " sem_rubro" : " SEM A MARCA")}");
		}
		return partes.Count == 0 ? "(nenhuma camada nova)" : string.Join(", ", partes);
	}

	/// <summary>
	/// (K9) O MODULATE DO NODE MULTIPLICA DEPOIS DO RUBRO: um Namekuseijin de tom ESCURO (o `Brilho` 0,82 no `SelfModulate` do
	/// corpo), so com a camada do corpo na foto. O esperado e `Lavar(antes / brilho) * brilho`; a regua so prova a ordem se essa conta
	/// e a outra (`Lavar(antes)`) discordam em mais de 100 px.
	/// (K9b, K9c) E AS COPIAS DELE ACESO: o rastro (`Borrao.gdshader`, `px.rgb = avermelhar(tingir(px)) * brilho;`) e a miragem
	/// (`Zanzoken.gdshader`, `c.rgb *= brilho;` depois do rubro) levam o `brilho` como uniform e repetem a ordem. Com o boneco escondido,
	/// a copia do rastro (rumo zero) e a miragem (parada no nascimento) sao o corpo aceso, pixel a pixel -- e so provam a ordem com as
	/// duas contas discordando em mais de 100 px, como na K9.
	/// </summary>
	private async Task OModulateDepois()
	{
		var ap = new Appearance { Tom = 2 };
		(_, float brilho) = _cat.TintaDoCorpo(ap, "Namekian");
		(Node2D corpo, CharacterVisual vis, RastroDeCorrida rastro) = NovoCorpo(ap, "Namekian", comRabo: false, Facing.South);
		Parar(corpo);
		AnimatedSprite2D? camadaDoCorpo = CamadaDoCorpo(vis);
		Color modulate = camadaDoCorpo == null ? Colors.Black : camadaDoCorpo.Modulate * camadaDoCorpo.SelfModulate;
		List<AnimatedSprite2D> escondidas = EsconderMenos(vis, s => s.GetMeta("ordem").AsInt32() == 0);

		Image antes = await Foto();
		(bool[] mascara, int n) = await Mascara(antes);
		vis.Kaioken(true);
		Image durante = await Foto();

		// AS COPIAS, com o Kaio-ken aceso e so a camada do corpo a vista (a `Fotografar` pula as camadas escondidas)
		vis.Visible = false;
		rastro.LargarDeTeste(vis.GlobalPosition, Vector2.Zero, 1f, 600);
		Image copia = await Foto();
		TirarAsCopias();
		DeixarAMiragem(corpo);
		Image miragem = await Foto();
		TirarAsCopias();
		vis.Visible = true;

		vis.Kaioken(false);
		Mostrar(escondidas);
		corpo.Free();

		Image certa = Lavar(antes, mascara, brilho), aOutra = Lavar(antes, mascara);
		int distinguem = Comparar(certa, aOutra).Diferentes;
		(int Desenho, int Diferentes, float Medio) m = Comparar(certa, durante);
		Conferir(brilho < 0.95f && Math.Abs(modulate.R - brilho) <= 0.001f && n > 400 && distinguem > 100 && m.Diferentes == 0,
			"(K9) O MODULATE MULTIPLICA DEPOIS DO RUBRO: o Namekuseijin escuro aceso e Lavar(antes / brilho) * brilho",
			$"brilho {brilho:0.00} (o node do corpo: {modulate.R:0.000}); so a camada do corpo, {n} px; as duas contas discordam em "
			+ $"{distinguem} px (piso 100); a certa contra a foto: {Ler(m)}; a outra contra a foto: {Ler(Comparar(aOutra, durante))}");

		(int Desenho, int Diferentes, float Medio) r = Comparar(durante, copia);
		Conferir(r.Desenho > 400 && r.Diferentes == 0,
			"(K9b) O RASTRO DO NAMEKUSEIJIN ESCURO ACESO E O CORPO: no borrao o brilho tambem multiplica depois do rubro",
			$"{Ler(r)}; cor media corpo aceso {Media(durante)}, copia {Media(copia)}");

		(int Desenho, int Diferentes, float Medio) mi = Comparar(durante, miragem);
		Conferir(distinguem > 100 && mi.Desenho > 400 && mi.Diferentes == 0,
			"(K9c) A MIRAGEM DO NAMEKUSEIJIN ESCURO ACESO E O CORPO: no Zanzoken o brilho tambem multiplica depois do rubro",
			$"{Ler(mi)}; cor media corpo aceso {Media(durante)}, miragem {Media(miragem)}; as duas contas discordam em {distinguem} px (piso 100)");
	}
}
