using Jandirus.Core.Appearance;
using Jandirus.Core.Npc;
using Jandirus.Core.Skills;
using Jandirus.Core.Stats;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// AS PORTAS DE PALCO DO ROBO `--diagcapa` (2026-12-05, o pedido 289) -- ver `Client/RoboDaCapa.cs`. O robo e o servidor rodam no mesmo
/// processo (`--host`). NADA DAQUI DECIDE REGRA: o palco so veste a capa (no robo e num corpo alheio forjado), da ao corpo alheio as duas
/// chaves da tecla C e o poe sentado. Quem acende a aura de carga e o `Carregar` de producao (a porta da tecla C), e quem leva o bit ao
/// boneco e o snapshot -- e isso que o robo mede.
/// </summary>
public sealed partial class GameServer
{
	/// <summary>Faixa de ids dos corpos forjados por este palco -- longe do `_nextId` e das outras bancadas (98.560 da velhice, 91.200 da foto).</summary>
	private const int PalcoCapa_IdBase = 98_920;

	private int PalcoCapa_Forjados;

	/// <summary>Os corpos que este palco pos no mundo, pro <see cref="PalcoCapa_Limpar"/> recolher.</summary>
	private readonly List<int> PalcoCapa_Nascidos = [];

	/// <summary>A roupa de cada corpo que o palco vestiu (o robo), pro <see cref="PalcoCapa_Limpar"/> devolver.</summary>
	private readonly Dictionary<int, List<PecaDeRoupa>> PalcoCapa_RoupaDeAntes = [];

	/// <summary>
	/// VESTE SO A CAPA num corpo que ja esta no mundo (o do robo), e a zona o ve de novo pelo `ReapresentarAparencia` de producao (o mesmo
	/// pacote que a mochila manda ao vestir). A roupa de antes fica guardada pro <see cref="PalcoCapa_Limpar"/>. Falso sem o corpo.
	/// </summary>
	internal bool PalcoCapa_Vestir(int id, string capa)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return false;
		PalcoCapa_RoupaDeAntes.TryAdd(id, [.. pl.Visual.Roupa]);
		pl.Visual.Roupa = [new PecaDeRoupa(capa)];
		ReapresentarAparencia(pl);
		return true;
	}

	/// <summary>
	/// UM CORPO ALHEIO ao lado do robo, vestido SO com a capa: Humano, aparencia de producao (`AparenciaDeNpc`, a do corpo de foto da
	/// `--diagvelhice`) com a roupa trocada, sem cerebro (nao anda). Com as duas chaves da tecla C direto no campo, como o vizinho da
	/// `--diagvizinho` (`MontarVizinhoDeBancada`): o Ki Unlocked (`MeditateGivesKiRegen`) e o Ki Control (`canPower` -- a aura), o tanque
	/// pela metade (longe do excesso, que acende a chama sem o C) e o folego cheio. Devolve o id, ou zero sem o robo.
	/// </summary>
	internal int PalcoCapa_Forjar(int idDono, Vec2 desloc, string capa)
	{
		if (!_players.TryGetValue(idDono, out ServerPlayer? dono)) return 0;
		int id = PalcoCapa_IdBase + PalcoCapa_Forjados++;

		var f = new Fighter
		{
			Name = "Encapado", Race = "Human", BP = 5000,
			physoff = 5, physdef = 5, technique = 5, kioff = 5, kidef = 5,
			kiskill = 5, speed = 5, magiskill = 5, Idade = 25,
			maxstamina = 100, stamina = 100,
		};
		f.Statify();
		f.PowerLevel();
		f.Class = "Normal";
		f.MeditateGivesKiRegen = 1;
		f.canPower = 1;
		f.Ki = f.MaxKi * 0.5;

		Appearance ap = AparenciaDeNpc(new MoldeDeNpc { Id = "bancada_dcapa", Racas = ["Human"], Classe = "Normal" }, "Human", "Male", (ulong)id);
		ap.Roupa = [new PecaDeRoupa(capa)];

		var p = new ServerPlayer
		{
			Id = id,
			Peer = null,
			Name = "Encapado",
			Race = "Human",
			Genero = "Male",
			Idade = 25,
			Zone = dono.Zone,
			Pos = PontoLivreDe(dono.Zone, dono.Pos + desloc),
			Conta = "bancada_dcapa_palco",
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
		PalcoCapa_Nascidos.Add(id);
		return id;
	}

	/// <summary>
	/// O CORPO FORJADO APERTA (ou solta) O C, pela porta do jogador (`Carregar`): com o Ki Control ela acende a `AuraDaCarga`, que o
	/// snapshot leva no bit `Carregando`. O folego volta ao cheio antes (a carga para "sem folego"). Devolve a aura como o servidor a deixou.
	/// </summary>
	internal bool PalcoCapa_Carregar(int id, bool ligado)
	{
		if (!PalcoCapa_Nascidos.Contains(id) || !_players.TryGetValue(id, out ServerPlayer? pl)) return false;
		pl.Ficha.stamina = pl.Ficha.maxstamina;
		Carregar(pl, ligado);
		return pl.AuraDaCarga;
	}

	/// <summary>
	/// O CORPO FORJADO SENTA (ou levanta): o campo que o `ServerPlayer.Pose` le (`Ficha.med` -> `Pose.Meditando`). Direto no campo, e nao
	/// pelo `DefinirAtividade`: a ancora da meditacao e do jogador que pede, e este corpo nao pede nada. Falso sem o corpo.
	/// </summary>
	internal bool PalcoCapa_Meditar(int id, bool ligado)
	{
		if (!PalcoCapa_Nascidos.Contains(id) || !_players.TryGetValue(id, out ServerPlayer? pl)) return false;
		pl.Ficha.med = ligado;
		return true;
	}

	/// <summary>O que o servidor diz de um corpo AGORA -- a tecla C, a aura dela (o bit `Carregando`), sentado, caido. Nulo sem o corpo.</summary>
	internal (bool Carregando, bool Aura, bool Sentado, bool Caido)? PalcoCapa_Estado(int id) =>
		_players.TryGetValue(id, out ServerPlayer? pl) ? (pl.Carregando, pl.AuraDaCarga, pl.Ficha.med, pl.Ficha.KO) : null;

	/// <summary>Solta o C dos forjados, tira-os do mundo e devolve a roupa de antes a quem o palco vestiu.</summary>
	internal void PalcoCapa_Limpar()
	{
		foreach (int id in PalcoCapa_Nascidos)
			if (_players.TryGetValue(id, out ServerPlayer? p))
			{
				PararCarga(p);
				RemoverNpc(p);
			}
		PalcoCapa_Nascidos.Clear();

		foreach ((int id, List<PecaDeRoupa> roupa) in PalcoCapa_RoupaDeAntes)
			if (_players.TryGetValue(id, out ServerPlayer? pl))
			{
				pl.Visual.Roupa = roupa;
				ReapresentarAparencia(pl);
			}
		PalcoCapa_RoupaDeAntes.Clear();
	}
}
