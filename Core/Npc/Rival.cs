using Jandirus.Core.Tech;

namespace Jandirus.Core.Npc;

/// <summary>
/// (2026-12-08, pedido 320) O RIVAL DE TREINO -- o habitante que um personagem, com a amizade cheia, tornou o seu rival (ver
/// <see cref="Rivalidade"/>). NAO confundir com `Relacao.RivalBom`/`RivalRuim` (a aba People, entre jogadores) nem com
/// `Fusao.SaoRivais`: este e um NPC, e o que ele tem de rival e o poder, que corre atras do poder do dono.
///
/// MORA NA FICHA (`Fighter.Rival`), como o <see cref="Aliado"/>: campo publico, entao vai pro save sozinho e some com a ficha (a vaga
/// reciclada nasce sem ele). O habitante comum nao tem identidade entre sessoes (o id e `_nextId++`), entao quem guarda QUEM ele e -- o
/// nome, a raca, a cara, a casa -- e este registro, e o servidor refaz o corpo dele a cada sessao do dono (`GameServer.Rival.cs`).
/// </summary>
public sealed class RivalDeTreino
{
	/// <summary>Quem ele e: o nome, a raca, o genero e a cara do habitante do dia em que virou rival.</summary>
	public string Nome = "", Raca = "", Genero = "";
	public Appearance.Appearance Visual = new();

	/// <summary>A CASA: a zona (as tres partes de um `ZoneKey`, como no save do jogador) e o ponto onde ele estava quando virou rival.</summary>
	public byte ZonaTipo;
	public string Zona = "";
	public ulong ZonaSeed;
	public float CasaX, CasaY;

	/// <summary>Quantas vezes o poder do dono ele persegue (<see cref="Rivalidade.RazaoMinima"/> a <see cref="Rivalidade.RazaoMaxima"/>).</summary>
	public double Razao = Rivalidade.RazaoInicial;

	/// <summary>O BP base dele AGORA: anda pro alvo devagar (<see cref="Rivalidade.Passo"/>), e e o que o corpo recebe.</summary>
	public double BpAtual;

	/// <summary>As lutas de rival que valeram, do lado do dono: as que ele venceu e as que perdeu (o empate nao conta).</summary>
	public int Vitorias, Derrotas;

	/// <summary>Desde quando (Unix ms). Tambem e o "lugar" do sorteio do corpo dele: o mesmo corpo a cada sessao.</summary>
	public long Desde;

	/// <summary>
	/// (2026-12-12, o pedido 366) SEGUE O DONO (o "Seguir" do cartao dele na aba Allies): na mesma zona anda atras dele, e nas outras vai
	/// junto pelo relogio de 1 Hz (`GameServer.Rival.cs`). Vai pro save: o relog guarda.
	/// </summary>
	public bool Seguindo;

	/// <summary>(2026-12-12, o pedido 366) Quando a ajuda volta a valer (Unix ms; 0 = pronta): o chamado aceito poe agora + 6 h, e grava.</summary>
	public long AjudaProntaEm;
}

/// <summary>
/// ============================ O RIVAL QUE ACOMPANHA O SEU PODER (2026-12-08, pedido 320) ============================
/// O dono: *"Faca q tenha como ao ter um npc na amizade maxima, transformar ele no seu rival ao qual ele acompanha seu poder (se vc ganha
/// uma luta dele, ele comeca a treinar pra te superar, se ele ganha ele relaxa e ele perde um pouco de poder) entao tipo teria o bp dele
/// vezes um ratio e esse ratio q varia quando jogador perde ou ganha, e essa variacao de bp n deve ser instantanea podendo usar um vel*dt
/// no lerp"*. O DM nao tem nada parecido: a regra e do dono, e os numeros sao o padrao seguro do desenho (a confirmar com ele).
///
///   * O ALVO e <see cref="RivalDeTreino.Razao"/> vezes o BP BASE do dono (a ficha de verdade; nao a forma, a raiva nem a barra).
///   * O PODER dele anda pro alvo a cada segundo: `bp += (alvo - bp) * min(1, Velocidade * dt)` -- nunca de uma vez.
///   * A LUTA DE RIVAL (o treino da amizade, com o poder dele): o dono venceu, a razao sobe; o rival venceu, ela desce; o tempo, nada.
///   * Um rival por personagem, e o habitante e rival de um so. Morto, a rivalidade acaba de vez; desfeita, ele volta a ser habitante.
/// ==================================================================================================================
/// </summary>
public static class Rivalidade
{
	/// <summary>A razao de quem acabou de virar rival: o mesmo poder do dono.</summary>
	public const double RazaoInicial = 1.0;

	/// <summary>O dono venceu a luta de rival: ele "treina pra te superar".</summary>
	public const double SobeQuandoODonoVence = 0.10;

	/// <summary>O rival venceu: ele "relaxa e perde um pouco de poder".</summary>
	public const double DesceQuandoORivalVence = 0.05;

	/// <summary>
	/// Os limites da razao. O teto de 1,5x fica abaixo do que viraria uma fabrica do bonus de lutar com quem e mais forte
	/// (`Fighter.FightGainMult`, ate 2x); o piso nao deixa o rival virar um saco de pancada.
	/// </summary>
	public const double RazaoMinima = 0.6, RazaoMaxima = 1.5;

	/// <summary>A velocidade do lerp, por segundo: 1/120 anda 63% da diferenca em uns dois minutos.</summary>
	public const double Velocidade = 1.0 / 120;

	/// <summary>O passo do relogio dos rivais, em segundos (o bloco de 1 Hz do `TickDosAliados`).</summary>
	public const double SegundosDoPasso = 1;

	/// <summary>O poder que o rival persegue.</summary>
	public static double Alvo(double razao, double bpDoDono) => razao * bpDoDono;

	/// <summary>UM PASSO DO LERP: o pedido do dono, "vel*dt no lerp" -- e sem passar do alvo (`min(1, ...)`).</summary>
	public static double Passo(double atual, double alvo, double dt) =>
		atual + (alvo - atual) * Math.Min(1, Velocidade * dt);

	/// <summary>A razao depois de uma luta de rival que valeu, dentro dos limites.</summary>
	public static double RazaoDepoisDaLuta(double razao, bool donoVenceu) =>
		Math.Clamp(razao + (donoVenceu ? SobeQuandoODonoVence : -DesceQuandoORivalVence), RazaoMinima, RazaoMaxima);

	// ---------------------------------------------------------------- o menu da tecla E
	/// <summary>A chave do menu E do rival (`Interacoes.De`) e os verbos dele (o canal da amizade, `ComandoDeAliados`).</summary>
	public const string TipoDoRival = "Habitante_Rival";

	public const string VerboTornar = "amizade_rival", VerboTreinar = "amizade_rival_treinar", VerboDesfazer = "amizade_rival_desfazer";

	/// <summary>Os rotulos dos botoes -- os robos os acham por aqui.</summary>
	public const string RotuloTornar = "Tornar rival", RotuloTreinar = "Treinar (luta de rival)", RotuloDesfazer = "Desfazer a rivalidade";

	/// <summary>O botao do menu do amigo (`Amizade.AcoesDoAmigo`), ao lado do "Recrutar".</summary>
	public static readonly Interacoes.Acao Tornar = new(RotuloTornar, VerboTornar, "",
		"ele passa a treinar pra acompanhar o seu poder -- vencer a luta de rival o faz correr atrás de você; perder, relaxar");

	/// <summary>O menu do SEU rival: a luta e o fim da rivalidade.</summary>
	public static readonly Interacoes.Acao[] AcoesDoRival =
	[
		// (2026-12-15, o pedido 387) Com pesos o rival mais forte acompanha o BP reduzido durante o treino.
		new(RotuloTreinar, VerboTreinar, "",
			"com pesos, ele reduz o poder pra acompanhar você. Se perder, ele treina pra te superar. Se vencer, relaxa"),
		new(RotuloDesfazer, VerboDesfazer, "", "ele deixa de ser seu rival e volta à vida de antes"),
	];

	// ---------------------------------------------------------------- o que o rival diz
	public const string FalaDoComeco = "A partir de hoje eu sou seu rival. Pode se preparar!";
	public const string FalaDaDerrota = "Da próxima eu te supero!";
	public const string FalaDaVitoria = "Hum... fácil demais.";

	// ---------------------------------------------------------------- (2026-12-12, o pedido 366) o cartao da aba Allies: seguir e ajudar
	/// <summary>A recarga da ajuda: 6 h reais, contadas do chamado aceito (o dono: *"um cooldown alto (6h)"*).</summary>
	public const long RecargaDaAjudaMs = 6L * 3600 * 1000;

	/// <summary>Quanto uma ajuda dura no maximo, em segundos: depois disto ele larga o alvo, mesmo de pe.</summary>
	public const int SegundosDaAjuda = 180;

	/// <summary>Os verbos do cartao (o canal da amizade, `ComandoDeAliados`; ate 24 letras, o fio) e os rotulos -- os robos os acham por aqui.</summary>
	public const string VerboSeguir = "amizade_rival_seguir", VerboCasa = "amizade_rival_casa", VerboAjudar = "amizade_rival_ajudar";

	public const string RotuloSeguir = "Seguir", RotuloCasa = "Voltar pra casa", RotuloAjudar = "Ajudar no alvo";
}
