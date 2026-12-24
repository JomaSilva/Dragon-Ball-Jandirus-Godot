namespace Jandirus.Core.Races;

/// <summary>(2026-12-23, o pedido 482) Os tres tamanhos de corpo. O texto da criacao e do save continua o do DM: "Medium", "Small", "Large".</summary>
public enum Tamanho : byte { Medio, Pequeno, Grande }

/// <summary>
/// (2026-12-23, o pedido 482) QUE TAMANHO UM CORPO TEM AGORA. A escolha da criacao (`CharacterDraft.Porte`) mexia so nos atributos, uma vez, no
/// nascimento. O dono: *"todos q tiverem com o corpo [versao] kid/teen serao sempre de forma forcada (small), na criacao de personagem escolher
/// o tamanho so aplica ao ficar adulto, enquanto for crianca vai ser small, formas como lssj e ssj grade q deixa o personagem no [sprite] bulked
/// mudam [seu] tamanho pra "large" so voltando ao tamanho escolhido na criacao ao sair dessa forma"*.
///
/// O tamanho vale nos atributos (`Fighter.tamanhoDeAgora`, escrito pelo servidor em todo tique de ficha) e na tela (`CharacterVisual.AplicarOPorte`).
/// </summary>
public static class Tamanhos
{
	/// <summary>
	/// *"se for small eles serao levemente menores q um de tamanho medio, e o large levemente maior"*. So no desenho de adulto: o de crianca ja e
	/// menor na propria folha (21 pontos de altura contra 26), e o adulto pequeno fica entre os dois. O quadro de 32 fecha em 29 e em 35 pontos.
	/// </summary>
	public const float EscalaDoPequeno = 29f / 32, EscalaDoGrande = 35f / 32;

	public static Tamanho Da(string? porte) => porte switch { "Small" => Tamanho.Pequeno, "Large" => Tamanho.Grande, _ => Tamanho.Medio };

	public static string Porte(Tamanho t) => t switch { Tamanho.Pequeno => "Small", Tamanho.Grande => "Large", _ => "Medium" };

	/// <summary>
	/// A REGRA, uma so pro servidor e pra tela. O corpo de crianca ganha de tudo ("sempre", "forcada"), inclusive da forma inchada: o Legendary
	/// de 10 anos usa a folha musculosa de crianca.
	/// </summary>
	public static Tamanho DeAgora(Tamanho escolhido, bool corpoDeCrianca, bool corpoInchado) =>
		corpoDeCrianca ? Tamanho.Pequeno : corpoInchado ? Tamanho.Grande : escolhido;

	/// <summary>
	/// A mesma regra, do que se sabe de um corpo: a escolha da criacao, se a idade e de crianca, a folha em que ele anda e o corpo da forma vestida
	/// (<see cref="Forms.Catalogo.CorpoAVista"/>). No SSJ4 o corpo e o de adulto em qualquer idade, e vale a escolha; a Forma Pura do Majin e corpo
	/// de crianca. A mulher e quem mais nao tem a folha inchada tambem ficam grandes: a forma e a mesma, e o tamanho e o que a mostra.
	/// </summary>
	public static Tamanho DoCorpo(Tamanho escolhido, bool jovem, string? folha, Forms.CorpoDeForma daForma) => DeAgora(escolhido,
		daForma switch
		{
			Forms.CorpoDeForma.MajinPuro => true,
			Forms.CorpoDeForma.Ssj4 => false,
			_ => jovem || Appearance.PaletaCorpo481.SoDeCrianca(folha),
		}, daForma == Forms.CorpoDeForma.Musculoso);

	public static float Escala(Tamanho t) => t switch { Tamanho.Pequeno => EscalaDoPequeno, Tamanho.Grande => EscalaDoGrande, _ => 1f };
}
