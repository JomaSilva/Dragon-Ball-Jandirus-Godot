#if DEBUG
using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.World;

namespace Jandirus.Client;

public partial class RoboDaCorDoRastro
{
	// (2026-12-20, o pedido 470) Assinatura dos 11.476 quadros anteriores, com as dez poses antigas sob
	// enrage_original. A referencia foi tirada das folhas antes da conversao, sem ler a paleta nova.
	private const string Antes470 = "AD04B3AC03991F2B52847F0F40B1B53CE1AEAAC42373AC791D6FB5FBE6DDB574";

	private static PecaDeRoupa Colorir470(string caminho)
	{
		Rgb[] cores = [new(31, 181, 167), new(236, 158, 65), new(167, 103, 238), new(241, 68, 98),
			new(44, 113, 231), new(174, 226, 94), new(255, 211, 212), new(70, 49, 123)];
		var peca = new PecaDeRoupa(caminho);
		for (int i = 0; i < PaletaRoupa470.Canais(caminho); i++)
		{
			Rgb cor = cores[i];
			if (cor.Equals(PaletaRoupa470.Padrao(caminho, i))) cor = new Rgb(10, 20, 30);
			peca = peca.Pintar470(i, cor);
		}
		return peca;
	}

	// (2026-12-20, o pedido 470) O material do icone e independente do de Vestir. Trocar so a cor
	// deve atualizar a mesma camada e sua copia no retrato e no borrao. Limpar a tinta deve desfazer tudo.
	// (2026-12-23, o pedido 481) O corpo novo veste o corte novo da peca, com o mapa desse corte, e o icone da mochila e um quadro solto com o mapa
	// dele. O Fat Boo, vestido por ultimo, conserva a peca e o mapa antigos. As cores sao as mesmas em todos.
	private void Vestida470(CharacterVisual v)
	{
		const string caminho = "res://Assets/Sprites/Clothes/Blue suit.tres";
		var peca = new PecaDeRoupa(caminho).Pintar470(1, new Rgb(28, 202, 159));
		var antiga = CharacterVisual.MaterialDaPeca470(peca)!;
		var tons = PeleNeutra419.Cores448(antiga);
		foreach (bool novo in new[] { true, false })
		{
			var mapa = novo ? Geracoes480.MascaraDaPeca(caminho, false, false, false) : PeleNeutra419.Ler(antiga);
			void Vestir(PecaDeRoupa qual) =>
				v.Vestir(_cat, new Appearance { Corpo = novo ? 0 : FatBoo481.Indice, Roupa = [qual] }, novo ? "Human" : FatBoo481.Raca, "Male");
			bool Mesma(Material? material) => material is ShaderMaterial m && mapa != null && PeleNeutra419.Ler(m) == mapa
				&& tons != null && PeleNeutra419.Cores448(m) is { } outras && outras.SequenceEqual(tons);
			Vestir(new PecaDeRoupa(caminho));
			v.SetMotion(Facing.South, false);
			long antes = v.AssinaturaDeFrente();
			var pano = Camadas(v).Single(s => s.SpriteFrames?.ResourcePath == caminho);
			bool corte = pano.SpriteFrames.HasMeta("g480") == novo;
			Vestir(peca);
			bool corpo = Mesma(pano.Material) && v.AssinaturaDeFrente() != antes && tons is { Length: 8 }
				&& tons[0] == -Vector3.One && tons[1].IsEqualApprox(new Vector3(28, 202, 159) / 255f);
			var frente = new List<CharacterVisual.CamadaDeFrente>();
			v.PilhaDeFrente(frente);
			bool retrato = frente.Any(c => c.Pele == mapa && c.Bio != null && tons != null && c.Bio.SequenceEqual(tons));
			var rastro = v.FotografarBorrado(Vector2.Right, .8f);
			bool borrao = rastro.GetChildren().OfType<Sprite2D>().Any(s => Mesma(s.Material));
			rastro.Free();
			Vestir(new PecaDeRoupa(caminho));
			bool limpa = PeleNeutra419.Ler((ShaderMaterial)pano.Material) == null && antes == v.AssinaturaDeFrente();
			Conferir(corte && corpo && retrato && borrao && limpa, $"R470.3 a paleta veste o corpo, o retrato e o rastro, na {(novo ? "base nova" : "arte antiga")}",
				$"corte {corte}, corpo {corpo}, retrato {retrato}, borrao {borrao}, limpa {limpa}");
		}
		var icone = CharacterVisual.MaterialDaPeca470(peca, Geracoes480.Retrato(caminho))!;
		var doIcone = PeleNeutra419.Ler(icone);
		Conferir(doIcone != null && doIcone == Geracoes480.FamiliasDoRetrato(caminho) && doIcone.GetSize() == new Vector2(32, 32)
			&& tons != null && PeleNeutra419.Cores448(icone) is { } doMapa && doMapa.SequenceEqual(tons),
			"R470.3 o icone da mochila leva o mapa do proprio quadro e as mesmas cores", $"mapa de {doIcone?.GetSize()}");
	}

	private async Task Roupa470()
	{
		const int colunas = 17, passo = 36;
		string[] caminhos = _cat.Roupas.Concat(_cat.Armaduras).ToArray();
		var tela = new SubViewport { World2D = new World2D(), Disable3D = true, Size = new Vector2I(colunas * passo, 13 * passo) };
		AddChild(tela);
		tela.CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest;
		tela.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
		tela.RenderTargetClearMode = SubViewport.ClearMode.Always;
		var fundo = new Color("243950");
		tela.AddChild(new ColorRect { Size = (Vector2)tela.Size, Color = fundo });
		try
		{
			var v = new CharacterVisual { Visible = false };
			tela.AddChild(v);
			Parar(v);
			Vestida470(v);
			var personagem = CamadaDoCorpo(v)!.SpriteFrames.GetFrameTexture("enrage", 0);
			var poses = new List<AnimatedSprite2D>();
			var assinaturas = new System.Text.StringBuilder();
			int antigas = 0;
			for (int i = 0; i < caminhos.Length; i++)
			{
				string caminho = caminhos[i];
				var folha = FolhasPresas.Carregar(caminho) ?? throw new InvalidOperationException(caminho);
				if (folha.ResourcePath != caminho || !folha.HasAnimation("enrage") || folha.GetFrameCount("enrage") != 1
					|| folha.GetFrameTexture("enrage", 0) is not AtlasTexture q || q.Region.Size != new Vector2(32, 32))
					throw new InvalidOperationException("pose enrage de " + caminho);
				if (folha.HasAnimation("enrage_original")) antigas++;
				using var arte = Ler419(q.Atlas);
				assinaturas.Append(Assinatura465(folha, arte));
				var pos = new Vector2(i % colunas * passo + 2, i / colunas * passo + 2);
				tela.AddChild(new Sprite2D { Texture = personagem, Position = pos, Centered = false });
				var pose = new AnimatedSprite2D { SpriteFrames = folha, Position = pos, Centered = false };
				tela.AddChild(pose);
				pose.Play("enrage");
				poses.Add(pose);
			}
			byte[] dados = System.Text.Encoding.ASCII.GetBytes(assinaturas.ToString());
			string assinatura = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(dados));
			Conferir(assinatura == Antes470, "R470.1 todos os quadros antigos em suas cores exatas", assinatura);
			Conferir(poses.Count == 221 && antigas == 10, "R470.2 pose unica nas roupas e armaduras", $"{poses.Count} pecas, {antigas} antigas");
			foreach (bool pintar in new[] { false, true })
			{
				if (pintar)
					for (int i = 0; i < poses.Count; i++) poses[i].Material = CharacterVisual.MaterialDaPeca470(Colorir470(caminhos[i]));
				await Quadros(4);
				using var foto = tela.GetTexture().GetImage();
				string modo = pintar ? "cores" : "natural";
				if (foto.SavePng($"user://roupa470-{modo}.png") != Error.Ok) throw new InvalidOperationException("foto " + modo);
				for (int i = 0; i < poses.Count; i++) ConferirPeca470(caminhos[i], poses[i], foto, pintar);
			}
			MapaInteiro470(caminhos);
			await CorteNovo470(tela, poses, caminhos, fundo);
		}
		catch (Exception e) { Conferir(false, "R470.0 paletas e roupas", e.ToString().ReplaceLineEndings(" ")); }
		finally { tela.Free(); }
	}

	private void ConferirPeca470(string caminho, AnimatedSprite2D pose, Image foto, bool pintar)
	{
		(int visiveis, int desvios) = Contar470(caminho, pose, foto, pintar, null);
		string modo = pintar ? "cores" : "natural";
		Conferir(pose.Animation == "enrage" && pose.Frame == 0 && visiveis > 0 && desvios == 0,
			$"R470.4 {modo} {caminho}", $"{visiveis} pixels, {desvios} desvios");
	}

	// (2026-12-23, o pedido 481) O PNG cinza de onde o atlas colorido saiu: a chave do tom de cada ponto.
	private static Image Cinza470(Texture2D atlas)
	{
		var cinza = new Image();
		if (cinza.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(atlas.ResourcePath)) != Error.Ok)
			throw new InvalidOperationException("sem o cinza de " + atlas.ResourcePath);
		cinza.Convert(Image.Format.Rgba8);
		return cinza;
	}

	// (2026-12-23, o pedido 481) O tom de cada ponto sai da CHAVE DE CINZA do PNG, e nao mais da cor: duas chaves podem ter a mesma cor original com luz
	// ou familia diferentes. Sem `fundo` o corpo esta por baixo, e o alfa parcial fica so com a assinatura dos quadros.
	private static (int Visiveis, int Desvios) Contar470(string caminho, AnimatedSprite2D pose, Image foto, bool pintar, Color? fundo)
	{
		var q = (AtlasTexture)pose.SpriteFrames.GetFrameTexture("enrage", 0);
		using var arte = Ler419(q.Atlas);
		using var cinza = Cinza470(q.Atlas);
		Vector2I inicio = (Vector2I)q.Region.Position, pos = (Vector2I)pose.Position;
		var peca = Colorir470(caminho);
		var tons = PaletaRoupa470.Tons(caminho).ToDictionary(p => (int)p.Cinza);
		int visiveis = 0, desvios = 0;
		for (int y = 0; y < 32; y++)
			for (int x = 0; x < 32; x++)
			{
				var a = arte.GetPixel(inicio.X + x, inicio.Y + y);
				if (a.A8 == 0) continue;
				visiveis++;
				if (a.A8 != 255 && fundo == null) continue;
				if (!tons.TryGetValue(cinza.GetPixel(inicio.X + x, inicio.Y + y).R8, out var t) || a.R8 != t.Cor.R || a.G8 != t.Cor.G || a.B8 != t.Cor.B)
				{
					desvios++;
					continue;
				}
				Color alvo = a;
				if (pintar && t.Canal >= 0 && peca.Cor470(t.Canal) is { } cor)
				{
					var c = new Color(cor.R / 255f, cor.G / 255f, cor.B / 255f);
					alvo = t.Luz <= 192 ? c * (t.Luz / 192f) : c.Lerp(Colors.White, (t.Luz - 192) / 209f);
				}
				if (fundo is { } atras) alvo = atras.Lerp(alvo, a.A);
				var pixel = foto.GetPixel(pos.X + x, pos.Y + y);
				if (Math.Abs(pixel.R8 - alvo.R8) > Folga || Math.Abs(pixel.G8 - alvo.G8) > Folga || Math.Abs(pixel.B8 - alvo.B8) > Folga) desvios++;
			}
		return (visiveis, desvios);
	}

	// (2026-12-23, o pedido 481) As mesmas pecas no corte adulto que o corpo novo veste, sozinhas sobre o fundo: ali o alfa parcial tambem entra na
	// conta. Uma linha por modo, com a primeira peca que errar.
	private async Task CorteNovo470(SubViewport tela, List<AnimatedSprite2D> poses, string[] caminhos, Color fundo)
	{
		foreach (var corpo in tela.GetChildren().OfType<Sprite2D>()) corpo.Visible = false;
		foreach (bool pintar in new[] { false, true })
		{
			for (int i = 0; i < poses.Count; i++)
			{
				if (!pintar)
				{
					poses[i].Material = null;
					poses[i].SpriteFrames = Geracoes480.Obter(caminhos[i], false) ?? throw new InvalidOperationException("sem corte novo: " + caminhos[i]);
					poses[i].Play("enrage");
					continue;
				}
				var m = CharacterVisual.MaterialDaPeca470(Colorir470(caminhos[i]))!;
				PeleNeutra419.Aplicar(m, Geracoes480.MascaraDaPeca(caminhos[i], false, false, false), null, PeleNeutra419.Cores448(m));
				poses[i].Material = m;
			}
			await Quadros(4);
			using var foto = tela.GetTexture().GetImage();
			string modo = pintar ? "cores" : "natural", primeira = "";
			if (foto.SavePng($"user://roupa481-{modo}.png") != Error.Ok) throw new InvalidOperationException("foto do corte novo " + modo);
			int certas = 0, pixels = 0;
			for (int i = 0; i < poses.Count; i++)
			{
				(int visiveis, int desvios) = Contar470(caminhos[i], poses[i], foto, pintar, fundo);
				pixels += visiveis;
				if (visiveis > 0 && desvios == 0 && ((AtlasTexture)poses[i].SpriteFrames.GetFrameTexture("enrage", 0)).Region == Grito481) certas++;
				else if (primeira.Length == 0) primeira = $", a primeira errada {caminhos[i]} com {desvios} de {visiveis}";
			}
			Conferir(certas == caminhos.Length, $"R470.5 {modo}, no corte da base nova", $"{certas} de {caminhos.Length} pecas, {pixels} pixels{primeira}");
		}
	}

	// (2026-12-23, o pedido 481) O mapa da folha antiga, em TODOS os quadros dela, contra a chave de cinza do PNG: a foto so alcanca o quadro do grito.
	private void MapaInteiro470(string[] caminhos)
	{
		var erradas = new List<string>();
		int pontos = 0;
		foreach (string caminho in caminhos)
		{
			using var cinza = Cinza470(((AtlasTexture)FolhasPresas.Carregar(caminho)!.GetFrameTexture("enrage", 0)).Atlas);
			using var mapa = Ler419(AtlasDeRoupa470.Mascara(caminho, false, nova: false)!);
			var certo = new (byte Luz, byte Familia)[256];
			foreach (var t in PaletaRoupa470.Tons(caminho))
				if (t.Canal >= 0) certo[t.Cinza] = (t.Luz, (byte)(((t.Canal + 1) * 255 + 4) / 8));
			byte[] chaves = cinza.GetData(), tintas = mapa.GetData();
			if (chaves.Length != tintas.Length) { erradas.Add(caminho + " em outro tamanho"); continue; }
			int fora = 0;
			for (int i = 0; i < chaves.Length; i += 4)
			{
				if (chaves[i + 3] == 0) continue;
				pontos++;
				if ((tintas[i], tintas[i + 3]) != certo[chaves[i]]) fora++;
			}
			if (fora > 0) erradas.Add($"{caminho} em {fora} pontos");
		}
		Conferir(erradas.Count == 0 && pontos > 0, "R470.6 o mapa da folha antiga segue a chave de cinza em todos os quadros",
			$"{pontos} pontos de {caminhos.Length} pecas{(erradas.Count == 0 ? "" : ", fora do tom: " + string.Join(", ", erradas))}");
	}
}
#endif
