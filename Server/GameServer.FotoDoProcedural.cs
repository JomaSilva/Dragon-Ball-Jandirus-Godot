using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// O PALCO DA `--fotoprocedural` (ver `Client/RoboDeFotoDoProcedural.cs`): as duas maos que o robo de tela
/// precisa do lado do servidor. Nenhuma regra mora aqui.
/// </summary>
public partial class GameServer
{
	// (2026-12-16, o pedido 402) So para --fotoplanetas. A descoberta da foto nao vai para o save.
	internal Action? VampaDeFoto_Pousar(int id, out int chefe)
	{
		chefe = 0;
		var p = Sistemas.Vampa;
		if (!_players.TryGetValue(id, out var pl) || MundoDaZona(Espaco.ZonaDe(p), p) is not { } mundo) return null;
		var zona = pl.Zone;
		var pos = pl.Pos;
		var registros = _batismos.Todos.ToList();
		bool memoria = BatismosSoNaMemoriaDeTeste;
		double gravidade = CravarMaestriaDeGravidadeDeTeste(id, mundo.Ficha.Gravidade + 20);
		BatismosSoNaMemoriaDeTeste = true;
		ServerPlayer? modelo = null;
		void Voltar()
		{
			if (modelo != null)
			{
				PalcoGosma_SemCerebro(modelo.Id, false);
				RemoverNpc(modelo);
			}
			_batismos.Substituir(registros);
			BatismosSoNaMemoriaDeTeste = memoria;
			CravarMaestriaDeGravidadeDeTeste(id, gravidade);
			MoveToZone(id, zona, pos);
		}
		if (_players.Values.Any(EhOBrolyDeVampa) || !PousarEmProcedural(pl, p)) return Voltar;
		AcordarBroly();
		modelo = _players.Values.FirstOrDefault(EhOBrolyDeVampa);
		if (modelo == null || !modelo.Zone.Equals(pl.Zone) || !modelo.Forma.NaBase) return Voltar;
		chefe = modelo.Id;
		PalcoGosma_SemCerebro(chefe, true);
		// A clareira da chegada garante chao e linha de vista. O fotografo fica um passo ao sul.
		CravarPosicao(modelo, mundo.Chegada);
		CravarPosicao(pl, mundo.Colisao.PontoLivrePerto(mundo.Chegada + new Vec2(0, ZoneCollision.TileSize)));
		modelo.Facing = Facing.South;
		CravarMeioDiaDaVariedade(id);
		return Voltar;
	}

	// Mesmo caminho de um mundo recarregado na ultima fase, sem a cena da transicao nem gravacao da fase.
	internal string? VampaDeFoto_UltimaForma(int id)
	{
		if (!_players.TryGetValue(id, out var b) || !EhOBrolyDeVampa(b) || b.Papel is not { } papel) return null;
		papel.Estagio = papel.Molde.Estagios.Length - 1;
		EntrarNoDegrau(b, 0, anunciar: false);
		SincronizarFormas(b);
		return b.Forma.Atual == "legendary" ? papel.Degrau?.Nome : null;
	}

	/// <summary>
	/// POUSA O CORPO NUM MUNDO SORTEADO DADO PELA SEED DELE, pelo `PousarEmProcedural` de producao. Devolve
	/// falso enquanto o mundo ainda esta nascendo (a geracao e fora do tique): quem chama pede de novo.
	///
	/// O MUNDO NAO PRECISA SER DESTE UNIVERSO, e e por isso que isto e um palco e nao o pouso de sempre: a
	/// bancada fotografa o "antes" e o "depois" no MESMO mundo, e a seed do universo de uma pasta de saves
	/// vazia e sorteada a cada rodada. O corpo celeste e de mentira -- so serve pra a decolagem ter um lugar
	/// pra onde devolver o corpo, e ninguem decola numa foto.
	/// </summary>
	internal bool ProceduralDeFoto_Pousar(int id, string nome, ulong seed)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return false;
		if (pl.Zone.Equals(ZoneKey.Procedural(nome, seed))) return true;
		return PousarEmProcedural(pl, new PlanetaNoEspaco { Nome = nome, Seed = seed, Pos = pl.Pos, Raio = 150 });
	}

	/// <summary>Leva o corpo pro meio de uma celula da zona em que ele esta -- teleporte de palco, sem trocar de zona.</summary>
	internal void ProceduralDeFoto_Levar(int id, int cx, int cy)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return;
		const int t = ZoneCollision.TileSize;
		CravarPosicao(pl, new Vec2(cx * t + t / 2f, cy * t + t / 2f - MoveRules.FeetOffsetY), 2000);
	}
}
