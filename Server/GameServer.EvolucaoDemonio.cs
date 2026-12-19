using Jandirus.Core.Forms;
using Jandirus.Core.Races;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	private static void ExcluirEvolucaoNaCriacao(Jandirus.Core.Appearance.Appearance visual)
	{
		if (!EvolucaoDemonio.EhCorpoEvoluido(visual.Corpo)) return;
		visual.Corpo = 0;
		visual.CorJanemba = visual.CorJanemba2 = null;
	}

	// (2026-12-16, o pedido 403) Race ou Parent_Race e DemonForm1.dmi. O indice 3 de outra raca nao e o mesmo corpo.
	private bool CorpoInicialDoDemonio(ServerPlayer pl) =>
		(pl.Ficha.Race == "Demon" || pl.Ficha.ParentRace == "Demon")
		&& !pl.Ficha.demon_evolved && pl.Visual.Corpo == EvolucaoDemonio.CorpoInicial
		&& pl.Papel == null && pl.DonoDoCorpoLargado == 0 && !pl.PersonagemConsumido
		&& pl.PossuidoPor == 0 && DisfarceDe(pl) == null && pl.LookDoMajin == null
		&& pl.LookDeFusao == null && !OcupadoPorFusao(pl.Id)
		&& _visual?.CorpoSprite(pl.Visual, pl.Race, pl.Genero) == EvolucaoDemonio.FolhaInicial;

	private void ConferirEvolucaoDoDemonio(ServerPlayer pl)
	{
		var f = pl.Ficha;
		if (f.demon_can_evolve || !(f.BP >= EvolucaoDemonio.BpMinimo) || !EhJogador(pl) || !CorpoInicialDoDemonio(pl)) return;
		f.demon_can_evolve = true;
		Persistir(pl);
		Avisar(pl, EvolucaoDemonio.AvisoDeLiberacao);
	}

	private bool PodeEvoluirDemonio(ServerPlayer pl) =>
		pl.Ficha.demon_can_evolve && pl.CorpoAoEvoluir == 0 && CorpoInicialDoDemonio(pl);

	// (2026-12-18, o pedido 430) Os demais indices so sao validos em personagens que ja evoluiram nas versoes anteriores.
	private void IniciarEvolucaoDoDemonio(ServerPlayer pl, int corpo)
	{
		if (!EhJogador(pl) || !PodeEvoluirDemonio(pl) || corpo != EvolucaoDemonio.PrimeiroCorpo)
		{
			Avisar(pl, "Você não pode evoluir neste corpo.");
			return;
		}
		if (!pl.Forma.NaBase || pl.Oozaru != FormaOozaru.Nao || pl.Deitado || pl.Ficha.train || pl.Ficha.med
			|| NaMente(pl) || EstaPilotando(pl.Id) || RecusaOComandoDeCorpo(pl) || !PodeMexerOCorpo(pl))
		{
			Avisar(pl, "Volte à forma base e espere até poder se mover para evoluir.");
			return;
		}

		pl.CorpoAoEvoluir = corpo;
		pl.MortoAoEvoluir = pl.Ficha.dead;
		pl.CenaSegundos = pl.FormaSegundos = Cinematicas.EvolucaoDoDemon.SegundosPreso;
		pl.CenaAvisada = false;
		pl.Moving = false;
		pl.Facing = Facing.South;
		AnunciarCenaDoDemonio(pl, cancelada: false);
		NarrarEvolucaoDoDemonio(pl, "* uma aura negra envolve o corpo. Algo monstruoso começa a despertar...");
	}

	// (2026-12-16, o pedido 403) O tema de transformacao e da zona. A narracao e do view(src) do DM.
	private void AnunciarCenaDoDemonio(ServerPlayer pl, bool cancelada)
	{
		var w = Protocol.Begin(Protocol.S2C.CenaDoDemon);
		w.Put(pl.Id);
		w.Put(cancelada);
		foreach (ServerPlayer o in ZoneList(pl.Zone.Hash))
			o.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	private void NarrarEvolucaoDoDemonio(ServerPlayer pl, string texto)
	{
		float raio2 = RaioDeTestemunha * RaioDeTestemunha;
		foreach (ServerPlayer o in ZoneList(pl.Zone.Hash))
			if (o.Peer != null && (o == pl || (o.Pos - pl.Pos).LengthSquared <= raio2)) Avisar(o, texto);
	}

	private void InterromperEvolucaoDoDemonio(ServerPlayer pl)
	{
		pl.CorpoAoEvoluir = 0;
		if (pl.CenaSegundos <= pl.FormaSegundos) pl.CenaSegundos = 0;
		pl.FormaSegundos = 0;
		AnunciarCenaDoDemonio(pl, cancelada: true);
		Avisar(pl, "A evolução foi interrompida. Nenhuma mudança foi aplicada.");
	}

	private void ConcluirEvolucaoDoDemonio(ServerPlayer pl)
	{
		int corpo = pl.CorpoAoEvoluir;
		pl.CorpoAoEvoluir = 0;
		if (!EhJogador(pl) || !PodeEvoluirDemonio(pl) || corpo != EvolucaoDemonio.PrimeiroCorpo
			|| !pl.Forma.NaBase || pl.Oozaru != FormaOozaru.Nao || pl.Deitado)
		{
			InterromperEvolucaoDoDemonio(pl);
			return;
		}

		// (2026-12-16, o pedido 403) O save gravado aqui ja contem o corpo, o BP e as duas marcas juntos.
		pl.Ficha.demon_can_evolve = false;
		pl.Ficha.demon_evolved = true;
		pl.Visual.Corpo = corpo;
		pl.Ficha.BP += EvolucaoDemonio.Ganho;
		AplicarForma(pl);   // (2026-12-16, o pedido 403) Recalcula o BP expresso e a Ascensao, mantendo a proporcao de Ki.
		pl.SigAtributos = "";
		Persistir(pl);
		ReapresentarAparencia(pl);
		Avisar(pl, "Sua evolução está completa. Você assumiu sua forma definitiva.");
		NarrarEvolucaoDoDemonio(pl, "* a poeira baixa e revela uma nova forma monstruosa!");
	}
}
