using Jandirus.Core.Appearance;
using Jandirus.Core.Npc;
using Jandirus.Core.Skills;
using Jandirus.Core.Stats;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// AS PORTAS DE PALCO DO ROBO `--diagvelhice` (2026-12-02, o pedido 281) -- ver `Client/RoboDaVelhice.cs`. O robo e o servidor rodam no
/// mesmo processo (`--host`). A idade do corpo do robo anda pelo relogio de producao (o robo soma no `AdiantoDaIdadeDeTeste` e o
/// `TickFichas` envelhece); o palco so faz o que o relogio nao faz:
///   * poe a idade do robo num ponto conhecido pela JUVENTUDE de producao (`PorIdade`, a porta das Esferas): a conta da bancada e
///     descartavel e volta de cada rodada com a idade que o relogio de verdade lhe deu;
///   * veste no robo um cabelo de cor forte (a foto de "antes" precisa de contraste com o branco);
///   * forja corpos alheios com raca e idade dadas (o Humano de 60 e o de 30, o Saiyajin no auge) -- corpos sem tela, que o relogio
///     nao envelhece (`ContarAIdade` e so de jogador);
///   * mata e revive o robo sem a viagem (a ficha do morto velho na aba Stats).
/// </summary>
public sealed partial class GameServer
{
	/// <summary>Faixa de ids dos corpos forjados por este palco -- longe do `_nextId` e das outras bancadas (98.300, 98.800).</summary>
	private const int PalcoVelhice_IdBase = 98_560;

	private int PalcoVelhice_Forjados;

	/// <summary>Os corpos que este palco pos no mundo, pro <see cref="PalcoVelhice_Limpar"/> recolher.</summary>
	private readonly List<int> PalcoVelhice_Nascidos = [];

	/// <summary>
	/// A JUVENTUDE DE PRODUCAO no corpo do robo (`PorIdade`: a idade no maximo o auge, os meses zerados, o carimbo do relogio em "agora", o
	/// gancho da velhice, a ficha e o save). Devolve a idade que ficou, ou -1 sem o corpo.
	/// </summary>
	internal int PalcoVelhice_Juventude(int id, int idade) =>
		_players.TryGetValue(id, out ServerPlayer? pl) ? PorIdade(pl, idade) : -1;

	/// <summary>O cabelo e a cor dele na ficha do robo, e a zona o ve de novo. Falso sem o corpo.</summary>
	internal bool PalcoVelhice_VestirCabelo(int id, string cabelo, Rgb cor)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return false;
		pl.Visual.Cabelo = cabelo;
		pl.Visual.CorCabelo = cor;
		ReapresentarAparencia(pl);
		return true;
	}

	/// <summary>A idade, os meses e a condicao de um corpo (pro log do robo), ou nulo sem ele.</summary>
	internal (int Idade, int Meses, bool Morto)? PalcoVelhice_Ficha(int id) =>
		_players.TryGetValue(id, out ServerPlayer? pl) ? (pl.Idade, pl.MesesDaIdade, pl.Ficha.dead) : null;

	/// <summary>
	/// UM CORPO ALHEIO ao lado do robo, com a raca e a idade dadas (nos dois campos: o `ServerPlayer.Idade` e o que o pacote de aparencia
	/// le, o `Fighter.Idade` o que a ficha le). A aparencia e a do `AparenciaDeNpc` de producao (a do corpo de foto da `--diagraio`), com o
	/// cabelo e a cor trocados quando pedidos. Sem cerebro: nao anda. Apresentado a zona pelo `TrocarAparencias` de producao, que manda as
	/// marcas -- o bit do cabelo de velho incluso. Devolve o id, ou zero sem o robo.
	/// </summary>
	internal int PalcoVelhice_Forjar(int idDono, Vec2 desloc, string nome, string raca, int idade, string? cabelo, Rgb? cor)
	{
		if (!_players.TryGetValue(idDono, out ServerPlayer? dono)) return 0;
		int id = PalcoVelhice_IdBase + PalcoVelhice_Forjados++;

		var f = new Fighter
		{
			Name = nome, Race = raca, BP = 5000,
			physoff = 5, physdef = 5, technique = 5, kioff = 5, kidef = 5,
			kiskill = 5, speed = 5, magiskill = 5, Idade = idade,
			maxstamina = 100, stamina = 100,
		};
		f.Statify();
		f.PowerLevel();
		f.Ki = f.MaxKi;
		f.Class = "Normal";

		Appearance ap = AparenciaDeNpc(new MoldeDeNpc { Id = "bancada_dvelhice", Racas = [raca], Classe = "Normal" }, raca, "Male", (ulong)id);
		if (cabelo != null) ap.Cabelo = cabelo;
		if (cor is { } c) ap.CorCabelo = c;

		var p = new ServerPlayer
		{
			Id = id,
			Peer = null,
			Name = nome,
			Race = raca,
			Genero = "Male",
			Idade = idade,
			Zone = dono.Zone,
			Pos = PontoLivreDe(dono.Zone, dono.Pos + desloc),
			Conta = "bancada_dvelhice_palco",
			Slot = 0,
			LastInputMs = NowMs(),
			Ficha = f,
			Livro = new SkillBook(),
			Cerebro = null,
			Visual = ap,
		};
		PorNoMundo(p);
		p.Ficha.Tick(agoraMs: NowMs());
		TrocarAparencias(p);
		PalcoVelhice_Nascidos.Add(id);
		return id;
	}

	/// <summary>
	/// A IDADE NOVA DE UM CORPO FORJADO, nos dois campos, e a zona o ve de novo. O gancho de producao (`AIdadeMudou`) so reapresenta
	/// JOGADOR (`ReapresentarOCorpo`), e este corpo nao tem tela: quem o reapresenta e o palco, pelo mesmo `ReapresentarAparencia`. O que se
	/// mede com ele e o bit do pacote e o boneco do cliente, e nao o relogio. Falso se o id nao e de um corpo deste palco.
	/// </summary>
	internal bool PalcoVelhice_IdadeDoForjado(int id, int idade)
	{
		if (!PalcoVelhice_Nascidos.Contains(id) || !_players.TryGetValue(id, out ServerPlayer? pl)) return false;
		pl.Idade = idade;
		pl.Ficha.Idade = idade;
		ReapresentarAparencia(pl);
		return true;
	}

	/// <summary>
	/// O ROBO MORRE (ou revive) SEM A VIAGEM: o relogio da morte trancado (`long.MaxValue`, como o morto do Outro Mundo) e a etapa de cadaver
	/// vencida, e ele fica de pe onde esta -- o que o robo mede e a ficha do morto na aba Stats, nao a morte. Reviver passa pelo
	/// `Combate.Reviver` de producao. Falso sem o corpo.
	/// </summary>
	internal bool PalcoVelhice_Morto(int id, bool morto)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return false;
		if (morto)
		{
			pl.Ficha.dead = true;
			pl.MorteJaViajou = true;
			pl.RelogioDaMorte = long.MaxValue;
		}
		else
		{
			pl.Combate.Reviver();
			pl.MorteJaViajou = false;
			pl.RelogioDaMorte = 0;
		}
		MandarFicha(pl);
		return true;
	}

	/// <summary>
	/// (2026-12-06, o pedido 304) UM CORPO FORJADO NUMA FORMA, pelo `EntrarNaForma` de producao, sem a cena (o anuncio vai a zona e o cliente
	/// veste a forma no boneco alheio): o Saiyajin da sobrancelha na cor do cabelo (SSJ) e na da pele (SSJ3). Falso se o id nao e de um corpo
	/// deste palco, se a forma nao existe ou se ele nao ficou nela.
	/// </summary>
	internal bool PalcoVelhice_Forma(int id, string forma)
	{
		if (!PalcoVelhice_Nascidos.Contains(id) || !_players.TryGetValue(id, out ServerPlayer? pl)
			|| Jandirus.Core.Forms.Catalogo.Def(forma) is not { } d) return false;
		// O TANQUE DE QUEM FICA NA FORMA: o dreno e em PONTOS de Ki (`Catalogo.PontosDeDrenoPorSegundo`, os de quem tem o BP em que a forma
		// libera) e o tanque de fabrica do forjado (`baseKi` 100) acabava em menos de um segundo -- o servidor o devolvia a base ("o Ki acaba
		// e a forma se desfaz") antes de a bancada medir o boneco
		pl.Ficha.baseKi = Math.Max(pl.Ficha.baseKi, 5_000_000_000);
		pl.Ficha.Statify();
		pl.Ficha.Ki = pl.Ficha.MaxKi;
		// (a volta a base pela porta de quem cai da forma -- o `Reverter` do Ki zerado e do nocaute)
		if (d.Id == Jandirus.Core.Forms.Catalogo.IdBase) Reverter(pl, "");
		else EntrarNaForma(pl, d, semCena: true);
		return pl.Forma.Atual == d.Id;
	}

	/// <summary>Tira do mundo os corpos que este palco forjou.</summary>
	internal void PalcoVelhice_Limpar()
	{
		foreach (int id in PalcoVelhice_Nascidos)
			if (_players.TryGetValue(id, out ServerPlayer? p)) RemoverNpc(p);
		PalcoVelhice_Nascidos.Clear();
	}
}
