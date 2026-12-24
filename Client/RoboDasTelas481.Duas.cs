#if DEBUG
using Godot;
using Jandirus.Core.World;
using Jandirus.Server;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

// (2026-12-23, o pedido 481) DOIS JOGOS ligados pela rede. O `a` hospeda e faz tudo pelas teclas dele: golpes, guarda e C; depois leva um arremesso e um
// nocaute. O `b` entra como outro jogador, so olha o corpo do `a` e anota cada pose que a tela DELE desenha. Cada um escreve a sua lista no log, e o
// `duas481.py` compara as duas golpe por golpe. Com um processo so, as duas telas seriam a mesma memoria.
internal partial class RoboDasTelas481
{
	/// <summary>Vazio = o percurso de um jogo so. `a` = quem luta, `b` = quem olha.</summary>
	internal string Papel = "";

	private async Tarefa QuemLuta()
	{
		bool pronto = await Ate(() => GameClient.Instance is { Connected: true, LocalId: > 0 } && GameServer.Instance != null && VistosDeGente.Catalogo != null
			&& World.Instancia?.PosicaoLocal != null && Aquecimento.Terminou && TelaDeCarregamento.Instancia?.NoAr != true, 90);
		Prova(pronto, "D1 o host entrou no mundo");
		if (!pronto) return;
		var srv = GameServer.Instance!;
		int eu = GameClient.Instance!.LocalId, outro = 0;
		GD.Print($"[telas481] HOST {eu}");
		bool veio = await Ate(() => (outro = srv.Palco481_Visitante(eu)) != 0, 90);
		Prova(veio, $"D2 o segundo jogador entrou pela rede: corpo {outro}");
		if (!veio || srv.Palco481_Chao(eu, 11) is not { } chao) return;
		srv.EmbateDeFoto_CeuLimpo(eu);
		srv.Palco481_Por(eu, new Vec2(chao.X + 3 * T, chao.Y), Facing.South);
		srv.Palco481_Trazer(eu, outro, new Vec2(chao.X + 6 * T, chao.Y));
		await Ate(() => Folha(outro).Length > 0, 20);
		await Segundos(6);   // o mapa do visitante
		string soco = Teclas.NomeNoMotor("attack"), guarda = Teclas.NomeNoMotor("guard"), carga = Teclas.NomeNoMotor("transformar");
		var meus = new List<string>();
		for (int k = 0; k < 12 || k < 40 && meus.Distinct().Count(m => m.Length > 0) < 4; k++)   // em 12 sorteios, um dos quatro falta 3 vezes em 100
		{
			string meu = "";
			Input.ActionPress(soco);
			await Ate(() => (meu = Familia(Pose(eu))).Length > 0, 1);
			Input.ActionRelease(soco);
			meus.Add(meu);
			await Ate(() => Familia(Pose(eu)).Length == 0, 1.2);
			await Segundos(0.5);
		}
		srv.Palco481_SabeReunir(eu);
		foreach (string tecla in new[] { guarda, carga })
		{
			Input.ActionPress(tecla);
			await Segundos(1.5);
			Prova(Pose(eu) == (tecla == guarda ? "block_south" : "powerup_south"), $"D3b a tecla {tecla} no meu corpo: {Pose(eu)}");
			Input.ActionRelease(tecla);
			await Segundos(1.2);
		}
		srv.Palco481_Arremesso(eu, new Vec2(1, 0), 6);
		await Segundos(2.5);
		srv.Palco481_Nocaute(eu);
		await Segundos(2);
		srv.Palco481_Arremesso(eu, new Vec2(-1, 0), 6);   // e o desmaiado que leva outro golpe voa, e so deita no pouso
		await Segundos(3);
		GD.Print("[telas481] LISTA " + string.Join(',', meus));
		Prova(meus.All(m => m.Length > 0) && meus.Distinct().Count() == 4, "D3 os golpes da tecla: " + string.Join(' ', meus));
	}

	private async Tarefa QuemOlha(int outro)
	{
		bool entrei = await Ate(() => GameClient.Instance is { Connected: true, LocalId: > 0 } && World.Instancia?.PosicaoLocal != null, 90);
		Prova(entrei && GameClient.Instance!.LocalId != outro, $"D4 entrei como outro jogador: corpo {GameClient.Instance?.LocalId}");
		bool vi = await Ate(() => Folha(outro).Length > 0 && TelaDeCarregamento.Instancia?.NoAr != true, 60);
		Prova(vi, $"D5 a minha tela desenha o corpo do outro: {Folha(outro)}");
		if (!vi) return;
		var poses = new List<string>();
		var fotos = new Dictionary<string, Image>();
		string antes = "";
		ulong quieto = 0, limite = Time.GetTicksMsec() + 80_000;
		Vector2 onde = Vector2.Zero;
		int deitadoAndando = 0;
		while (Time.GetTicksMsec() < limite)
		{
			await Quadros(1);
			if (World.Instancia!.CorpoDeTeste(outro) is not { } node) continue;
			string agora = Pose(outro), familia = agora.Split('_')[0];
			if (agora.StartsWith("ko") && node.Position.DistanceTo(onde) >= 1.5f) deitadoAndando++;
			onde = node.Position;
			if (agora != antes)
			{
				poses.Add(antes = agora);
				if (familia is not ("default" or "walk") && !fotos.ContainsKey(familia))
				{
					await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
					fotos[familia] = GetViewport().GetTexture().GetImage();
				}
			}
			bool acabou = poses.Count(p => p.StartsWith("ko")) >= 2 && agora.StartsWith("ko");
			if (!acabou) quieto = 0;
			else if (quieto == 0) quieto = Time.GetTicksMsec();
			else if (Time.GetTicksMsec() - quieto > 1500) break;
		}
		GD.Print("[telas481] LISTA " + string.Join(',', poses));
		GD.Print($"[telas481] DEITADO ANDANDO {deitadoAndando}");
		foreach (var (nome, imagem) in fotos) { imagem.SavePng($"user://telas481-60-outra-tela-{nome}.png"); _fotos++; }
		Prova(fotos.Count >= 7, $"D6 fotografei na outra tela: {string.Join(' ', fotos.Keys)}");
	}
}
#endif
