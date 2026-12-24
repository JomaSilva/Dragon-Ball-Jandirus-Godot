using Jandirus.Core.Appearance;
using Jandirus.Core.Forms;
using Jandirus.Core.Races;

namespace Jandirus.Server;

/// <summary>
/// (2026-12-23, o pedido 482) O TAMANHO DO CORPO -- pequeno na crianca, grande na forma de corpo inchado, o da criacao no resto. A regra e do Core
/// (<see cref="Tamanhos.DoCorpo"/>, a mesma que a tela usa); aqui o servidor junta o que ela pergunta. A escolha mora na ficha
/// (`Fighter.tamanhoNosMods`), dentro dos `*Mod` desde o nascimento, e o tamanho de agora e AFIRMADO em todo tique e em toda troca de forma: nada
/// soma, entao nao ha o que desfazer. Vale pra todo corpo, o NPC tambem.
/// </summary>
public sealed partial class GameServer
{
	private void AfirmarOTamanho(ServerPlayer p) => p.Ficha.tamanhoDeAgora = TamanhoDeAgora(p);

	/// <summary>
	/// O corpo DE VERDADE: o do hospede na posse do Neo Tuffle (os atributos tambem sao os dele), e o proprio em quem so imita outro -- o adulto com
	/// a cara de uma crianca nao ganha a velocidade dela.
	/// </summary>
	private Tamanho TamanhoDeAgora(ServerPlayer p)
	{
		return Tamanhos.DoCorpo(TamanhoEscolhido(p), EhBebe(p) || CorpoJovemDeVerdade(p), SpriteDeVerdade(p), Catalogo.CorpoAVista(p.Forma.Def));
	}

	/// <summary>O corpo de verdade ainda e de jovem? O do imitado nao conta (na tela conta: `JovemNaTela`).</summary>
	private static bool CorpoJovemDeVerdade(ServerPlayer p, int? idade = null) =>
		Envelhecimento.CorpoJovem(p.CorpoDaPosse?.Raca ?? p.Race, p.IdadeDoRosto ?? IdadeDoCorpo(p, idade));

	/// <summary>
	/// A idade do CORPO em uso: na posse do Neo Tuffle e a do hospede, que envelhece junto com ele. E ela que anda com a raca do hospede: a velhice, o
	/// poder da idade (`Fighter.Idade`) e a aba Stats. Com a idade do Tuffle, o de 80 no corpo de um Humano de 20 morria de velhice.
	/// </summary>
	private static int IdadeDoCorpo(ServerPlayer p, int? idade = null) => (idade ?? p.Idade) + (p.CorpoDaPosse?.DiferencaDeIdade ?? 0);

	/// <summary>A cara e o genero do corpo em uso (o nome e o `NomeVisto`). A raca ja e `p.Race`: a posse a troca.</summary>
	private static Appearance VisualDoCorpo(ServerPlayer p) => p.CorpoDaPosse?.Visual ?? p.Visual;
	private static string GeneroDoCorpo(ServerPlayer p) => p.CorpoDaPosse?.Genero ?? p.Genero;

	/// <summary>
	/// (2026-12-24, o pedido 484) A CARA DE UMA COPIA (o Split Form, a simulacao, o reflexo da mente) e a que o dono MOSTRA, como o nome dela: no DM as duas
	/// saem de `usr.name` e `usr.icon`. A do fundido nascia com o rosto dele, ao lado da fusao. A do disfarcado vai no <see cref="DisfarceDaCopia"/>.
	/// </summary>
	private static Appearance VisualDaCopia(ServerPlayer dono) => (dono.LookDeFusao ?? VisualDoCorpo(dono)).Copiar();

	/// <summary>(2026-12-24, o pedido 484) O DISFARCE VAI NA COPIA, com o nome dela: a raca e o genero desenhados saem dele, e os da ficha entregavam o dono.</summary>
	private static DisfarceG12? DisfarceDaCopia(ServerPlayer dono, string nome) =>
		dono.CorpoDaPosse != null || dono.LookDeFusao != null || dono.Disfarce is not { } d ? null : new()
		{
			Nome = nome, Raca = d.Raca, Genero = d.Genero, Visual = d.Visual.Copiar(), DiferencaDeIdade = d.DiferencaDeIdade, Tamanho = d.Tamanho,
		};

	private string? SpriteDeVerdade(ServerPlayer p) =>
		_visual?.CorpoSprite(VisualDoCorpo(p), p.CorpoDaPosse?.Raca ?? p.Race, GeneroDoCorpo(p));

	/// <summary>
	/// A IDADE ESCRITA DE UMA VEZ (os desejos, o Restore Youth, o admin, o Time Store), que nao e a passagem do tempo. Na posse do Neo Tuffle o corpo
	/// passa a ter ESSA idade: o Tuffle de 60 num corpo de 25 pedia juventude, e o corpo ficava 35 anos abaixo dos 25 pedidos, uma crianca. O rosto
	/// imitado fica com a idade que tinha. Devolve se o corpo era jovem antes, na tela e de verdade, pro <see cref="AIdadeMudou"/>.
	/// </summary>
	private static (bool NaTela, bool DeVerdade) DarAIdade(ServerPlayer p, int idade)
	{
		(bool, bool) antes = (JovemNaTela(p), CorpoJovemDeVerdade(p));
		if (p.Disfarce is { } rosto) rosto.DiferencaDeIdade += p.Idade - idade;
		if (p.CorpoDaPosse is { } corpo) corpo.DiferencaDeIdade = 0;
		p.Idade = idade;
		return antes;
	}

	private static Tamanho TamanhoEscolhido(ServerPlayer p) => p.TamanhoDoRosto ?? p.Ficha.tamanhoNosMods;

	/// <summary>O escolhido do corpo que o MUNDO ve -- o do imitado em quem imita. O `S2C.PeerLook` o leva; a tela junta a idade e a forma.</summary>
	private static Tamanho TamanhoNaTela(ServerPlayer p) =>
		p.CorpoDaPosse == null && DisfarceDe(p) is { } outro ? outro.Tamanho : TamanhoEscolhido(p);

	/// <summary>
	/// O CORPO QUE FICOU NO CHAO cresce com quem saiu dele (a mente, o leme da nave): a idade, a hora de bebe e o tamanho, na tela de quem esta la fora.
	/// A roupa e o cabelo continuam os da hora em que ele saiu.
	/// </summary>
	private void CrescerOCorpoLargado(ServerPlayer pl)
	{
		if (pl.BonecoLargado is not { } fora) return;
		(fora.Idade, fora.BebeRestanteS) = (pl.Idade, pl.BebeRestanteS);
		AfirmarOTamanho(fora);
		fora.Ficha.Statify();
		ReapresentarAparencia(fora);
	}

	/// <summary>O corpo DE VERDADE cruzou a idade de adulto da raca (o relogio, a Sala do Tempo) ou voltou pra antes dela (o desejo, o admin).</summary>
	private void AvisarQueOCorpoMudou(ServerPlayer pl)
	{
		if (EhBebe(pl)) return;   // a idade anda com ele fora do jogo, a hora de bebe nao: quem avisa e o `Crescer`
		if (PaletaCorpo481.SoDeCrianca(SpriteDeVerdade(pl))) return;
		int anos = Envelhecimento.IdadeDeAdulto(pl.CorpoDaPosse?.Raca ?? pl.Race);
		Avisar(pl, CorpoJovemDeVerdade(pl)
			? $"Você tem menos de {anos} anos de novo: o seu corpo voltou a ser jovem, no tamanho Small."
			: $"Você completou {anos} anos: o seu corpo agora é de adulto, no tamanho {Tamanhos.Porte(TamanhoEscolhido(pl))}.");
	}
}
