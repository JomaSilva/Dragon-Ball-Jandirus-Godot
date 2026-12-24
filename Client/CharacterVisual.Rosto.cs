using Godot;

namespace Jandirus.Client;

/// <summary>
/// **O BONECO DE FRENTE, PRA O ROSTO DO PAINEL** (o pedido 277, 2026-12-01) -- o dono: *"ter a imagem atual do rosto do personagem (a
/// aparencia muda conforma transforma tb)"*.
///
/// ============================ POR QUE LER A PILHA VIVA, E NAO VESTIR UM SEGUNDO BONECO ============================
/// A ficha (corpo, cabelo, roupa) chega por UMA porta, o `Vestir`; a FORMA chega por umas vinte: o `VestirAFormaSemCena` do `World`, o
/// rabo, a aureola, a fusao, o macaco e -- principalmente -- a cinematica (`Transformacao`), que acha o boneco pelo nome debaixo do corpo
/// e troca o cabelo dele no meio da cena. Um segundo boneco "alimentado pelo mesmo estado" teria de repetir todas, e a primeira esquecida
/// seria um rosto de cabelo preto num Super Saiyajin. Aqui a pergunta e outra: O QUE ESTE BONECO ESTA VESTINDO AGORA? -- e quem responde
/// e a propria pilha de camadas (<see cref="_camadas"/>), pelas duas autoridades que ja existem: a <see cref="Escondida"/> (o que a forma
/// apaga: o macaco engole tudo, o bebe nao veste nada) e a tinta do material de cada camada.
///
/// DE FRENTE E PARADO, seja qual for a pose do corpo: o quadro e o `default_south` de olhos abertos (o de maior duracao: os tres primeiros
/// sao a piscada), e a camada sem ele cai no primeiro passo da caminhada de frente -- a mesma descida do <see cref="Escolher"/>. Camada
/// que a POSE apagou (a roupa sem quadro deitado, com o corpo no chao) continua no rosto: o rosto nao deita.
///
/// O QUE FICA DE FORA, de proposito: as camadas de EFEITO (<see cref="EhEfeito"/>: a fagulha do Legendary, o brilho do ki divino, a
/// silhueta de luz da cinematica), que tem relogio proprio e folha maior que o corpo; o contorno pulsante da forma, o lampejo do golpe e
/// as feridas, que moram em uniformes escritos por quadro no material do boneco do mundo; e o que e da RAIZ do boneco e nao das camadas
/// (o giro de quem voa ou caiu, a transparencia do morto de passagem). O rosto e um retrato: de pe, opaco e limpo.
///
/// O RUBRO DO KAIO-KEN ENTRA (o pedido 279, 2026-12-01): e a cor que o personagem TEM enquanto o Kaio-ken esta aceso, camada por camada
/// (<see cref="RubroDa"/>) -- o rosto avermelha e volta com o corpo.
/// ====================================================================================================================
/// </summary>
public partial class CharacterVisual
{
	/// <summary>
	/// Uma camada do boneco de frente e parado: o quadro; o lugar, o deslocamento e a escala do no dela (os tres como estao no boneco: o
	/// `Offset` ancora pelos pes a folha de tamanho estranho e a escala e o porte da forma, e copiar os tres e o que poe o macaco de 96 px
	/// e o Orange esticado no lugar certo sem refazer a conta); a cor do no (`Modulate * SelfModulate`: o tom do Namekuseijin); a tinta do
	/// material (cor e modo, o par); o rubro do Kaio-ken (tudo zero com ele apagado, e na camada que nao o leva) e se e ela que CONDUZ o
	/// enquadramento (o corpo que esta na tela).
	/// </summary>
	public readonly record struct CamadaDeFrente(
		Texture2D Quadro, Vector2 Lugar, Vector2 Deslocamento, Vector2 Escala, Color Cor, Vector3 Tinta, int ModoDaTinta, Color Rubro, bool Conduz, bool Olhos,
		Texture2D? Pele = null, Vector3? Segunda = null, Vector3[]? Bio = null, AtlasTexture? FrenteCauda = null, bool EspelhoCauda = false);

	// Os nomes entregues ao motor a cada leitura da pilha: um `StringName` guardado por nome (a `string` no lugar fabricaria um por chamada).
	private static readonly StringName
		AnimDeFrente = "default_south", AnimDeFrenteAndando = "walk_south", AnimSemLado = "default", AnimSemLadoAndando = "walk";

	/// <summary>
	/// O quadro "de frente, parado, de olhos abertos" de uma folha, ou nulo quando ela nao tem pose de frente nenhuma. Sem cache: a conta
	/// so roda quando o rosto e refeito (a pilha mudou), e nao a cada conferida.
	/// </summary>
	private static Texture2D? QuadroDeFrente(SpriteFrames f)
	{
		StringName? anim = f.HasAnimation(AnimDeFrente) ? AnimDeFrente
			: f.HasAnimation(AnimDeFrenteAndando) ? AnimDeFrenteAndando
			: f.HasAnimation(AnimSemLado) ? AnimSemLado
			: f.HasAnimation(AnimSemLadoAndando) ? AnimSemLadoAndando : null;
		if (anim == null || f.GetFrameCount(anim) == 0) return null;

		// O QUADRO DE MAIOR DURACAO: no parado de frente (`1, 1, 1, 30`) os tres primeiros sao a piscada. Empate = o primeiro.
		int melhor = 0;
		for (int i = 1; i < f.GetFrameCount(anim); i++)
			if (f.GetFrameDuration(anim, i) > f.GetFrameDuration(anim, melhor)) melhor = i;
		return f.GetFrameTexture(anim, melhor);
	}

	/// <summary>
	/// A camada que decide o enquadramento do rosto: o corpo que esta NA TELA -- o da forma quando ele existe e aparece (no bebe ele fica
	/// escondido), senao o da ficha.
	/// </summary>
	private AnimatedSprite2D? CondutorDoRosto =>
		_corpoDaForma != null && IsInstanceValid(_corpoDaForma) && _corpoDaForma.SpriteFrames != null && !Escondida(_corpoDaForma, true) ? _corpoDaForma : _corpo;

	/// <summary>
	/// A PILHA DE FRENTE, de baixo pra cima (a ordem da <see cref="_camadas"/>, que o `Reordenar` mantem). A lista e de quem chama, e e
	/// recheada e nao devolvida: o painel a pede de novo toda vez que a <see cref="AssinaturaDeFrente"/> muda. Vazia = o boneco ainda nao se
	/// vestiu, ou a passagem do Majin esta acesa (ela esconde tudo): quem chama fica com o ultimo rosto.
	/// </summary>
	public void PilhaDeFrente(List<CamadaDeFrente> saida)
	{
		saida.Clear();
		AnimatedSprite2D? condutor = CondutorDoRosto;
		foreach (AnimatedSprite2D s in _camadas)
		{
			if (!IsInstanceValid(s) || s.SpriteFrames is not { } f || Escondida(s, true) || EhEfeito(s)) continue;
			if (QuadroDeFrente(f) is not { } quadro) continue;

			Tinta t = s.Material is ShaderMaterial m ? Tinta.Do(m) : Tinta.Nenhuma;
			// (2026-12-14, o pedido 383) O Frost pode alternar quadros de 32 e 40. O espelho ancora o corpo
			// pelos pes da folha dos olhos, mesmo quando a forma de repouso era a folha mais alta.
			Vector2 recuo = s.Offset;
			AtlasTexture? frenteCauda = null;
			if (ReferenceEquals(s, _rabo) && CorpoDaCintura480?.SpriteFrames?.HasMeta("g480") == true)
			{
				recuo = Geracoes480.CinturaFrontal(Jovem480);
				quadro = f.GetFrameTexture(Geracoes480.CaudaDaPose("default_south", Jovem480)!,0);
				frenteCauda = QuadroDeFrente(CorpoDaCintura480.SpriteFrames) as AtlasTexture;
			}
			if (ReferenceEquals(s, condutor) && Jandirus.Core.Races.FormasDeFrost.EhFrost(_racaDaFicha))
				recuo.Y = (32 - quadro.GetHeight()) * 0.5f;
			saida.Add(new CamadaDeFrente(quadro, s.Position, recuo, s.Scale, s.Modulate * s.SelfModulate, t.Cor, t.Modo, RubroDa(s),
										 ReferenceEquals(s, condutor), ReferenceEquals(s, _olhos), t.Pele, t.Segunda, t.Bio, frenteCauda, frenteCauda != null
										 	&& Geracoes480.EspelharCauda(Jovem480,0)));
		}
	}

	/// <summary>
	/// UM NUMERO QUE MUDA QUANDO O ROSTO MUDA: a folha, o lugar, a escala, a cor, a tinta e o rubro de cada camada que a <see cref="PilhaDeFrente"/>
	/// entregaria. O painel o confere algumas vezes por segundo e so refaz o rosto quando ele muda -- o boneco nao avisa que trocou de
	/// cabelo (as portas sao muitas, ver o cabecalho), e um aviso em cada uma seria a lista que este arquivo existe pra nao manter.
	/// </summary>
	public long AssinaturaDeFrente()
	{
		long a = 17;
		foreach (AnimatedSprite2D s in _camadas)
		{
			if (!IsInstanceValid(s) || s.SpriteFrames is not { } f || Escondida(s, true) || EhEfeito(s)) continue;

			Tinta t = s.Material is ShaderMaterial m ? Tinta.Do(m) : Tinta.Nenhuma;
			a = unchecked(a * 31 + (long)f.GetInstanceId());
			a = unchecked(a * 31 + HashCode.Combine(s.Position, ReferenceEquals(s, _rabo) ? Vector2.Zero : s.Offset, s.Scale, s.Modulate * s.SelfModulate, t.Cor, t.Modo,
				RubroDa(s), t.Pele != null));
			if (t.Segunda is { } outra) a = unchecked(a * 31 + outra.GetHashCode());
			// (2026-12-18, o pedido 448) A mesma folha ganha outra paleta sem trocar o corpo. Comparar os tons, nao o endereco da lista.
			if (t.Bio is { } paleta)
				foreach (Vector3 cor in paleta) a = unchecked(a * 31 + cor.GetHashCode());
		}
		return a;
	}

	/// <summary>
	/// Pinta um sprite do espelho com a tinta de uma camada, pela mesma porta do boneco (<see cref="Tinta.Escrever"/>, o par inteiro) e com
	/// o MESMO shader -- um `Modulate` no lugar multiplicaria a arte, e o cabelo dourado sairia marrom. O material e do espelho (um por
	/// sprite, criado uma vez): o do boneco do mundo carrega a caixa do quadro VIVO, o lampejo do golpe e o banho da cinematica.
	/// O RUBRO DO KAIO-KEN vai pelo mesmo material, escrito toda vez: o espelho e reaproveitado, e o zero do apagado e o que o desavermelha.
	/// </summary>
	public static void TingirEspelho(Sprite2D espelho, in CamadaDeFrente camada)
	{
		if (espelho.Material is not ShaderMaterial m) espelho.Material = m = new ShaderMaterial { Shader = ShaderTinta };
		new Tinta(camada.Tinta, camada.ModoDaTinta, camada.Pele, camada.Segunda, camada.Bio).Escrever(m);
		m.SetShaderParameter(UniKaioken, camada.Rubro);
		// (Ensaio 480) Sem tinta, mostrar a iris da folha. O mesmo espelho tambem pode receber outra camada depois.
		bool iris = camada.Olhos && camada.Quadro is AtlasTexture atlas && atlas.Atlas?.HasMeta("g480") == true;
		m.SetShaderParameter("iris_geracoes", iris);
		espelho.FlipH = camada.EspelhoCauda;
		Geracoes480.OcluirRaiz(m, camada.FrenteCauda, camada.Quadro as AtlasTexture, camada.Deslocamento, camada.EspelhoCauda);
	}

	/// <summary>
	/// A CAIXA DE PIXEL ACESO DE CADA QUADRO JA LIDO, em pixel do quadro. Ler a imagem de um quadro decodifica a folha inteira (ver o cache
	/// da NebulosaDaForma). (2026-12-14, o pedido 383) Uma vez por folha do corpo e uma para a folha dos olhos.
	/// </summary>
	private static readonly Dictionary<ulong, (Texture2D Quadro, Rect2I Caixa, float Raio)> CaixasAcesas = [];

	/// <summary>
	/// Onde este quadro tem pixel aceso (o `GetUsedRect` da imagem dele), em pixel do quadro. O quadro todo quando a imagem nao pode ser
	/// lida ou e toda transparente -- e o lado certo do erro: o rosto enquadra o tile inteiro em vez de sumir.
	/// </summary>
	public static Rect2I CaixaAcesaDoQuadro(Texture2D quadro) => CaixaAcesaDoQuadro(quadro, out _);

	// (2026-12-14, o pedido 383) Medir os chifres enquanto a imagem ja esta na memoria. So as linhas acima dos olhos,
	// sem contar a cauda e os ombros. Na folha da Majin ha residuos brancos com alfa de apenas 1 em 255.
	public static Rect2I CaixaAcesaDoQuadro(Texture2D quadro, out float raio)
	{
		ulong id = quadro.GetInstanceId();
		if (CaixasAcesas.TryGetValue(id, out var achada))
		{
			raio = achada.Raio;
			return achada.Caixa;
		}

		raio = 0;
		var caixa = new Rect2I(Vector2I.Zero, (Vector2I)quadro.GetSize());
		if (quadro.GetImage() is { } img && !img.IsEmpty() && img.GetUsedRect() is { Size: { X: > 0, Y: > 0 } } acesa)
		{
			caixa = acesa;
			if (img.GetWidth() == 32 && (acesa.Position.X < 3 || acesa.End.X > 29) && (!img.IsCompressed() || img.Decompress() == Error.Ok))
				for (int y = acesa.Position.Y; y < img.GetHeight() - 20; y++)
					for (int x = 0; x < 3; x++)
						if (img.GetPixel(x, y).A > 0.03f || img.GetPixel(31 - x, y).A > 0.03f)
							raio = Math.Max(raio, 16 - x);
		}
		CaixasAcesas[id] = (quadro, caixa, raio);
		return caixa;
	}
}
