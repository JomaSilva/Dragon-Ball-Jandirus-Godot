using System.Text.Json;
using System.Text.Json.Nodes;
using Godot;
using Jandirus.Core.Forms;
using Jandirus.Core.Races;
using Jandirus.Core.Stats;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// ============================ O TAMANHO DO CORPO E A IDADE DE ADULTO (`--tamanhoteste`, 2026-12-23, o pedido 482) ============================
/// O dono: *"todos q tiverem com o corpo [versao] kid/teen serao sempre de forma forcada (small), na criacao de personagem escolher o tamanho so
/// aplica ao ficar adulto [...] formas como lssj e ssj grade q deixa o personagem no [sprite] bulked mudam [seu] tamanho pra "large" so voltando ao
/// tamanho escolhido na criacao ao sair dessa forma [...] saiyajins 0-15, humanos 0-18, namek 0-3, majins nunca [...] bio androides sao o mesmo
/// q majin, somente os cell jr, makyo sempre small entao nem escolha de tamanho tem"*.
///
/// As tabelas daqui sao escritas a mao, nunca lidas da producao. O jogador das familias J entra pela porta, com a ficha da criacao.
///
///     Godot --headless --path . --server --port 9702 --tamanhoteste
/// ==============================================================================================================================================
/// </summary>
public sealed partial class GameServer
{
	private int _ok482, _falhas482;
	private bool _rodou482;
	private static readonly string[] Contas482 = ["bancada_tam_a", "bancada_tam_b"];

	private void Afirmar482(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _ok482++; GD.Print($"[tamanho]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _falhas482++; GD.PrintErr($"[tamanho]   FALHA {nome}   [{detalhe}]"); }
	}

	/// <summary>Os seis numeros em que o tamanho mexe, ja prontos.</summary>
	private static double[] Seis482(Fighter f) => [f.Rspeed, f.Rkioff, f.Rphysoff, f.Rphysdef, f.Rkidef, f.KIregen];

	private static bool Iguais482(double[] a, double[] b, double folga = 1e-9) =>
		a.Zip(b).All(x => Math.Abs(x.First - x.Second) <= folga * Math.Max(1, Math.Abs(x.Second)));

	private static string Escrito482(double[] n) => string.Join(" ", n.Select(x => x.ToString("0.####")));

	/// <summary>O que a fusao e o transe mexem numa ficha e tem de voltar a ela.</summary>
	private static double[] Cru482(Fighter f) => [f.BP, f.FuseBuff, f.physoff, f.physdef, f.kioff, f.kidef, f.speed, f.technique];

	/// <summary>Um lutador nascido neste tamanho pela porta de producao (`AplicarPorte`), e com uma skill que multiplica os mods depois.</summary>
	private static Fighter Lutador482(string porte, double skill = 1)
	{
		var f = new Fighter { Race = "Human", BP = 1000, Idade = 30, physoff = 7, physdef = 6, kioff = 5, kidef = 8, speed = 9, technique = 4 };
		AplicarPorte(f, porte);
		f.physoffMod *= skill; f.physdefMod *= skill; f.kioffMod *= skill; f.kidefMod *= skill; f.speedMod *= skill;
		f.kiregenMod += skill - 1;
		f.Statify();
		return f;
	}

	/// <summary>O `S2C.PeerLook` lido como o cliente o le: o tamanho escolhido, o bit do corpo jovem, o tipo da fusao e os bytes sem leitor.</summary>
	private (Tamanho Escolhido, bool Jovem, int Fusao, int Sobra) Look482(ServerPlayer p)
	{
		var fio = new NetDataReader(PacoteDeAparencia(p).CopyData());
		fio.GetByte();
		fio.GetInt(); fio.GetString(Protocol.MaxNomeNoFio); fio.GetString(24); fio.GetString(8);
		fio.GetAppearance();
		byte fusao = fio.GetByte();
		fio.GetByte(); fio.GetString(120);
		byte marcas2 = fio.GetByte();
		return ((Tamanho)(fusao >> 2 & 3), (marcas2 & 32) != 0, fusao & 3, fio.AvailableBytes);
	}

	public void RodarBancadaDoTamanho(int porta)
	{
		if (_rodou482) return;
		_rodou482 = true;
		_ok482 = _falhas482 = 0;
		GD.Print($"[tamanho] ================ O TAMANHO DO CORPO E A IDADE DE ADULTO (o pedido 482, porta {porta}) ================");
		const Tamanho M = Tamanho.Medio, P = Tamanho.Pequeno, G = Tamanho.Grande;
		var corpos = new List<ServerPlayer>();
		long relogioAntes = AdiantoDaIdadeDeTeste;

		// UM CORPO DE BANCADA: nasce pela fabrica da `--idadecopiasteste`, com o tamanho posto pela porta de producao
		ServerPlayer Corpo(string raca, int idade, string porte, int corpo = 0)
		{
			ServerPlayer p = ForjarDonoIc($"Tm {raca} {corpos.Count}", raca, idade, morto: false);
			p.Porte = porte;
			p.Visual.Corpo = corpo;
			AplicarPorte(p.Ficha, porte);
			p.Ficha.Statify();
			corpos.Add(p);
			return p;
		}
		ServerPlayer Guardar(ServerPlayer p) { corpos.Add(p); return p; }
		void Forma(ServerPlayer p, string id) { p.Forma.Atual = id; AplicarForma(p); }
		static string Agora(ServerPlayer p) => $"{p.Ficha.tamanhoDeAgora?.ToString() ?? "(nulo)"}, escolhido {p.Ficha.tamanhoNosMods}";

		try
		{
			// ============================================================ I) as idades
			GD.Print("[tamanho] -- I) a idade de adulto de cada raca --");
			(string Raca, int Adulto)[] tabela =
			[
				("Saiyan", 15), ("Halfbreed", 15), ("Human", 18), ("Namekian", 3), ("Majin", 0), ("BioAndroid", 0), ("Android", 0), ("Frost Demon", 0),
				("Saibaman", 0), ("Makyo", 0), ("Demigod", 18), ("Tsujin", 18), ("Heran", 18), ("Shapeshifter", 18), ("Meta", 18), ("Yardrat", 18),
				("Alien", 18), ("Arlian", 18), ("Kanassa", 18), ("Gray", 18), ("Kai", 18), ("Demon", 18), ("SpiritDoll", 18),
			];
			foreach ((string raca, int adulto) in tabela)
				Afirmar482($"(I1) {raca}: " + (adulto == 0 ? "a idade nunca muda o corpo" : $"jovem ate completar {adulto} anos"),
					adulto == 0 ? !Envelhecimento.CorpoJovem(raca, 0) && !Envelhecimento.CorpoJovem(raca, 1)
						: Envelhecimento.CorpoJovem(raca, 0) && Envelhecimento.CorpoJovem(raca, adulto - 1) && !Envelhecimento.CorpoJovem(raca, adulto));
			string[] semLinha = [.. CharacterDraft.Planetas.SelectMany(CharacterDraft.RacasDoPlaneta).Append("Halfbreed").Distinct()
				.Where(r => tabela.All(t => t.Raca != r))];
			Afirmar482("(I2) toda raca da criacao tem a sua linha nesta tabela", semLinha.Length == 0, string.Join(", ", semLinha));
			Afirmar482("(I3) O BICHO E A MAQUINA nao sao criancas, qualquer que seja a idade escrita neles",
				!Envelhecimento.CorpoJovem("Animal", 1) && !Envelhecimento.CorpoJovem("Interceptor", 1));
			Afirmar482("(I4) a idade pra ter filho continua 18 em toda raca (o pedido 355): o Saiyajin de 15 e adulto no corpo e nao tem filho",
				Filhos.IdadeMinimaParaFilhos == 18);
			Afirmar482("(I5) SO O MAKYO nao escolhe tamanho na criacao",
				CharacterDraft.Planetas.SelectMany(CharacterDraft.RacasDoPlaneta).Distinct().Where(r => !CharacterDraft.EscolheTamanho(r)).SequenceEqual(["Makyo"]));

			Afirmar482("(I6) a idade a que se volta: \"a 1 ano\", \"aos 25 anos\"",
				Envelhecimento.AosAnos(1) == "a 1 ano" && Envelhecimento.AosAnos(25) == "aos 25 anos");

			// ============================================================ R) a regra
			GD.Print("[tamanho] -- R) que tamanho o corpo tem --");
			string[] incham = ["grade3", "c_type", "legendary", "primal_c_type", "primal_legendary", "primal_legendary2", "primal_legendary3"];
			string[] doCatalogo = [.. Catalogo.Todas.Where(f => Catalogo.CorpoAVista(f) == CorpoDeForma.Musculoso).Select(f => f.Id)];
			Afirmar482("(R1) AS FORMAS QUE INCHAM O CORPO sao as sete do Grade 3 e do Legendary -- o Grade 2 usa o corpo do SSJ1",
				incham.Order().SequenceEqual(doCatalogo.Order()), string.Join(", ", doCatalogo));
			bool regra = true;
			foreach (Tamanho t in new[] { M, P, G })
				regra &= Tamanhos.DoCorpo(t, false, null, CorpoDeForma.Nenhum) == t && Tamanhos.DoCorpo(t, true, null, CorpoDeForma.Nenhum) == P
					&& Tamanhos.DoCorpo(t, false, null, CorpoDeForma.Musculoso) == G && Tamanhos.DoCorpo(t, true, null, CorpoDeForma.Musculoso) == P
					&& Tamanhos.DoCorpo(t, true, null, CorpoDeForma.Ssj4) == t && Tamanhos.DoCorpo(t, false, null, CorpoDeForma.MajinPuro) == P;
			Afirmar482("(R2) o adulto tem o tamanho escolhido, a crianca e pequena (inchada tambem), a forma inchada e grande, o SSJ4 e adulto, a Forma Pura e crianca",
				regra);
			Afirmar482("(R3) os nomes do save e da criacao vao e voltam, e o vazio e o Medium",
				CharacterDraft.Portes.All(x => Tamanhos.Porte(Tamanhos.Da(x)) == x) && Tamanhos.Da("") == M && Tamanhos.Da(null) == M);
			Afirmar482("(R4) na tela o Small e um pouco menor que o Medium, e o Large um pouco maior: ate um decimo",
				Tamanhos.Escala(M) == 1 && Tamanhos.Escala(P) is > 0.88f and < 0.95f && Tamanhos.Escala(G) is > 1.05f and < 1.12f,
				$"{Tamanhos.Escala(P)} | {Tamanhos.Escala(G)}");

			// ============================================================ N) os numeros
			GD.Print("[tamanho] -- N) os atributos em cada tamanho --");
			foreach (double skill in new[] { 1.0, 1.25 })
				foreach (string nasceu in CharacterDraft.Portes)
					foreach (string fica in CharacterDraft.Portes)
					{
						Fighter f = Lutador482(nasceu, skill), igual = Lutador482(fica, skill);
						double[] antes = Seis482(f);
						f.tamanhoDeAgora = Tamanhos.Da(fica);
						f.Statify();
						double[] agora = Seis482(f);
						f.tamanhoDeAgora = Tamanhos.Da(nasceu);
						f.Statify();
						string com = skill > 1 ? ", com a skill que multiplica os mods" : "";
						Afirmar482($"(N1) quem nasceu {nasceu} e esta {fica} tem os numeros de quem nasceu {fica}{com}; e a volta e exata",
							Iguais482(agora, Seis482(igual)) && antes.SequenceEqual(Seis482(f)), $"{Escrito482(agora)} | {Escrito482(Seis482(igual))}");
					}
			double[] medio = Seis482(Lutador482("Medium")), pequeno = Seis482(Lutador482("Small")), grande = Seis482(Lutador482("Large"));
			Afirmar482("(N2) o Small corre mais e bate mais de ki, e perde em forca e defesas; o Large bate e aguenta mais, e e mais lento",
				pequeno[0] > medio[0] && pequeno[1] > medio[1] && pequeno[2] < medio[2] && pequeno[3] < medio[3] && pequeno[5] > medio[5]
				&& grande[0] < medio[0] && grande[2] > medio[2] && grande[3] > medio[3], $"{Escrito482(pequeno)} | {Escrito482(medio)} | {Escrito482(grande)}");
			Fighter chefe = Lutador482("Medium");
			chefe.tamanhoDeAgora = P;
			chefe.FixarAtributos(31, 32, 33, 34, 35, 36, 37, 38);
			Afirmar482("(N3) O ATRIBUTO FIXADO (o chefe de saga) da o numero pedido em qualquer tamanho",
				Iguais482([chefe.Rphysoff, chefe.Rphysdef, chefe.Rkioff, chefe.Rkidef, chefe.Rspeed], [31, 32, 34, 35, 37], 1e-6),
				$"{chefe.Rphysoff:0.####} {chefe.Rphysdef:0.####} {chefe.Rkioff:0.####} {chefe.Rkidef:0.####} {chefe.Rspeed:0.####}");

			// ============================================================ F) as formas
			GD.Print("[tamanho] -- F) entrar e sair da forma --");
			ServerPlayer adulto1 = Corpo("Saiyan", 30, "Medium"), pequenino = Corpo("Saiyan", 30, "Small"), menino = Corpo("Saiyan", 10, "Large");
			TickFichas();
			double[] naBase = Seis482(adulto1.Ficha);
			Afirmar482("(F1) PRECONDICAO: o adulto esta no tamanho que escolheu, e o menino de 10 que escolheu Large esta pequeno",
				adulto1.Ficha.tamanhoDeAgora == M && pequenino.Ficha.tamanhoDeAgora == P && menino.Ficha.tamanhoDeAgora == P && menino.Ficha.tamanhoNosMods == G,
				$"{Agora(adulto1)} | {Agora(pequenino)} | {Agora(menino)}");
			foreach (string id in incham)
			{
				Forma(adulto1, id); Forma(pequenino, id); Forma(menino, id);
				Afirmar482($"(F2) {id}: o Medium e o Small ficam grandes na mesma hora, e o menino continua pequeno",
					adulto1.Ficha.tamanhoDeAgora == G && pequenino.Ficha.tamanhoDeAgora == G && menino.Ficha.tamanhoDeAgora == P,
					$"{Agora(adulto1)} | {Agora(pequenino)} | {Agora(menino)}");
			}
			Forma(adulto1, Catalogo.IdBase); Forma(pequenino, Catalogo.IdBase); Forma(menino, Catalogo.IdBase);
			Afirmar482("(F3) ao sair, cada um volta ao tamanho da criacao, com os mesmos numeros de antes",
				adulto1.Ficha.tamanhoDeAgora == M && pequenino.Ficha.tamanhoDeAgora == P && naBase.SequenceEqual(Seis482(adulto1.Ficha)),
				$"{Escrito482(naBase)} | {Escrito482(Seis482(adulto1.Ficha))}");
			foreach (string id in new[] { "ssj1", "grade2", "ssj2", "ssj3" })
			{
				Forma(adulto1, id);
				Afirmar482($"(F4) {id} nao muda o tamanho", adulto1.Ficha.tamanhoDeAgora == M, Agora(adulto1));
			}
			Forma(adulto1, Catalogo.IdBase);
			string[] ssj4 = [.. Catalogo.Todas.Where(f => f.Corpo == CorpoDeForma.Ssj4).Select(f => f.Id)];
			Forma(menino, ssj4.FirstOrDefault() ?? "");
			Afirmar482("(F5) O MENINO EM SSJ4 tem corpo de adulto (o 481), entao vale o tamanho que ele escolheu", ssj4.Length > 0 && menino.Ficha.tamanhoDeAgora == G,
				Agora(menino));
			Forma(menino, Catalogo.IdBase);

			// ============================================================ C) os corpos que so existem pequenos
			GD.Print("[tamanho] -- C) os corpos so de crianca, e quem nunca e crianca --");
			ServerPlayer makyo = Corpo("Makyo", 40, "Large"), majin = Corpo("Majin", 1, "Large"), bio = Corpo("BioAndroid", 1, "Large");
			ServerPlayer cellJr = Corpo("BioAndroid", 30, "Medium", Jandirus.Core.Npc.TorneioDoCell.CorpoDoCellJr);
			ServerPlayer kid = Corpo("Majin", 30, "Medium", Jandirus.Core.Npc.SagaDoBuu.CorpoDoKidBoo);
			TickFichas();
			Afirmar482("(C1) O MAKYO de 40 anos que tinha escolhido Large esta pequeno", makyo.Ficha.tamanhoDeAgora == P, Agora(makyo));
			Afirmar482("(C2) O MAJIN E O BIO de 1 ano sao adultos, no tamanho escolhido", majin.Ficha.tamanhoDeAgora == G && bio.Ficha.tamanhoDeAgora == G,
				$"{Agora(majin)} | {Agora(bio)}");
			Afirmar482("(C3) O CELL JR e o Kid Boo sao pequenos -- NPC tambem", cellJr.Ficha.tamanhoDeAgora == P && kid.Ficha.tamanhoDeAgora == P,
				$"{Agora(cellJr)} | {Agora(kid)}");
			foreach (string id in new[] { Catalogo.IdDaFormaPura, Catalogo.IdDaFormaPuraInsana })
			{
				Forma(majin, id);
				Afirmar482($"(C4) o Majin na {id} fica pequeno", majin.Ficha.tamanhoDeAgora == P, Agora(majin));
			}
			Forma(majin, Catalogo.IdBase);
			Afirmar482("(C5) ...e volta ao escolhido ao sair", majin.Ficha.tamanhoDeAgora == G, Agora(majin));
			ServerPlayer bebe = Corpo("Human", 20, "Large");
			bebe.BebeRestanteS = 100;
			TickFichas();
			Afirmar482("(C6) O BEBE e pequeno, mesmo com a idade que passou com ele fora do jogo", bebe.Ficha.tamanhoDeAgora == P, Agora(bebe));
			ServerPlayer boneca = Corpo("SpiritDoll", 17, "Medium"), humano = Corpo("Human", 17, "Medium");
			TickFichas();
			List<string> daBoneca = Ouvir(() => { PorIdade(boneca, 18); TickFichas(); }), doHumano = Ouvir(() => { PorIdade(humano, 18); TickFichas(); });
			Afirmar482("(C7) O SPIRIT DOLL no corpo dele nunca vira adulto: aos 18 segue pequeno e calado, e o Humano ao lado vira e le",
				boneca.Ficha.tamanhoDeAgora == P && !daBoneca.Any(x => x.Contains("seu corpo", StringComparison.Ordinal))
				&& humano.Ficha.tamanhoDeAgora == M && doHumano.Any(x => x.StartsWith("Você completou 18 anos", StringComparison.Ordinal)),
				$"{Agora(boneca)}: {string.Join(" / ", daBoneca)} || {string.Join(" / ", doHumano)}");
			(_, _, Jandirus.Core.Appearance.Appearance retratoDoJr) = FotoDoMolde(_moldes!.Get(Jandirus.Core.Npc.TorneioDoCell.MoldeDoCellJr)!, "Earth");
			ZoneKey terra = ZoneKey.Premade("Earth");
			ServerPlayer? jrDaMente = NascerNpc(Jandirus.Core.Npc.TorneioDoCell.MoldeDoCellJr, terra, PontoDeNascimento(terra), 990_482, planeta: "Earth");
			if (jrDaMente != null) { jrDaMente.Cerebro = null; TickFichas(); }
			Afirmar482("(C8) O CELL JR QUE NASCE NA MENTE, e o retrato dele na lista, tem o corpo do Cell Jr, sempre pequeno",
				retratoDoJr.Corpo == Jandirus.Core.Npc.TorneioDoCell.CorpoDoCellJr && jrDaMente?.Visual.Corpo == Jandirus.Core.Npc.TorneioDoCell.CorpoDoCellJr
				&& jrDaMente.Ficha.tamanhoDeAgora == P,
				$"retrato {retratoDoJr.Corpo}, corpo {jrDaMente?.Visual.Corpo}, {(jrDaMente == null ? "nao nasceu" : Agora(jrDaMente))}");
			if (jrDaMente != null) RemoverNpc(jrDaMente);
			var retratos = new List<string>();
			(int freezas, int bios, int boos) = (0, 0, 0);
			foreach (Jandirus.Core.Npc.MoldeDeNpc m in _moldes.Todos.Where(m => m.EhChefe))
			{
				Jandirus.Core.Npc.EstagioDeChefe e = m.Estagios[0];
				Jandirus.Core.Appearance.Appearance foto = FotoDoMolde(m, "").Foto;
				if (e.Corpo.Length > 0) { freezas++; if (foto.FormasDeFrost.FirstOrDefault() != e.Corpo) retratos.Add(m.Id); }
				if (e.DegrauDoBio > 0) { bios++; if (foto.Corpo != BioAndroids.IndiceDoCorpo(e.DegrauDoBio)) retratos.Add(m.Id); }
				if (e.CorpoDoBoo > 0)
				{
					boos++;
					if (foto.Corpo != Jandirus.Core.Npc.SagaDoBuu.IndiceDoCorpoDoBoo(e.CorpoDoBoo) || foto.Roupa.Count > 0 || foto.CorPele != null) retratos.Add(m.Id);
				}
			}
			Afirmar482("(C9) O RETRATO DO CHEFE QUE MUDA DE CORPO, na lista da mente, e o do primeiro degrau",
				freezas > 0 && bios > 0 && boos > 0 && retratos.Count == 0,
					$"{freezas} do Freeza, {bios} de bio, {boos} do Boo; errados: {string.Join(", ", retratos)}");

			// ============================================================ K) as copias
			GD.Print("[tamanho] -- K) os corpos que nascem de outro --");
			ServerPlayer largo = Corpo("Human", 30, "Large");
			menino.Forma.Atual = Catalogo.IdBase;
			TickFichas();
			foreach ((string nome, Func<ServerPlayer, ServerPlayer> fazer) in new (string, Func<ServerPlayer, ServerPlayer>)[]
				{ ("o reflexo da Mente", d => CriarClone(d, d.Zone)), ("a copia do Split Form", CriarSplitformG12) })
				foreach (ServerPlayer dono in new[] { largo, menino, adulto1, pequenino })
				{
					ServerPlayer copia = Guardar(fazer(dono));
					TickFichas();
					double[] d = Seis482(dono.Ficha), c = Seis482(copia.Ficha);
					Afirmar482($"(K1) {nome} de quem escolheu {dono.Ficha.tamanhoNosMods} aos {dono.Idade} anos tem o tamanho e os cinco atributos dele",
						copia.Ficha.tamanhoNosMods == dono.Ficha.tamanhoNosMods && copia.Ficha.tamanhoDeAgora == dono.Ficha.tamanhoDeAgora
						&& Iguais482(c[..5], d[..5]) && c[5] > 0 && Math.Abs(copia.Ficha.kiregenMod - dono.Ficha.kiregenMod) < 1e-9,
							$"{Agora(copia)}: {Escrito482(c)} | {Escrito482(d)}");
				}
			foreach (ServerPlayer dono in new[] { largo, menino, adulto1, pequenino })
			{
				ServerPlayer sim = Guardar(CriarSimulacao(dono, new Obra { Id = 482_001, Tipo = "Simulator", X = dono.Pos.X, Y = dono.Pos.Y },
					Jandirus.Core.Tech.Simulador.TetoDeFabrica));
				double[] nasceu = Seis482(sim.Ficha);
				TickFichas();
				Afirmar482($"(K2) A SIMULACAO de quem esta {dono.Ficha.tamanhoDeAgora} nao leva o ajuste duas vezes",
					sim.Ficha.tamanhoDeAgora == dono.Ficha.tamanhoDeAgora && Math.Abs(sim.Ficha.kiregenMod - (sim.Ficha.tamanhoNosMods == P ? 1.6 : 1)) < 1e-9
						&& Iguais482(nasceu, Seis482(sim.Ficha)),
						$"{Agora(sim)}: {Escrito482(nasceu)} | {Escrito482(Seis482(sim.Ficha))}");
			}
			ServerPlayer nene = Corpo("Human", 0, "Large");
			nene.BebeRestanteS = 100;
			foreach ((string nome, Func<ServerPlayer> fazer) in new (string, Func<ServerPlayer>)[]
				{ ("o reflexo da Mente", () => CriarClone(nene, nene.Zone)), ("a copia do Split Form", () => CriarSplitformG12(nene)),
				  ("a simulacao", () => CriarSimulacao(nene, new Obra { Id = 482_003, Tipo = "Simulator", X = nene.Pos.X, Y = nene.Pos.Y },
					Jandirus.Core.Tech.Simulador.TetoDeFabrica)) })
				Afirmar482($"(K9) {nome} de um bebe e um bebe", EhBebe(Guardar(fazer())), "");
			ServerPlayer inchado = Corpo("Saiyan", 30, "Medium"), felpudo = Corpo("Saiyan", 10, "Large");
			Forma(inchado, "legendary");
			Forma(felpudo, "ssj4");
			foreach ((ServerPlayer dono, Tamanho dela) in new[] { (inchado, M), (felpudo, P) })
			{
				ServerPlayer sim = Guardar(CriarSimulacao(dono, new Obra { Id = 482_002, Tipo = "Simulator", X = dono.Pos.X, Y = dono.Pos.Y },
					Jandirus.Core.Tech.Simulador.TetoDeFabrica));
				double[] nasceu = Seis482(sim.Ficha);
				TickFichas();
				Afirmar482($"(K2b) ...e a de quem esta em {dono.Forma.Atual}, {dono.Ficha.tamanhoDeAgora}, nasce na base, do tamanho dele fora de forma",
					dono.Ficha.tamanhoDeAgora == G && sim.Ficha.tamanhoNosMods == dela && sim.Ficha.tamanhoDeAgora == dela && Iguais482(nasceu, Seis482(sim.Ficha)),
					$"{Agora(sim)}: {Escrito482(nasceu)} | {Escrito482(Seis482(sim.Ficha))}");
			}
			majin.Ficha.majin_saga_form = 4;
			int antesDaMetade = _players.Count;
			SoltarAOutraMetade(majin);
			ServerPlayer? metade = _outrasMetades.Where(x => x.Value.Mestre == majin.Id).Select(x => _players.GetValueOrDefault(x.Key)).FirstOrDefault();
			if (metade != null) Guardar(metade);
			Afirmar482("(K3) A OUTRA METADE do Majin leva o tamanho escolhido", metade?.Ficha.tamanhoNosMods == G,
				$"{_players.Count - antesDaMetade} corpo(s), {metade?.Ficha.tamanhoNosMods}");
			ServerPlayer fundido = Corpo("Saiyan", 30, "Large"), carona = Corpo("Saiyan", 30, "Small");
			Fundir(fundido, carona, Jandirus.Core.Social.TipoDeFusao.Danca, estragada: false);
			Afirmar482("(K8) O FUNDIDO leva no mesmo byte o tipo da fusao e o tamanho de quem controla",
				Look482(fundido) == (G, false, (int)Jandirus.Core.Social.TipoDeFusao.Danca, 0), $"{Look482(fundido)}");
			if (FusaoDe(fundido.Id) is { } fusao) Separar(fusao, "bancada");
			string RacaNaTela(ServerPlayer p)
			{
				var fio = new NetDataReader(PacoteDeAparencia(p).CopyData());
				fio.GetByte(); fio.GetInt(); fio.GetString(Protocol.MaxNomeNoFio);
				return fio.GetString(24);
			}
			fundido.Disfarce = new DisfarceG12 { Nome = "Outro", Raca = "Namekian", Genero = "Male", Visual = new(), DiferencaDeIdade = -28, Tamanho = P };
			(string, bool) imitando = (RacaNaTela(fundido), Look482(fundido).Jovem);
			Fundir(fundido, carona, Jandirus.Core.Social.TipoDeFusao.Danca, estragada: false);
			(string, bool, Tamanho) fusaoDoMimico = (RacaNaTela(fundido), Look482(fundido).Jovem, Look482(fundido).Escolhido);
			if (FusaoDe(fundido.Id) is { } fusao2) Separar(fusao2, "bancada");
			Afirmar482("(K8b) QUEM SE FUNDE IMITANDO UMA CRIANCA de outra raca aparece na raca, na idade e no tamanho dele; a imitacao volta depois",
				imitando == ("Namekian", true) && fusaoDoMimico == ("Saiyan", false, G) && (RacaNaTela(fundido), Look482(fundido).Jovem) == imitando,
				$"{imitando} -> {fusaoDoMimico} -> {RacaNaTela(fundido)}");
			fundido.Disfarce = null;
			(fundido.Visual.Cabelo, largo.Visual.Cabelo) = ("Bald", "Yamcha");
			fundido.CorpoDaPosse = CorpoDoHospede(fundido, largo);
			Fundir(fundido, carona, Jandirus.Core.Social.TipoDeFusao.Danca, estragada: false);
			string? cabeloDaFusao = fundido.LookDeFusao?.Cabelo;
			if (FusaoDe(fundido.Id) is { } fusao3) Separar(fusao3, "bancada");
			fundido.CorpoDaPosse = null;
			Afirmar482("(K8c) O NEO TUFFLE DENTRO DE OUTRO funde com a cara do corpo em que esta", cabeloDaFusao == "Yamcha", $"{cabeloDaFusao}");
			(fundido.Visual.Cabelo, carona.Visual.Cabelo, largo.Visual.Cabelo) = ("Goku", "Bald", "Vegeta");
			carona.CorpoDaPosse = CorpoDoHospede(carona, largo);
			Fundir(fundido, carona, Jandirus.Core.Social.TipoDeFusao.Danca, estragada: false);
			string? cabeloDosDois = fundido.LookDeFusao?.Cabelo;
			if (FusaoDe(fundido.Id) is { } fusao4) Separar(fusao4, "bancada");
			(carona.CorpoDaPosse, largo.Visual.Cabelo) = (null, "Yamcha");
			Afirmar482("(K8d) ...e o do passageiro que e um Neo Tuffle em outro corpo tambem: o Goku com o Vegeta do hospede da o cabelo do Vegito",
				cabeloDosDois == Jandirus.Core.Social.Fusao.EstiloDoVegito, $"{cabeloDosDois}");
			ServerPlayer mascarado = Corpo("Human", 25, "Large");
			mascarado.Visual.Cabelo = "Yamcha";
			mascarado.Disfarce = new DisfarceG12 { Nome = "Outro", Raca = "Namekian", Genero = "Female", Visual = new() { Cabelo = "Bald" }, DiferencaDeIdade = -20 };
			DisfarceG12 vestido = CorpoDoHospede(fundido, mascarado);
			Afirmar482("(K12) O NEO TUFFLE QUE ENTRA EM QUEM IMITAVA OUTRO veste o corpo dele, e nao o rosto imitado",
				(vestido.Nome, vestido.Raca, vestido.Genero, vestido.Visual.Cabelo) == (mascarado.Name, "Human", "Male", "Yamcha"),
				$"{vestido.Nome} {vestido.Raca} {vestido.Genero} {vestido.Visual.Cabelo}");
			ServerPlayer caido = DeixarOCadaver(largo);
			(Tamanho Escolhido, bool Jovem, int Fusao, int Sobra) lookCaido = Look482(caido);
			Afirmar482("(K4) O CADAVER tem o tamanho de quem caiu", lookCaido is (G, false, 0, 0), $"{lookCaido}");

			ServerPlayer lembrado = Guardar(CriarClone(adulto1, adulto1.Zone,
				new Jandirus.Core.Social.Conhecido { Nome = "Lembrado", Raca = "Human", Genero = "Male", Idade = 30, TamanhoVisto = G }));
			ServerPlayer lembradinho = Guardar(CriarClone(adulto1, adulto1.Zone,
				new Jandirus.Core.Social.Conhecido { Nome = "Lembradinho", Raca = "Human", Genero = "Male", Idade = 9, TamanhoVisto = G }));
			TickFichas();
			Afirmar482("(K5b) A LEMBRANCA NA MENTE tem o tamanho de quem ela lembra, e a de uma crianca e pequena",
				Look482(lembrado) is (G, false, 0, 0) && lembrado.Ficha.tamanhoDeAgora == G && Look482(lembradinho) is (G, true, 0, 0)
					&& lembradinho.Ficha.tamanhoDeAgora == P,
				$"{Look482(lembrado)} {Agora(lembrado)} | {Look482(lembradinho)} {Agora(lembradinho)}");
			Jandirus.Core.Social.Conhecido Visto(string nome, Jandirus.Core.Appearance.Appearance? cara) => new()
			{
				Assinatura = "tm:" + nome, Nome = nome, Raca = "Human", Genero = "Male", Idade = 0, AparenciaVista = cara, TamanhoVisto = G,
			};
			foreach (Jandirus.Core.Social.Conhecido c in new[] { Visto("Recem", new()), Visto("Sem foto", null) }) adulto1.Social.Conhecidos[c.Assinatura] = c;
			ServerPlayer recem = Guardar(CriarClone(adulto1, adulto1.Zone, adulto1.Social.Conhecidos["tm:Recem"]));
			ServerPlayer semFoto = Guardar(CriarClone(adulto1, adulto1.Zone, adulto1.Social.Conhecidos["tm:Sem foto"]));
			TickFichas();
			adulto1.ChefesVistos.Add("cell");
			adulto1.EtapasDeChefe["cell"] = [3];
			List<OponenteDaMente> naLista = MontarAListaDaMente(adulto1);
			Afirmar482("(K5e) O FILHO VISTO COM 0 ANOS e crianca, na lembranca e na lista; quem nunca foi fotografado lembra um adulto",
				Look482(recem) is (G, true, 0, 0) && recem.Ficha.tamanhoDeAgora == P && naLista.Exists(l => l.Id == "tm:Recem" && l.Jovem)
				&& Look482(semFoto) is (G, false, 0, 0) && naLista.Exists(l => l.Id == "tm:Sem foto" && !l.Jovem), $"{Look482(recem)} | {Look482(semFoto)}");
			ServerPlayer anciao = Corpo("Human", 80, "Medium");
			Jandirus.Core.Social.Conhecido Forte(string nome, int idade) => new()
			{
				Assinatura = "tm:" + nome, Nome = nome, Raca = "Human", Genero = "Male", Idade = idade, AparenciaVista = new(), PoderVisto = 1_000_000,
			};
			foreach (Jandirus.Core.Social.Conhecido c in new[] { Forte("Moco", 30), Forte("Avo", 80) }) anciao.Social.Conhecidos[c.Assinatura] = c;
			ServerPlayer moco = Guardar(CriarClone(anciao, anciao.Zone, anciao.Social.Conhecidos["tm:Moco"]));
			ServerPlayer avo = Guardar(CriarClone(adulto1, adulto1.Zone, anciao.Social.Conhecidos["tm:Avo"]));
			TickFichas();
			Afirmar482("(K10) A LEMBRANCA LUTA COM O PODER VISTO, que ja tem a idade dele dentro, seja quem lembra um velho ou um adulto",
				anciao.Ficha.AgeDiv < 0.7 && moco.Ficha.AgeDiv == 1 && avo.Ficha.AgeDiv == 1,
				$"{anciao.Ficha.AgeDiv:0.###} | {moco.Ficha.AgeDiv:0.###} {avo.Ficha.AgeDiv:0.###}");
			naLista = MontarAListaDaMente(anciao);
			Afirmar482("(K10b) ...e tem o cabelo branco so quando quem e lembrado tinha, na luta e na lista",
				!CabeloNoPacoteIc(moco).Branco && CabeloNoPacoteIc(avo).Branco && naLista.Exists(l => l.Id == "tm:Avo" && l.Grisalho)
				&& naLista.Exists(l => l.Id == "tm:Moco" && !l.Grisalho), $"{CabeloNoPacoteIc(moco)} | {CabeloNoPacoteIc(avo)}");
			naLista = MontarAListaDaMente(adulto1);
			int? doCell = naLista.Find(l => l.Id == "cell").Foto?.Corpo;
			Afirmar482("(K5d) O RETRATO DO CHEFE e o da etapa mais baixa que o jogador viu, a que nasce na luta",
				doCell == BioAndroids.IndiceDoCorpo(_moldes.Get("cell")!.Estagios[3].DegrauDoBio) && doCell != FotoDoMolde(_moldes.Get("cell")!, "").Foto.Corpo,
					$"{doCell}");

			ServerPlayer imagem = Guardar(ErguerOGuardiaoDoMajin(majin, largo, majin.Zone, majin.Pos + new Jandirus.Core.World.Vec2(64, 0)));
			TickFichas();
			Afirmar482("(K6) A IMAGEM DO MAJIN que guarda o absorvido tem o tamanho dele, sem ganhar o ajuste",
				Look482(imagem) is (G, false, 0, 0) && imagem.Ficha is { tamanhoDeAgora: G, tamanhoNosMods: G, speedMod: 1, physdefMod: 1 },
					$"{Look482(imagem)} {Agora(imagem)}");

			var z = ZoneKey.Premade("Earth");
			(ulong lugar, bool sujo) = (_lugarDosViloes, _alterado412);
			try
			{
				foreach ((int idade, bool jovem, bool grisalho) in new[] { (30, false, false), (10, true, false), (60, false, true) })
				{
					ModeloEco412? eco = MaiorEco412([new CharacterSave { Nome = "Campeao", Raca = "Human", Genero = "Male", Porte = "Large", Idade = idade,
						Visual = new() { Cabelo = "Goku" }, Ficha = new Fighter { Race = "Human", BP = 5_000_000, godki = new GodKiState { awakened = true } } }]);
					_m412.Frentes[z.Hash] = JsonSerializer.Deserialize<Frente412>(JsonSerializer.Serialize(
						new Frente412 { Tipo = Evento412.Eco, Espelho = eco, Ate = NowMs() + 60_000, Restam = 1 }, Opcoes412), Opcoes412)!;
					ServerPlayer? reflexo = NascerEco412(z, PontoDeNascimento(z));
					ServerPlayer? caiu = reflexo == null ? null : DeixarOCadaver(reflexo);
					Afirmar482($"(K7) O REFLEXO DE quem tem mais poder no mundo, de {idade} anos, nasce na idade e no tamanho dele, tambem depois de guardado",
						eco?.Porte == "Large" && reflexo != null && Look482(reflexo) == (G, jovem, 0, 0) && reflexo.Ficha.tamanhoDeAgora == (jovem ? P : G)
						&& CabeloNoPacoteIc(reflexo).Branco == grisalho,
						$"{eco?.Porte} {(reflexo == null ? "sem corpo" : $"{Look482(reflexo)} {Agora(reflexo)} {CabeloNoPacoteIc(reflexo)}")}");
					Afirmar482("(K7c) ...e deixa no chao um corpo da mesma idade", caiu != null && Look482(caiu) == (G, jovem, 0, 0),
						caiu == null ? "sem corpo" : $"{Look482(caiu)}");
					if (reflexo != null) RemoverNpc(reflexo);
				}
			}
			finally
			{
				_m412.Frentes.Remove(z.Hash);
				(_lugarDosViloes, _alterado412) = (lugar, sujo);
			}

			// ============================================================ D) a cara de outro
			GD.Print("[tamanho] -- D) quem imita e quem veste o corpo de outro --");
			menino.Pos = adulto1.Pos + new Jandirus.Core.World.Vec2(20, 0);
			adulto1.AlvoId = menino.Id;
			ImitarG12(adulto1);
			TickFichas();
			Afirmar482("(D1) O ADULTO QUE IMITA O MENINO aparece como ele, e os atributos continuam os seus",
				adulto1.Disfarce != null && Look482(adulto1) is (G, true, 0, 0) && adulto1.Ficha.tamanhoDeAgora == M && naBase.SequenceEqual(Seis482(adulto1.Ficha)),
				$"{Look482(adulto1)} {Agora(adulto1)}");
			adulto1.Disfarce = null;
			ServerPlayer tuffle = Corpo("Tsujin", 40, "Medium");
			Fighter fichaDoTuffle = tuffle.Ficha;
			tuffle.CorpoDaPosse = CorpoDoHospede(tuffle, menino);
			(tuffle.Ficha, _) = CorpoEmprestado(tuffle, menino);
			TickFichas();
			Afirmar482("(D2) O NEO TUFFLE DENTRO DO MENINO e pequeno, com a escolha do menino guardada",
				Look482(tuffle) is (G, true, 0, 0) && tuffle.Ficha.tamanhoDeAgora == P && Iguais482(Seis482(tuffle.Ficha)[..5], Seis482(menino.Ficha)[..5]),
					$"{Look482(tuffle)} {Agora(tuffle)}");
			(tuffle.Ficha, tuffle.CorpoDaPosse) = (fichaDoTuffle, null);

			// A IDADE ESCRITA DE UMA VEZ e a do corpo: o Tuffle de 60 que pede os 25 nao faz do hospede uma crianca, e o rosto imitado nao rejuvenesce
			bool Fala(List<string> l, string comeco) => l.Any(x => x.StartsWith(comeco, StringComparison.Ordinal));
			(string, List<string>) NoHospede(ServerPlayer hospede)
			{
				ServerPlayer velho = Corpo("Tsujin", 60, "Medium");
				Fighter dele = velho.Ficha;
				velho.CorpoDaPosse = CorpoDoHospede(velho, hospede);
				(velho.Ficha, _) = CorpoEmprestado(velho, hospede);
				TickFichas();
				string antes = $"{Look482(velho).Jovem} {velho.Ficha.tamanhoDeAgora}";
				List<string> falas = Ouvir(() => { PorIdade(velho, 25); TickFichas(); });
				string conta = $"{antes} -> {velho.Idade} {Look482(velho).Jovem} {velho.Ficha.tamanhoDeAgora}";
				(velho.Ficha, velho.CorpoDaPosse) = (dele, null);
				return (conta, falas);
			}
			(string noAdulto, List<string> doAdulto) = NoHospede(Corpo("Human", 25, "Large"));
			Afirmar482("(D3) O NEO TUFFLE DE 60 NUM CORPO DE 25 que pede juventude fica num corpo de 25",
				noAdulto == "False Grande -> 25 False Grande" && !Fala(doAdulto, "Você tem menos"), $"{noAdulto}: {string.Join(" / ", doAdulto)}");
			(string noMenino, List<string> doMenino) = NoHospede(Corpo("Human", 10, "Large"));
			Afirmar482("(D4) ...e no de um menino de 10 ele cresce, e le",
				noMenino == "True Pequeno -> 25 False Grande" && doMenino.Contains("Você completou 18 anos: o seu corpo agora é de adulto, no tamanho Large."),
				$"{noMenino}: {string.Join(" / ", doMenino)}");
			ServerPlayer Mimico(int idade, string porte, string raca, int idadeDoRosto)
			{
				ServerPlayer m = Corpo("Human", idade, porte);
				m.Disfarce = new DisfarceG12 { Nome = "Outro", Raca = raca, Genero = "Male", Visual = new(), DiferencaDeIdade = idadeDoRosto - idade };
				TickFichas();
				return m;
			}
			ServerPlayer rejuvenescido = Mimico(60, "Medium", "Human", 30);
			PorIdade(rejuvenescido, 25);
			Afirmar482("(D5) QUEM IMITA UM ADULTO DE 30 e volta de 60 a 25 segue com o rosto de um adulto", !Look482(rejuvenescido).Jovem,
				$"{rejuvenescido.Idade} {rejuvenescido.Disfarce?.DiferencaDeIdade}");
			ServerPlayer crescendo = Mimico(17, "Large", "Human", 30), doMeninoDe14 = Mimico(40, "Medium", "Saiyan", 14);
			List<string> doQueCresce = Ouvir(() => { EnvelhecerMeses(crescendo, 10); TickFichas(); });
			List<string> doQueImita = Ouvir(() => { EnvelhecerMeses(doMeninoDe14, 10); TickFichas(); });
			Afirmar482("(D6) O AVISO DE CRESCER e do corpo de verdade: quem faz 18 imitando um adulto le o tamanho dele, e quem imita o menino que faz 15 nao le",
				doQueCresce.Contains("Você completou 18 anos: o seu corpo agora é de adulto, no tamanho Large.") && crescendo.Ficha.tamanhoDeAgora == G
				&& Fala(doQueImita, "Você faz 41 anos") && !Fala(doQueImita, "Você completou") && !Look482(doMeninoDe14).Jovem,
				$"{string.Join(" / ", doQueCresce)} || {string.Join(" / ", doQueImita)}");
			ServerPlayer NoCorpoDe(ServerPlayer hospede, int idade)
			{
				ServerPlayer t = Corpo("Tsujin", idade, "Medium");
				t.CorpoDaPosse = CorpoDoHospede(t, hospede);
				(t.Ficha, _) = CorpoEmprestado(t, hospede);
				TickFichas();
				return t;
			}
			ServerPlayer moderno = NoCorpoDe(Corpo("Human", 20, "Medium"), 80), gasto = NoCorpoDe(Corpo("Human", 90, "Medium"), 25);
			List<string> doModerno = Ouvir(() => EnvelhecerMeses(moderno, 10)), doGasto = Ouvir(() => EnvelhecerMeses(gasto, 10));
			SortearAVelhice(moderno);
			SortearAVelhice(gasto);
			int naAba = 0;
			List<Protocol.AtributosState>? ouvinte = EscutaDeAtributos;
			try
			{
				EscutaDeAtributos = [];
				moderno.SigAtributos = "";
				MandarAtributos(moderno);
				naAba = EscutaDeAtributos[^1].Idade;
			}
			finally { EscutaDeAtributos = ouvinte; }
			Afirmar482("(D8) O NEO TUFFLE DE 80 NUM CORPO DE 20 faz os 21 dele, na ficha e na aba Stats, e nao corre risco de morrer de velhice",
				moderno.Idade == 81 && doModerno.Contains("Você faz 21 anos.") && !doModerno.Any(x => x.Contains("velhice")) && moderno.Ficha.Idade == 21 && naAba == 21
					&& moderno.VelhiceVistaEmMs == 0,
				$"{moderno.Idade}, ficha {moderno.Ficha.Idade}, aba {naAba}, {moderno.VelhiceVistaEmMs}: {string.Join(" / ", doModerno)}");
			Afirmar482("(D8b) ...e o de 25 num corpo de 90 corre",
				doGasto.Contains("Você faz 91 anos.") && gasto.VelhiceVistaEmMs > 0 && !CabeloNoPacoteIc(moderno).Branco,
				$"{gasto.VelhiceVistaEmMs}: {string.Join(" / ", doGasto)}");
			ServerPlayer escondido = Corpo("Human", 90, "Medium");
			escondido.PossuidoPor = gasto.Id;
			ServerPlayer[] sorteados = [moderno, gasto, escondido];
			Func<double>? dado = DadoDaVelhiceDeTeste;
			List<string> doSorteio = [];
			try
			{
				DadoDaVelhiceDeTeste = () => 0;   // o dado que sempre mata quem ja passou da vida da raca
				foreach (ServerPlayer p in sorteados) p.MsDeVelhice = Envelhecimento.MsEntreSorteios;
				doSorteio = Ouvir(() => { foreach (ServerPlayer p in sorteados) SortearAVelhice(p); });
			}
			finally { DadoDaVelhiceDeTeste = dado; }
			escondido.PossuidoPor = 0;
			Afirmar482("(D8e) ...e e ele que o sorteio leva, com o nome do corpo", gasto.Ficha.aged_out && !moderno.Ficha.aged_out
				&& doSorteio.Contains($"{gasto.CorpoDaPosse!.Nome} morre de velhice."), $"{gasto.CorpoDaPosse!.Nome}: {string.Join(" / ", doSorteio)}");
			Afirmar482("(D8f) ...a hora que o Neo Tuffle de 80 ja tinha contado espera a volta dele", moderno.MsDeVelhice == Envelhecimento.MsEntreSorteios,
				$"{moderno.MsDeVelhice}");
			Afirmar482("(D8g) ...e o hospede escondido nao e sorteado junto", !escondido.Ficha.aged_out && escondido.MsDeVelhice == Envelhecimento.MsEntreSorteios,
				$"{escondido.Ficha.aged_out} {escondido.MsDeVelhice}");
			List<string> noLogin = Ouvir(() => { AvisarDoCalendarioNoLogin(moderno, 1); AvisarDoCalendarioNoLogin(moderno, 2); });
			Afirmar482("(D8c) ...e ao entrar no jogo le a idade do corpo",
				noLogin.Any(x => x.StartsWith("Um ano se passou", StringComparison.Ordinal) && x.Contains("21 anos agora"))
				&& noLogin.Any(x => x.StartsWith("2 anos se passaram", StringComparison.Ordinal) && x.Contains("21 anos agora")), string.Join(" / ", noLogin));
			EnvelhecerNaSala(moderno);
			(int, double) daSala = (moderno.Idade, moderno.Ficha.Idade);
			GatilhoCronicoG4(moderno);
			EnvelhecerMeses(moderno, 10);
			GatilhoCronicoG4(moderno);
			Afirmar482("(D8d) ...e o ano da Sala do Tempo e a volta no tempo contam na idade do corpo",
				daSala == (82, 22) && (moderno.Idade, moderno.Ficha.Idade) == (82, 22),
				$"{daSala} -> {(moderno.Idade, moderno.Ficha.Idade)}");
			foreach ((string quando, int preso) in new[] { ("preso antes da posse", 30), ("preso la dentro", 0) })
			{
				ServerPlayer parado = NoCorpoDe(Corpo("Kanassa", 30, "Medium"), 60);
				parado.Livro!.Dar(SkillTimeStoreG11);
				parado.Ficha.stuckage = preso;
				TimeStoreG11(parado, parado.Ficha);
				EnvelhecerMeses(parado, 10);
				TimeStoreG11(parado, parado.Ficha);
				Afirmar482($"(D9) O TIME STORE DO HOSPEDE, {quando}, segura os 30 anos do corpo, e a idade do Neo Tuffle continua dele",
					parado.Idade is 60 or 61 && parado.Ficha.Idade == 30 && IdadeDoCorpo(parado) == 30 && parado.Ficha.stuckage == 30,
					$"{parado.Idade}, corpo {IdadeDoCorpo(parado)}, ficha {parado.Ficha.Idade}, preso em {parado.Ficha.stuckage}");
			}
			ServerPlayer menina = Corpo("Saiyan", 10, "Large");
			(menina.Genero, menina.Visual.Cabelo) = ("Female", "Yamcha");
			ServerPlayer nela = NoCorpoDe(menina, 60);
			(nela.Race, nela.Visual.Cabelo) = ("Saiyan", "Bald");
			foreach ((string nome, Func<ServerPlayer> fazer) in new (string, Func<ServerPlayer>)[]
				{ ("o reflexo da Mente", () => CriarClone(nela, nela.Zone)), ("a copia do Split Form", () => CriarSplitformG12(nela)),
				  ("a simulacao", () => CriarSimulacao(nela, new Obra { Id = 482_004, Tipo = "Simulator", X = nela.Pos.X, Y = nela.Pos.Y },
					Jandirus.Core.Tech.Simulador.TetoDeFabrica)) })
			{
				ServerPlayer copia = Guardar(fazer());
				Afirmar482($"(K11) {nome} de um Neo Tuffle de 60 no corpo de uma menina de 10 tem o corpo dela",
					Look482(copia) is (G or P, true, 0, 0) && (RacaNaTela(copia), copia.Genero, copia.Visual.Cabelo) == ("Saiyan", "Female", "Yamcha")
					&& copia.Name.StartsWith(menina.Name + " ", StringComparison.Ordinal),
					$"{copia.Name} {Look482(copia)} {RacaNaTela(copia)} {copia.Genero} {copia.Visual.Cabelo}");   // a simulacao nasce com o tamanho de agora nos mods
			}
			ServerPlayer imitador = Corpo("Human", 40, "Medium");
			(imitador.Pos, imitador.AlvoId) = (lembradinho.Pos, lembradinho.Id);
			ImitarG12(imitador);
			Afirmar482("(D11) QUEM IMITA A LEMBRANCA DE UMA CRIANCA aparece como crianca", imitador.Disfarce != null && Look482(imitador) is (G, true, 0, 0),
				$"{Look482(imitador)} {imitador.Disfarce?.DiferencaDeIdade}");
			(imitador.Disfarce, imitador.Pos, imitador.AlvoId) = (null, nela.Pos, nela.Id);
			ImitarG12(imitador);
			Afirmar482("(D12) QUEM IMITA O NEO TUFFLE no corpo da menina vira a menina", imitador.Disfarce?.Genero == "Female" && Look482(imitador) is (G, true, 0, 0),
				$"{imitador.Disfarce?.Genero} {Look482(imitador)}");
			ServerPlayer guarda = Guardar(ErguerOGuardiaoDoMajin(nela, imitador, nela.Zone, nela.Pos));
			Afirmar482("(D12b) ...a imagem dela que guarda um preso tambem", guarda.Genero == "Female", guarda.Genero);
			Obra scanner = ObraDeBancadaV21(Jandirus.Core.Tech.ScannerMedico.Tipo, nela.Pos, nela);
			List<string> exame = Ouvir(() => ExaminarComOScanner(nela, false));
			_noChao.Remove(scanner);
			Afirmar482("(D12c) ...e o scanner medico diz o genero do corpo", exame.Any(x => x.Contains("gênero: Female")), string.Join(" / ", exame.Take(4)));
			ServerPlayer velhinho = Corpo("Human", 60, "Medium"), mocinho = Corpo("Human", 20, "Medium");
			bool BrancoImitando(ServerPlayer quem, ServerPlayer alvo)
			{
				(quem.Disfarce, quem.Pos, quem.AlvoId) = (null, alvo.Pos, alvo.Id);
				ImitarG12(quem);
				bool branco = quem.Disfarce != null && CabeloNoPacoteIc(quem).Branco;
				quem.Disfarce = null;
				return branco;
			}
			bool doMoco = BrancoImitando(mocinho, velhinho), doVelho = BrancoImitando(velhinho, mocinho);
			Afirmar482("(D13) QUEM IMITA UM VELHO tem o cabelo branco dele, e o velho que imita um moco nao", doMoco && !doVelho, $"{doMoco} {doVelho}");
			ServerPlayer deColo = Corpo("Human", 0, "Medium");
			List<string> umAno = Ouvir(() => EnvelhecerMeses(deColo, 10));
			Afirmar482("(D7) A CRIANCA QUE FAZ UM ANO le \"1 ano\"", umAno.Contains("Você faz 1 ano."), string.Join(" / ", umAno));

			// ============================================================ S) o save
			GD.Print("[tamanho] -- S) o save novo e o de antes --");
			foreach (ServerPlayer dono in new[] { largo, menino, pequenino })
			{
				string json = JsonSerializer.Serialize(AccountStore.DeJogador(dono, NowMs()), CopiaDeFicha);
				JsonNode antigo = JsonNode.Parse(json)!;
				bool tinha = antigo["Ficha"]!.AsObject().Remove("tamanhoNosMods");
				foreach ((string qual, string texto) in new[] { ("novo", json), ("de antes do pedido", antigo.ToJsonString()) })
				{
					var volta = new ServerPlayer();
					AccountStore.ParaJogador(JsonSerializer.Deserialize<CharacterSave>(texto, CopiaDeFicha)!, volta);
					volta.Ficha.tamanhoDeAgora = dono.Ficha.tamanhoDeAgora;
					volta.Ficha.Statify();
					Afirmar482($"(S1) o save {qual} de quem escolheu {dono.Porte} volta com a escolha e os numeros dele",
						tinha && volta.Porte == dono.Porte && volta.Ficha.tamanhoNosMods == Tamanhos.Da(dono.Porte) && Iguais482(Seis482(volta.Ficha)[..5],
							Seis482(dono.Ficha)[..5]),
						$"{volta.Ficha.tamanhoNosMods}: {Escrito482(Seis482(volta.Ficha))} | {Escrito482(Seis482(dono.Ficha))}");
				}
			}
			Afirmar482("(S2) O TAMANHO DE AGORA NAO VAI PRO DISCO", !JsonSerializer.Serialize(largo.Ficha, CopiaDeFicha).Contains("tamanhoDeAgora",
				StringComparison.Ordinal));

			// O NEO TUFFLE QUE SAIU DENTRO DO HOSPEDEIRO antes do pedido: a copia do disco nao diz que tamanho mora nos mods dela
			foreach (ServerPlayer hospede in new[] { largo, menino, pequenino })
			{
				ServerPlayer preso = Corpo("Tsujin", 40, "Medium");
				var salvo = new HospedeiroSalvo
				{
					Corpo = CorpoDoHospede(preso, hospede), Raca = hospede.Race, Classe = hospede.Class, MarcosDaPosse = true,
					Ficha = JsonSerializer.Deserialize<Fighter>(JsonSerializer.Serialize(hospede.Ficha, CopiaDeFicha), CopiaDeFicha)!,
				};
				salvo.Ficha.tamanhoNosMods = M;
				RetomarOHospedeiro(preso, salvo);
				double[] naVolta = Seis482(preso.Ficha);
				TickFichas();
				Afirmar482($"(S3) A COPIA DO HOSPEDEIRO de quem escolheu {hospede.Porte}, gravada antes do pedido, volta com o tamanho e os numeros dele",
					preso.Ficha.tamanhoNosMods == Tamanhos.Da(hospede.Porte) && preso.Ficha.tamanhoDeAgora == hospede.Ficha.tamanhoDeAgora
					&& Iguais482(naVolta[..5], Seis482(hospede.Ficha)[..5]) && Iguais482(Seis482(preso.Ficha)[..5], naVolta[..5]),
					$"{Agora(preso)}: {Escrito482(Seis482(preso.Ficha))} | {Escrito482(Seis482(hospede.Ficha))}");
				_posses.Remove(preso.Id);
				preso.CorpoDaPosse = null;
			}
			ServerPlayer dentro = Corpo("Tsujin", 60, "Medium"), par = Corpo("Saiyan", 30, "Medium");
			(par.Ficha.physoff, par.Ficha.speed) = (90, 90);
			Fighter fichaDele = dentro.Ficha;
			double[] antesDaFusao = Cru482(fichaDele);
			var guardada = new HospedeiroSalvo
			{
				Corpo = CorpoDoHospede(dentro, largo), Raca = largo.Race, Classe = largo.Class, MarcosDaPosse = true,
				Ficha = JsonSerializer.Deserialize<Fighter>(JsonSerializer.Serialize(largo.Ficha, CopiaDeFicha), CopiaDeFicha)!,
			};
			guardada.Ficha.Idade = largo.Idade - 2;   // gravada ha dois anos: o relogio andou com ele fora
			RetomarOHospedeiro(dentro, guardada);
			int naCopia = (int)dentro.Ficha.Idade;
			Fundir(dentro, par, Jandirus.Core.Social.TipoDeFusao.Danca, estragada: false);
			bool fundiu = EstaFundido(dentro.Id) && dentro.Ficha.FuseBuff > 0;
			EnvelhecerMeses(dentro, 10);
			SairDoCorpo(dentro);
			Afirmar482("(S4) SAIR DA COPIA DO HOSPEDEIRO NO MEIO DE UMA FUSAO desfaz a fusao na copia, e a ficha do Neo Tuffle fica como era",
				fundiu && PosseDoTuffleDe(dentro.Id) == null && dentro.Ficha == fichaDele && antesDaFusao.SequenceEqual(Cru482(fichaDele))
				&& !OcupadoPorFusao(dentro.Id) && !OcupadoPorFusao(par.Id) && dentro.LookDeFusao == null,
				$"fundiu {fundiu}; {Escrito482(antesDaFusao)} -> {Escrito482(Cru482(dentro.Ficha))}");
			Afirmar482("(S4b) A COPIA volta com a idade dela, e ele sai com os anos que passaram", naCopia == largo.Idade && dentro.Idade == 61 && fichaDele.Idade == 61,
				$"na copia {naCopia}; fora {dentro.Idade}, ficha {fichaDele.Idade}");

			// ============================================================ J) o jogador de verdade
			GD.Print("[tamanho] -- J) a criacao pela porta, o aniversario e a volta --");
			Jogador482(porta);
			Traducao482();
		}
		catch (Exception e)
		{
			Afirmar482("o roteiro correu ate o fim sem excecao", false, $"{e.GetType().Name}: {e.Message}");
			GD.PrintErr(e.ToString());
		}
		finally
		{
			AdiantoDaIdadeDeTeste = relogioAntes;
			corpos.Reverse();
			foreach (ServerPlayer p in corpos) try { TirarCorpoIc(p); } catch (Exception e) { GD.PrintErr($"[tamanho] a limpeza de {p.Name}: {e.Message}"); }
			GD.Print($"[tamanho] ================ {_ok482} OK, {_falhas482} FALHA(S) ================");
		}
	}

	private void ApagarContas482()
	{
		if (_store == null) return;
		foreach (string conta in Contas482)
			System.IO.File.Delete(System.IO.Path.Combine(_store.Pasta, AccountStore.NomeDeArquivo(conta) + ".json"));
	}

	private void Jogador482(int porta)
	{
		ApagarContas482();
		ClienteCruDeTeste[] c = [new(), new()];
		var mesa = new MesaDeClientesCrus(this, porta, c);
		ServerPlayer? Entrar(int i, string nome, string raca, int idade, string porte)
		{
			if (!mesa.Entra(c[i]) || !mesa.Loga(c[i], Contas482[i])) return null;
			c[i].CriarPersonagem(0, new CharacterDraft
			{
				Name = nome, Race = raca, Planet = SorteioDeRaca.PlanetaDaRaca(raca), Gender = "Male", Age = idade, Porte = porte,
				ChosenClass = CharacterDraft.EscolhasDeClasse(raca).FirstOrDefault() ?? "", Backstory = "Personagem da bancada do tamanho, de um cliente cru.",
			});
			return mesa.Bombeia(() => c[i].NoMundo || c[i].Recusa != null, 8000) && c[i].NoMundo ? mesa.CorpoDe(Contas482[i]) : null;
		}
		try
		{
			ServerPlayer? makyo = Entrar(1, "Makyotm", "Makyo", 30, "Large");
			Afirmar482("(J1) O MAKYO NASCE SMALL, diga o cliente o que disser", makyo is { Porte: "Small" } && makyo.Ficha.tamanhoNosMods == Tamanho.Pequeno
				&& Math.Abs(makyo.Ficha.speedMod - 1.4) < 1e-9, $"{makyo?.Porte}, speedMod {makyo?.Ficha.speedMod:0.###}, recusa {c[1].Recusa}");

			ServerPlayer? eu = Entrar(0, "Garototm", "Saiyan", 14, "Large");
			Afirmar482("(J2) PRECONDICAO: o Saiyajin de 14 anos entrou pela porta com o Large escolhido", eu is { Porte: "Large", Idade: 14 }, c[0].Recusa ?? "");
			if (eu == null) return;
			Afirmar482("(J3) ele ja entra pequeno, antes do primeiro tique, e o mundo o ve jovem", eu.Ficha.tamanhoDeAgora == Tamanho.Pequeno
				&& Look482(eu) is (Tamanho.Grande, true, 0, 0),
				$"{eu.Ficha.tamanhoDeAgora} {Look482(eu)}");
			if (makyo != null) Fotografar(makyo, eu, NowMs());
			Jandirus.Core.Social.Conhecido? foto = makyo?.Social.Conhecidos.GetValueOrDefault(eu.Assinatura);
			Afirmar482("(K5) a ficha de quem eu conheco guarda o tamanho que ele escolheu", foto?.TamanhoVisto == Tamanho.Grande, $"{foto?.TamanhoVisto}");
			Afirmar482("(K5c) ...e a lista de quem enfrentar na mente o leva junto com a foto",
				makyo != null && MontarAListaDaMente(makyo).Exists(l => l.Id == eu.Assinatura && l.Tamanho == Tamanho.Grande), "");
			bool bancadas = CampeaoComAsBancadasDeTeste;
			CampeaoComAsBancadasDeTeste = true;
			CharacterSave? naEscolha = ParticipantesDoWipe412().FirstOrDefault(s => s.Nome == eu.Name);
			CampeaoComAsBancadasDeTeste = bancadas;
			Afirmar482("(K7b) ...e quem esta jogando entra na escolha do mais forte com o tamanho e a idade dele", naEscolha is { Porte: "Large", Idade: 14 },
				$"{naEscolha?.Porte ?? "(fora)"} {naEscolha?.Idade}");
			double devagar = 0;
			List<Protocol.AtributosState>? escuta = EscutaDeAtributos;
			List<string> falas;
			Protocol.AtributosState antes, depois;
			try
			{
				EscutaDeAtributos = [];
				eu.SigAtributos = "";
				MandarAtributos(eu);
				antes = EscutaDeAtributos[^1];
				double rapido = eu.Ficha.Rspeed;
				falas = Ouvir(() => { AdiantoDaIdadeDeTeste += Envelhecimento.MsPorAno; TickFichas(); });
				devagar = eu.Ficha.Rspeed / rapido;
				MandarAtributos(eu);
				depois = EscutaDeAtributos[^1];
			}
			finally { EscutaDeAtributos = escuta; }
			Afirmar482("(J4) COMPLETOU 15: vira adulto, Large, e fica sabendo", eu.Idade == 15 && eu.Ficha.tamanhoDeAgora == Tamanho.Grande
				&& Look482(eu) is (Tamanho.Grande, false, 0, 0)
				&& falas.Contains("Você completou 15 anos: o seu corpo agora é de adulto, no tamanho Large."),
					$"{eu.Idade} {eu.Ficha.tamanhoDeAgora} {Look482(eu)}: {string.Join(" / ", falas)}");
			Afirmar482("(J5) ...e a velocidade cai com o tamanho", devagar is > 0.4 and < 0.75, $"{devagar:0.###}");
			Afirmar482("(J6) A ABA STATS recebe o tamanho de agora e o escolhido, e a virada reenvia a ficha",
				antes is { Tamanho: Tamanho.Pequeno, TamanhoEscolhido: Tamanho.Grande } && depois is { Tamanho: Tamanho.Grande, TamanhoEscolhido: Tamanho.Grande },
				$"{antes.Tamanho}/{antes.TamanhoEscolhido} -> {depois.Tamanho}/{depois.TamanhoEscolhido}");
			var fio = new NetDataWriter();
			depois.Write(fio);
			var lida = Protocol.AtributosState.Read(new NetDataReader(fio.CopyData()));
			Afirmar482("(J7) ...pelo fio", lida is { Tamanho: Tamanho.Grande, TamanhoEscolhido: Tamanho.Grande, Idade: 15 },
				$"{lida.Tamanho}/{lida.TamanhoEscolhido}, {lida.Idade}");
			falas = Ouvir(() => { PorIdade(eu, 10); TickFichas(); });
			Afirmar482("(J8) O DESEJO DE JUVENTUDE devolve o corpo jovem, pequeno", eu.Ficha.tamanhoDeAgora == Tamanho.Pequeno && Look482(eu).Jovem
				&& falas.Contains("Você tem menos de 15 anos de novo: o seu corpo voltou a ser jovem, no tamanho Small."), string.Join(" / ", falas));
			PorIdade(eu, 30);
			falas = Ouvir(() => AvisarDoCalendarioNoLogin(eu, 1));
			PorIdade(eu, 16);
			List<string> daVolta = Ouvir(() => AvisarDoCalendarioNoLogin(eu, 3));
			Afirmar482("(J9) QUEM CRESCEU COM O JOGO FECHADO le o aviso ao entrar, e quem nao cresceu nao le",
				daVolta.Any(x => x.StartsWith("Você completou 15 anos", StringComparison.Ordinal)) && falas.Any(x => x.StartsWith("Um ano se passou",
					StringComparison.Ordinal))
				&& !falas.Any(x => x.StartsWith("Você completou", StringComparison.Ordinal)), $"{string.Join(" / ", daVolta)} || {string.Join(" / ", falas)}");
			eu.BebeRestanteS = 1;
			PorIdade(eu, 3);
			falas = Ouvir(() => Crescer(eu));
			Afirmar482("(J10) O BEBE QUE CRESCE le quando vem o corpo de adulto da raca dele", falas.Exists(x => x.EndsWith("vem aos 15 anos.",
				StringComparison.Ordinal)), string.Join(" / ", falas));
			eu.BebeRestanteS = 100;
			falas = Ouvir(() => { PorIdade(eu, 20); TickFichas(); AvisarDoCalendarioNoLogin(eu, 3); });
			eu.BebeRestanteS = 0;
			List<string> cresceu = Ouvir(() => Crescer(eu));
			Afirmar482("(J10b) O BEBE que passou da idade fora do jogo nao le que o corpo ja e de adulto, e ao crescer le o tamanho",
				!falas.Any(x => x.StartsWith("Você completou", StringComparison.Ordinal))
					&& cresceu.Contains("Você cresceu! Agora você tem a aparência que escolheu na criação, no tamanho Large."),
				$"{string.Join(" / ", falas)} || {string.Join(" / ", cresceu)}");

			// O CHEFE DE SAGA que ja esta num corpo de crianca (o Kid Boo): o 1,25x do mais forte e o mesmo antes e depois de o tamanho se afirmar
			PorIdade(eu, 30);
			// o mais forte de quem joga, e de atributo crescido: o cru do chefe tem piso (0,1), e o de um recem-nascido encosta nele
			eu.Ficha.BP = 1_000_000_000;
			(eu.Ficha.physoff, eu.Ficha.physdef, eu.Ficha.kioff, eu.Ficha.kidef, eu.Ficha.speed) = (8, 9, 10, 11, 12);
			eu.Ficha.Statify();
			Persistir(eu);
			CampeaoComAsBancadasDeTeste = true;
			CharacterSave? campeao = OMaisForteDoMundo()?.Save;
			Afirmar482("(J13) O CAMPEAO DO WIPE leva o tamanho da criacao", campeao?.Nome == eu.Name && campeao is { Porte: "Large", Raca: "Saiyan" },
				$"{campeao?.Nome} {campeao?.Raca} {campeao?.Porte}");
			Fighter aMinha = eu.Ficha;
			eu.CorpoDaPosse = CorpoDoHospede(eu, makyo!);
			(eu.Ficha, _) = CorpoEmprestado(eu, makyo!);
			eu.Ficha.BP = 5_000_000_000;
			campeao = OMaisForteDoMundo()?.Save;
			(eu.Ficha, eu.CorpoDaPosse) = (aMinha, null);
			ServerPlayer outroLado = ForjarDonoIc("Outro lado tm", "Saiyan", 30, morto: false, 900_000_000);
			Fundir(eu, outroLado, Jandirus.Core.Social.TipoDeFusao.Danca, estragada: false);
			(eu.Ficha.physoff, double fundidoTem) = (500, eu.Ficha.FuseBuff);
			CharacterSave? doFundido = OMaisForteDoMundo()?.Save;
			(double Buff, double Forca)? naHora = doFundido is { } achado ? (achado.Ficha.FuseBuff, achado.Ficha.physoff) : null;   // a ficha pode ser a viva
			if (FusaoDe(eu.Id) is { } umaSo) Separar(umaSo, "bancada");
			TirarCorpoIc(outroLado);
			CampeaoComAsBancadasDeTeste = bancadas;
			Afirmar482("(J13b) ...e o de quem esta dentro de outro corpo e o corpo dele, como esta no disco, e nao o emprestado",
				campeao?.Nome == eu.Name && campeao is { Porte: "Large", Raca: "Saiyan", Ficha.BP: 1_000_000_000 },
				$"{campeao?.Nome} {campeao?.Raca} {campeao?.Ficha.BP:0}");
			Afirmar482("(J13c) ...e o do fundido e o dele, sem o poder e os atributos da fusao", fundidoTem > 0 && naHora is (0, 8)
				&& doFundido!.Nome == eu.Name, $"{fundidoTem:0}: {doFundido?.Nome} {naHora}");
			ServerPlayer? boo = NascerNpc(Jandirus.Core.Npc.SagaDoBuu.Molde, eu.Zone, eu.Pos, 482_900);
			if (boo != null)
			{
				boo.Visual.Corpo = Jandirus.Core.Npc.SagaDoBuu.CorpoDoKidBoo;
				boo.Ficha.tamanhoDeAgora = null;
				DarODobroAoChefe(boo);
				double[] fixados = Seis482(boo.Ficha), alvo = [.. Seis482(eu.Ficha).Select(x => x * VezesOMaisForte)];
				AfirmarOTamanho(boo);
				boo.Ficha.Statify();
				double[] vale = Seis482(boo.Ficha);
				Afirmar482("(J12) O CHEFE PEQUENO fica com os atributos do molde: 25% acima do mais forte, com o tamanho ja afirmado",
					boo.Ficha.tamanhoDeAgora == Tamanho.Pequeno && Iguais482(fixados[..5], alvo[..5], 1e-6) && Iguais482(vale[..5], alvo[..5], 1e-6),
					$"{Escrito482(fixados)} | {Escrito482(vale)} | alvo {Escrito482(alvo)}");
				RemoverNpc(boo);
			}
			else Afirmar482("(J12) o Majin Boo nasceu", false);

			Persistir(eu);
			SlotInfo vaga = _store?.Carregar(Contas482[0]) is { } conta ? SlotsVisiveisDe(conta)[0] : default;
			fio = new NetDataWriter();
			vaga.Write(fio);
			var leitor = new NetDataReader(fio.CopyData());
			SlotInfo vagaLida = SlotInfo.Read(leitor);
			Afirmar482("(J11) A TELA DE PERSONAGENS recebe o tamanho escolhido", vagaLida is { Ocupado: true, Tamanho: Tamanho.Grande } && leitor.AvailableBytes == 0,
				$"{vagaLida.Nome} {vagaLida.Tamanho}");

			PorIdade(eu, 14);
			Persistir(eu);
			AdiantoDaIdadeDeTeste += Envelhecimento.MsPorAno;
			SlotInfo Carta(Action<CharacterSave>? mexer = null)
			{
				AccountSave a = _store!.Carregar(Contas482[0])!;
				mexer?.Invoke(a.Slots[0]!);
				var w = new NetDataWriter();
				SlotsVisiveisDe(a)[0].Write(w);
				return SlotInfo.Read(new NetDataReader(w.CopyData()));
			}
			SlotInfo umAnoDepois = Carta();
			Afirmar482("(J14) A CARTA DE QUEM SAIU AOS 14 e ficou um ano fora diz 15, a idade com que ele entra, e nada e gravado",
				umAnoDepois is { Idade: 15, Bebe: false } && _store!.Carregar(Contas482[0])!.Slots[0]!.Idade == 14, $"{umAnoDepois.Idade}");
			int doMorto = Carta(x => x.Ficha.dead = true).Idade, doPreso = Carta(x => x.Skills.Add(SkillTimeStoreG11)).Idade;
			string? noTrono = _tronos.GetValueOrDefault(Jandirus.Core.Ranks.KitDoDeus.Cargo);
			_tronos[Jandirus.Core.Ranks.KitDoDeus.Cargo] = Contas482[0];
			int doDeus = Carta().Idade;
			if (noTrono == null) _tronos.Remove(Jandirus.Core.Ranks.KitDoDeus.Cargo); else _tronos[Jandirus.Core.Ranks.KitDoDeus.Cargo] = noTrono;
			Afirmar482("(J14b) O MORTO nao envelhece na carta", doMorto == 14, $"{doMorto}");
			Afirmar482("(J14c) ...nem quem tem o Time Store", doPreso == 14, $"{doPreso}");
			Afirmar482("(J14d) ...nem o Deus da Destruicao", doDeus == 14, $"{doDeus}");
			SlotInfo doBebe = Carta(x => x.BebeRestanteS = 60);
			Afirmar482("(J14e) A CARTA DE UM BEBE diz que ele e bebe, sem perder o tamanho", doBebe is { Bebe: true, Tamanho: Tamanho.Grande },
				$"{doBebe.Bebe} {doBebe.Tamanho}");

			// O CORPO QUE FICA NO CHAO de quem mergulha na mente: a mesma cara, a mesma idade e o mesmo tamanho de quem saiu
			static byte[] Cara(byte[] pacote) => [.. pacote[..1], .. pacote[5..]];   // sem o id
			ServerPlayer carona = ForjarDonoIc("Carona tm", "Saiyan", 30, morto: false);
			(carona.Ficha.physoff, carona.Ficha.speed) = (90, 90);
			bool Mergulha() => LargarOCorpo(eu, DimensaoMental.De(eu.Id), DimensaoMental.PixelDe(DimensaoMental.CelDeQuemMedita), corpoProprio: true);
			void Funde() => Fundir(eu, carona, Jandirus.Core.Social.TipoDeFusao.Danca, estragada: false);
			void Separa() { if (FusaoDe(eu.Id) is { } f) Separar(f, "bancada"); }
			foreach ((string qual, Action vestir) in new (string, Action)[]
			{
				("um menino", () => { }), ("um bebe", () => eu.BebeRestanteS = 100),
				("um Neo Tuffle no corpo de outro", () => eu.CorpoDaPosse = CorpoDoHospede(eu, makyo!)),
				("quem imita outro", () => eu.Disfarce = CorpoDoHospede(eu, makyo!)),
				("um Majin com a roupa da vitima", () => eu.LookDoMajin = new() { Cabelo = "Yamcha" }), ("um fundido", Funde),
			})
			{
				vestir();
				AfirmarOTamanho(eu);
				eu.Ficha.Statify();
				bool saiu = Mergulha();
				ServerPlayer? noChao = eu.BonecoLargado;
				noChao?.Ficha.Statify();
				Afirmar482($"(J15) O CORPO NO CHAO de {qual} que mergulhou na mente tem a cara, os atributos e o tamanho dele", saiu && noChao != null
					&& Cara(PacoteDeAparencia(noChao).CopyData()).SequenceEqual(Cara(PacoteDeAparencia(eu).CopyData()))
					&& Iguais482(Seis482(noChao.Ficha)[..5], Seis482(eu.Ficha)[..5]),
					noChao == null ? "ficou"
						: $"{NomeVisivel(noChao)} {Look482(noChao)} {noChao.Ficha.tamanhoDeAgora} | {NomeVisivel(eu)} {Look482(eu)} {eu.Ficha.tamanhoDeAgora}");
				if (FusaoDe(eu.Id) != null)
				{
					Separa();
					Afirmar482("(J15b) ...e a cara da fusao sai do corpo no chao quando ela acaba com ele fora", noChao is { LookDeFusao: null, NomeDeFusao: "" }
						&& Cara(PacoteDeAparencia(noChao).CopyData()).SequenceEqual(Cara(PacoteDeAparencia(eu).CopyData())), noChao == null ? "" : NomeVisivel(noChao));
				}
				VoltarProCorpo(eu, "");
				(eu.BebeRestanteS, eu.CorpoDaPosse, eu.Disfarce, eu.LookDoMajin) = (0, null, null, null);
			}

			// ...E CRESCE COM ELE, na tela de quem esta do lado
			if (!makyo!.Zone.Equals(eu.Zone)) MoveToZone(makyo.Id, eu.Zone, eu.Pos + new Vec2(64, 0));
			foreach ((string qual, Action preparar, Action cresce) in new (string, Action, Action)[]
			{
				("de um bebe que cresce", () => { PorIdade(eu, 3); eu.BebeRestanteS = 1; }, () => { eu.BebeRestanteS = 0; Crescer(eu); }),
				("de um menino que faz 15", () => PorIdade(eu, 14), () => EnvelhecerMeses(eu, 10)),
				("de quem passa do auge", () => PorIdade(eu, 80), () => EnvelhecerMeses(eu, 10)),
			})
			{
				preparar();
				AfirmarOTamanho(eu);
				eu.Ficha.Statify();
				Mergulha();
				ServerPlayer fora = eu.BonecoLargado!;
				byte[] NoOutro() => c[1].Caras.GetValueOrDefault(fora.Id) ?? [];
				mesa.Bombeia(() => NoOutro().Length > 0, 4000);
				byte[] primeira = NoOutro();
				cresce();
				AfirmarOTamanho(eu);
				eu.Ficha.Statify();
				mesa.Bombeia(() => !NoOutro().SequenceEqual(primeira), 4000);
				byte[] minha = PacoteDeAparencia(eu).CopyData()[5..];
				Afirmar482($"(J16) O CORPO NO CHAO {qual} muda junto, e quem esta do lado ve", primeira.Length > 0 && !NoOutro().SequenceEqual(primeira)
					&& NoOutro().SequenceEqual(minha) && Iguais482(Seis482(fora.Ficha)[..5], Seis482(eu.Ficha)[..5]),
					$"{primeira.Length} bytes; {Look482(fora)} {fora.Ficha.tamanhoDeAgora} | {Look482(eu)} {eu.Ficha.tamanhoDeAgora}");
				VoltarProCorpo(eu, "");
			}

			// O QUE ESTA PRESO NA FICHA DO HOSPEDE SE DESFAZ NELA, por qualquer saida
			PorIdade(eu, 40);
			eu.Ficha.NeoTuffle = true;
			Fighter propria = eu.Ficha;
			void Cai() { eu.Ficha.KO = true; TickDasPosses(); }
			void Acende() => LigarBuff(eu, "tm", "tm", new() { ["Tkioff"] = 3 }, 2);
			void Escudo() => KiShield(eu);
			void DoKaioken() => Kaioken(eu, 10);
			void Miragens() { _miragensG14[eu.Id] = new() { ProximaEm = long.MaxValue }; eu.Combate.Deflexao += DeflexaoDasMiragensG14; }
			void Apaga()   // o que os tiques fazem com quem cai: o Kaio-ken sem o buff estoura, e as miragens vencem
			{
				DerrubarBuffs(eu);
				TickKaiokenG2();
				if (_escudoAtivo.ContainsKey(eu.Id)) KiShield(eu);
				TickG14();
			}
			bool Aceso() => BuffsDe(eu.Id).Count > 0 || _escudoAtivo.ContainsKey(eu.Id) || _miragensG14.ContainsKey(eu.Id);
			void PertoDeUmCaido()
			{
				(eu.Ficha.KO, eu.Ficha.med) = (false, false);
				makyo.Combate.Nocautear(60);
				CravarPosicao(eu, makyo.Pos);
			}
			foreach ((string qual, Action antesDeEntrar, Action la, Action sai) in new (string, Action, Action, Action)[]
			{
				("NO MEIO DE UMA FUSAO, quando o hospede sai do jogo", () => { }, Funde, () => SoltarDaPosse(makyo)),
				("NO TRANSE, por vontade", () => { }, () => { eu.Ficha.med = true; EntrarNaMente(eu); eu.Ficha.Ki = 1; }, () => SairDoCorpo(eu)),
				("DEPOIS DE UM ANO, quando o corpo cai", () => { }, () => EnvelhecerMeses(eu, 10), Cai),
				("COM UM BUFF ACESO LA DENTRO", () => { }, Acende, Cai), ("COM O KI SHIELD ACESO LA DENTRO", () => { }, Escudo, Cai),
				("depois de apagar la um buff ACESO ANTES", Acende, Apaga, Cai), ("depois de apagar la o Ki Shield ACESO ANTES", Escudo, Apaga, Cai),
				("COM O KAIO-KEN ACESO LA DENTRO", () => { }, DoKaioken, Cai), ("depois de apagar la o Kaio-ken ACESO ANTES", DoKaioken, Apaga, Cai),
				("COM AS MIRAGENS ACESAS LA DENTRO", () => { }, Miragens, Cai), ("depois de vencerem la as miragens ACESAS ANTES", Miragens, Apaga, Cai),
			})
			{
				PertoDeUmCaido();
				(propria.Ki, propria.fusion_cooldown_until) = (propria.MaxKi, 0);
				double[] Tudo() => [.. Cru482(propria), propria.Ki, propria.stamina, propria.Tkioff, propria.Tphysdef, propria.Tkidef, propria.DrainMod,
					propria.KaioPcnt, eu.Combate.Deflexao, .. eu.Combate.Corpo.Partes.Select(p => p.Vida)];
				double[] era = Tudo();
				int sabia = eu.Livro!.Aprendidas.Count();
				antesDeEntrar();
				propria.Ki = propria.MaxKi;   // o Ki Shield cobra
				bool aceso = Aceso();
				Possuir(eu);
				bool entrou = PosseDoTuffleDe(eu.Id) != null && eu.Ficha != propria;
				makyo.Social.Conhecidos.Remove(eu.Assinatura);
				Fotografar(makyo, eu, NowMs());
				Jandirus.Core.Social.Conhecido? lembra = makyo.Social.Conhecidos.GetValueOrDefault(eu.Assinatura);
				Afirmar482("(K5f) quem conhece o Neo Tuffle lembra dele com a raca e o tamanho dele, tambem dentro de outro corpo",
					lembra is { Raca: "Saiyan", TamanhoVisto: Tamanho.Grande }, $"{lembra?.Raca} {lembra?.TamanhoVisto}");
				la();
				bool preso = aceso || Aceso() || EstaFundido(eu.Id) || eu.BonecoLargado != null || eu.Ficha.Idade == makyo.Idade + 1;
				bool fundido = EstaFundido(eu.Id);
				sai();
				Apaga();   // o que o proximo nocaute faria
				Afirmar482($"(J17) O NEO TUFFLE QUE SAI DO CORPO {qual}: a ficha dele e a de antes, com a idade dele", entrou && preso && PosseDoTuffleDe(eu.Id) == null
					&& eu.Ficha == propria && Iguais482(era, Tudo()) && eu.Livro.Aprendidas.Count() == sabia && eu.BonecoLargado == null && !OcupadoPorFusao(eu.Id)
					&& !NaMente(eu) && propria.Idade == eu.Idade && !propria.dead && !makyo.Ficha.dead,
					$"entrou {entrou}, preso {preso}; {Escrito482(era)} -> {Escrito482(Tudo())}; {propria.Idade} {eu.Idade}");
				if (fundido)
					Afirmar482("(J17b) ...e a espera pra fundir de novo e dele tambem", propria.fusion_cooldown_until > NowMs(),
						$"{propria.fusion_cooldown_until - NowMs()}");
			}

			// NA MENTE NADA E REAL: quem cai la dentro acorda no corpo em que estava
			ServerPlayer copiado = ForjarDonoIc("Copiado tm", "Human", 30, morto: false);
			void Morre() => eu.Combate.Morrer(ignorarSeguro: true);
			foreach ((string qual, ServerPlayer hospede, Action entra, Action cai) in new (string, ServerPlayer, Action, Action)[]
			{
				("de um jogador caido", makyo, () => Possuir(eu), () => eu.Ficha.KO = true), ("de um caido, e morre nela", makyo, () => Possuir(eu), Morre),
				("tomado de vez", copiado, () => HospedarDeVez(eu, copiado), Morre),
			})
			{
				PertoDeUmCaido();
				(propria.Ki, propria.fusion_cooldown_until, hospede.Ficha.Ki) = (propria.MaxKi, NowMs() + 9_000_000, hospede.Ficha.MaxKi);
				static double[] Somado(Fighter f) => [f.Tkioff, f.Tphysdef, f.Tkidef, f.DrainMod];
				double[] deFabrica = Somado(propria), dele = Somado(hospede.Ficha);
				Acende();
				Escudo();
				LigarBuff(hospede, "tm", "tm", new() { ["Tkioff"] = 5 }, 3);   // o hospede cai com isto aceso, e o tique de 1 Hz ainda nao passou
				KiShield(hospede);
				bool aceso = Aceso() && _escudoAtivo.ContainsKey(hospede.Id);
				entra();
				Afirmar482($"(J18c) ...e o que o hospede do corpo {qual} tinha aceso apaga nele, e nao vai na copia", eu.Ficha != propria && !TemBuff(hospede, "tm")
					&& Iguais482(dele, Somado(eu.Ficha)) && Iguais482(dele, Somado(hospede.Ficha)) && !_escudoAtivo.ContainsKey(hospede.Id),
					$"{Escrito482(dele)} -> {Escrito482(Somado(eu.Ficha))}, nele {Escrito482(Somado(hospede.Ficha))}");
				Afirmar482($"(J18d) ...e a espera pra fundir entra com o Neo Tuffle no corpo {qual}", eu.Ficha != propria
					&& eu.Ficha.fusion_cooldown_until == propria.fusion_cooldown_until, $"{propria.fusion_cooldown_until} {eu.Ficha.fusion_cooldown_until}");
				Afirmar482($"(J18) O NEO TUFFLE QUE ENTRA NO CORPO {qual} apaga antes o que tinha aceso, na ficha dele", aceso && !Aceso() && eu.Ficha != propria
					&& Iguais482(deFabrica, Somado(propria)), $"{aceso} {Aceso()} {Escrito482(deFabrica)} -> {Escrito482(Somado(propria))}");
				ZoneKey daqui = eu.Zone;
				eu.Ficha.med = true;
				EntrarNaMente(eu);
				bool mergulhou = NaMente(eu);
				cai();
				TickDasPosses();
				bool segue = PosseDoTuffleDe(eu.Id) != null;
				TickCombate(Protocol.TickSeconds);   // o tique seguinte: as bordas do transe o trazem de volta antes de o prazo da morte vencer
				TickDasPosses();
				Afirmar482($"(J18b) ...e quem cai na mente la dentro acorda no corpo {qual}", mergulhou && segue && PosseDoTuffleDe(eu.Id) != null
					&& eu.Zone.Equals(daqui) && eu.Ficha is { KO: false, dead: false } && eu.Ficha != propria,
					$"{mergulhou} {segue} {eu.Zone.Name} {eu.Ficha.KO} {eu.Ficha.dead}");
				if (PosseDoTuffleDe(eu.Id) != null) SairDoCorpo(eu);
				(eu.Ficha.dead, eu.Ficha.mergulho_bloqueado_ate) = (false, 0);
			}
			TirarCorpoIc(copiado);

			// A VELHICE DO CORPO EMPRESTADO e a do hospede, e passa por cima do seguro da Aura of Destruction
			PertoDeUmCaido();
			Func<Jandirus.Core.Combat.CombatState, bool>? seguro = makyo.Combate.NegarMorte;
			makyo.Combate.NegarMorte = _ => true;
			Possuir(eu);
			List<string> doFim = Ouvir(() => { MorrerDeVelhice(eu); TickDasPosses(); });
			Afirmar482("(J19) O CORPO QUE MORRE DE VELHICE com o Neo Tuffle dentro e o do hospede: ele morre, e sem volta; o Neo Tuffle sai vivo",
				makyo.Ficha is { dead: true, aged_out: true } && eu.Ficha == propria && propria is { dead: false, aged_out: false }
				&& doFim.Contains($"{makyo.Name} morre de velhice."),
				$"{makyo.Ficha.dead} {makyo.Ficha.aged_out} | {propria.dead} {propria.aged_out} | {string.Join(" / ", doFim)}");
			makyo.Combate.NegarMorte = seguro;
			TirarCorpoIc(carona);
		}
		finally
		{
			for (int i = 0; i < c.Length; i++) mesa.SaiDoJogo(c[i], Contas482[i]);
			ApagarContas482();
		}
	}

	private void Traducao482()
	{
		GD.Print("[tamanho] -- T) os textos novos em ingles --");
		var t = Jandirus.Core.Lingua.Tradutor.DoJson(Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json"));
		string[] textos =
		[
			"TAMANHO DO CORPO", "Medium (padrão)", "Small (ágil)", "Large (gigante)",
			"Um pouco menor. Acerta, esquiva, corre e recupera fôlego com mais facilidade. Em troca, corte severo em força e resistência física.",
			"Um pouco maior. Resistência e força enormes. Em troca, mais lento, recupera devagar e é mais fácil de acertar.",
			"O tamanho vale no corpo de adulto. Até completar 15 anos, o personagem é sempre Small. Algumas formas deixam o corpo Large enquanto duram.",
			"O tamanho vale no corpo de adulto. Até completar 3 anos, o personagem é sempre Small.", "Esta raça já nasce com o corpo de adulto.",
			"Saiyan  ·  1 ano", "1 ano  ·  ainda crescendo", "1 ano e 3 meses -- faz 2 em até 4 h 12 min", "Você faz 1 ano.",
			"Um ano se passou enquanto você esteve fora: você tem 1 ano agora.",
			"Até completar 15 anos, o personagem usa o corpo jovem, no tamanho Small.",
			"Muda só a prévia. No jogo, o personagem usa o corpo jovem até completar 3 anos.",
			"Small  ·  corpo de criança", "Large  ·  pela forma",
			"Você tem menos de 15 anos de novo: o seu corpo voltou a ser jovem, no tamanho Small.",
			"Você completou 15 anos: o seu corpo agora é de adulto, no tamanho Large.",
			"Você cresceu! Agora você tem a aparência que escolheu na criação, no corpo jovem. O corpo de adulto, no tamanho que você escolheu, vem aos 15 anos.",
			"Você cresceu! Agora você tem a aparência que escolheu na criação, no tamanho Large.",
			"10 anos -- e um corpo tão novo carrega 9% menos poder",
			"os anos escorrem de você: o seu corpo volta a ter 10. (e um corpo tão novo carrega menos poder que um adulto -- você escolheu isso.)",
			"Começa fraco. Sem variação de linhagem. O corpo é sempre Small.", "Até completar 18 anos, o personagem é sempre Small.",
			"voce oferece a Fulano voltar a 1 ano. Agora e com Fulano.", "Fulano aceitou, e voltou a 1 ano.", "Fulano oferece devolver o seu corpo a 1 ano.",
			"Fulano oferece devolver voce a 1 ano de idade. (aceite ou recuse na aba Other, em 60s)", "voce se parte em dois de novo (o Neo Tuffle saiu do corpo).",
			"  conta 'x' slot 1 · Saiyan/Normal · Male · 1 ano",
			"PARE E LEIA. Aceitar isto APAGA Fulano -- Namekian, 1 ano -- para sempre. Ele nao vira passageiro, nao volta depois e nao pode ser revivido: ele "
			+ "deixa de existir, e Beltrano fica com o poder dele. A sua CONTA continua sua, e voce podera criar outro personagem no lugar. Se e isso mesmo "
			+ "que voce quer, confirme DE NOVO em 30 segundos.",
		];
		foreach (string pt in textos)
		{
			string en = t.Traduzir(pt);
			Afirmar482($"(T) em ingles: {pt[..Math.Min(pt.Length, 60)]}", (en != pt || pt.StartsWith("Medium (p", StringComparison.Ordinal) && en.Contains("standard"))
				&& !t.ParecePortugues(en) && !en.Contains('{'), en);
		}
	}
}
