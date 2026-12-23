// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Sections;

/// <summary>
/// Tests of the maintenance of the sections when slides change (T07.03.03, FR-DOM-141, FR-DOM-148, FR-DOM-025, FR-DOM-024, spec 07
/// section 6.5, INV-DOM-5) and the property test of TR-DOM-004: random sequences of slide and section operations, checked after every
/// step against a model that holds the sections as plain lists of slide numbers. The model applies the rules of the spec directly (a
/// slide joins the section of its predecessor, a section is split at a slide, and so on) and knows nothing of runs, starts or counts.
/// A part of the steps run inside a transaction that is rolled back, which must restore the exact state.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-141")]
[Requirement("FR-DOM-148")]
[Requirement("FR-DOM-025")]
[Requirement("FR-DOM-024")]
[Requirement("TR-DOM-004")]
public sealed class SectionPropertyTests
{
    private const int Sequences = 10_000;
    private const int StepsPerSequence = 14;
    private const int MaxSlides = 12;

    // ---- Slide changes: the rules of spec 07 section 6.5 ----

    [TestMethod]
    public void InsertedSlide_JoinsTheSectionOfThePreviousSlide()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        using (presentation)
        {
            Slide[] slides = SectionTestSupport.AddSlides(presentation, 4);
            _ = presentation.Sections.Add("A", slides[0]);
            _ = presentation.Sections.Add("B", slides[2]);
            Dictionary<Slide, int> labels = SectionTestSupport.Label(slides);

            Slide inBetween = SectionTestSupport.InsertSlide(presentation, 2);
            labels[inBetween] = 4;

            // The slide at position 2 follows slide 1 of section A, so it joins A although slide 2 started B.
            Assert.AreEqual("0 1 4 2 3", SectionTestSupport.Order(presentation, labels));
            Assert.AreEqual("A=[0,1,4] B=[2,3]", SectionTestSupport.Sections(presentation, labels));
            Assert.AreSame(presentation.Sections[0], inBetween.Section);
        }
    }

    [TestMethod]
    public void InsertedSlide_AtTheStart_JoinsTheFirstSection_AndAtTheEnd_TheLastOne()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        using (presentation)
        {
            Slide[] slides = SectionTestSupport.AddSlides(presentation, 4);
            _ = presentation.Sections.Add("A", slides[0]);
            _ = presentation.Sections.Add("B", slides[2]);
            Dictionary<Slide, int> labels = SectionTestSupport.Label(slides);

            labels[SectionTestSupport.InsertSlide(presentation, 0)] = 4;
            labels[SectionTestSupport.InsertSlide(presentation, presentation.Slides.Count)] = 5;

            Assert.AreEqual("4 0 1 2 3 5", SectionTestSupport.Order(presentation, labels));
            Assert.AreEqual("A=[4,0,1] B=[2,3,5]", SectionTestSupport.Sections(presentation, labels));
        }
    }

    [TestMethod]
    public void InsertedSlide_AtTheStart_JoinsTheFirstSectionEvenWhenItIsEmpty()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        using (presentation)
        {
            Slide[] slides = SectionTestSupport.AddSlides(presentation, 2);
            _ = presentation.Sections.Add("A", slides[0]);
            _ = presentation.Sections.AddEmpty("E", 0);
            Dictionary<Slide, int> labels = SectionTestSupport.Label(slides);

            labels[SectionTestSupport.InsertSlide(presentation, 0)] = 2;

            Assert.AreEqual("E=[2] A=[0,1]", SectionTestSupport.Sections(presentation, labels));
        }
    }

    [TestMethod]
    public void InsertedSlide_IntoPresentationWithEmptySectionsOnly_JoinsTheFirstSection()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        using (presentation)
        {
            _ = presentation.Sections.AddEmpty("E1", 0);
            _ = presentation.Sections.Append("E2");

            Slide slide = SectionTestSupport.AddSlide(presentation);

            Assert.AreSame(presentation.Sections[0], slide.Section);
            Assert.AreEqual(1, presentation.Sections[0].Slides.Count);
            Assert.AreEqual(0, presentation.Sections[1].Slides.Count);
            Assert.IsTrue(presentation.Sections.Index.IsConsistent(1));
        }
    }

    [TestMethod]
    public void InsertedSlides_WithoutSections_StayWithoutSections()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        using (presentation)
        {
            Slide[] slides = SectionTestSupport.AddSlides(presentation, 3);
            Slide inserted = SectionTestSupport.InsertSlide(presentation, 1);

            Assert.AreEqual(0, presentation.Sections.Count);
            Assert.IsNull(inserted.Section);
            Assert.IsNull(slides[0].Section);
        }
    }

    [TestMethod]
    public void RemovedSlide_LeavesItsSection_AndAnEmptiedSectionStays()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        using (presentation)
        {
            Slide[] slides = SectionTestSupport.AddSlides(presentation, 4);
            _ = presentation.Sections.Add("A", slides[0]);
            _ = presentation.Sections.Add("B", slides[1]);
            _ = presentation.Sections.Add("C", slides[2]);
            Dictionary<Slide, int> labels = SectionTestSupport.Label(slides);

            _ = presentation.Slides.DetachAt(1);

            Assert.AreEqual("0 2 3", SectionTestSupport.Order(presentation, labels));
            Assert.AreEqual("A=[0] B=[] C=[2,3]", SectionTestSupport.Sections(presentation, labels));
            Assert.IsNull(slides[1].Section);
        }
    }

    [TestMethod]
    public void MovedSlide_JoinsTheSectionOfItsNewPredecessor()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        using (presentation)
        {
            Slide[] slides = SectionTestSupport.AddSlides(presentation, 6);
            _ = presentation.Sections.Add("A", slides[0]);
            _ = presentation.Sections.Add("B", slides[2]);
            _ = presentation.Sections.Add("C", slides[4]);
            Dictionary<Slide, int> labels = SectionTestSupport.Label(slides);

            // Slide 0 moves behind slide 2: its new predecessor is in B.
            _ = presentation.Slides.MoveItem(0, 2);
            Assert.AreEqual("1 2 0 3 4 5", SectionTestSupport.Order(presentation, labels));
            Assert.AreEqual("A=[1] B=[2,0,3] C=[4,5]", SectionTestSupport.Sections(presentation, labels));

            // Slide 4 moves to the front: it joins the first section.
            _ = presentation.Slides.MoveItem(4, 0);
            Assert.AreEqual("4 1 2 0 3 5", SectionTestSupport.Order(presentation, labels));
            Assert.AreEqual("A=[4,1] B=[2,0,3] C=[5]", SectionTestSupport.Sections(presentation, labels));

            // Slide 5, the last one, moves in front of slide 3: its new predecessor is slide 0 in B.
            _ = presentation.Slides.MoveItem(5, 4);
            Assert.AreEqual("4 1 2 0 5 3", SectionTestSupport.Order(presentation, labels));
            Assert.AreEqual("A=[4,1] B=[2,0,5,3] C=[]", SectionTestSupport.Sections(presentation, labels));
        }
    }

    [TestMethod]
    public void MovedSlide_WithinItsSection_ChangesNoMembership()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        using (presentation)
        {
            Slide[] slides = SectionTestSupport.AddSlides(presentation, 5);
            _ = presentation.Sections.Add("A", slides[0]);
            _ = presentation.Sections.Add("B", slides[3]);
            Dictionary<Slide, int> labels = SectionTestSupport.Label(slides);

            _ = presentation.Slides.MoveItem(0, 2);
            _ = presentation.Slides.MoveItem(3, 4);

            Assert.AreEqual("1 2 0 4 3", SectionTestSupport.Order(presentation, labels));
            Assert.AreEqual("A=[1,2,0] B=[4,3]", SectionTestSupport.Sections(presentation, labels));
        }
    }

    [TestMethod]
    public void SlideChanges_RollBackExactly()
    {
        var operations = new List<(string Name, Action<Presentation> Run)>
        {
            ("insert in the middle", p => SectionTestSupport.InsertSlide(p, 2)),
            ("insert at the start", p => SectionTestSupport.InsertSlide(p, 0)),
            ("insert at the end", p => SectionTestSupport.InsertSlide(p, p.Slides.Count)),
            ("remove", p => p.Slides.DetachAt(1)),
            ("remove the last slide of a section", p => p.Slides.DetachAt(3)),
            ("move forward", p => p.Slides.MoveItem(0, 4)),
            ("move backward", p => p.Slides.MoveItem(5, 1)),
            ("clear", p => p.Slides.DetachAll()),
        };

        foreach ((string name, Action<Presentation> run) in operations)
        {
            Presentation presentation = SectionTestSupport.NewPresentation();
            using (presentation)
            {
                Slide[] slides = SectionTestSupport.AddSlides(presentation, 6);
                _ = presentation.Sections.Add("A", slides[0]);
                _ = presentation.Sections.Add("B", slides[2]);
                _ = presentation.Sections.Add("C", slides[4]);
                Dictionary<Slide, int> labels = SectionTestSupport.Label(slides);
                string order = SectionTestSupport.Order(presentation, labels);
                string sections = SectionTestSupport.Sections(presentation, labels);
                long version = presentation.Version;

                using var transaction = DeckTransaction.Begin(presentation);
                run(presentation);
                Assert.IsTrue(transaction.IsReversible, name);
                Assert.AreEqual(version + 1, presentation.Version, name + ": one change is one version bump.");
                transaction.Rollback();

                Assert.AreEqual(order, SectionTestSupport.Order(presentation, labels), name);
                Assert.AreEqual(sections, SectionTestSupport.Sections(presentation, labels), name);
                Assert.IsTrue(presentation.Sections.Index.IsConsistent(presentation.Slides.Count), name);
                Assert.AreEqual(version + 2, presentation.Version, name + ": the rollback is one more recorded change.");
            }
        }
    }

    [TestMethod]
    public void SlideChanges_AreOneVersionBumpEach()
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        using (presentation)
        {
            Slide[] slides = SectionTestSupport.AddSlides(presentation, 4);
            _ = presentation.Sections.Add("A", slides[0]);
            _ = presentation.Sections.Add("B", slides[2]);

            long version = presentation.Version;
            _ = SectionTestSupport.InsertSlide(presentation, 2);
            Assert.AreEqual(version + 1, presentation.Version, "insert");
            _ = presentation.Slides.MoveItem(0, 3);
            Assert.AreEqual(version + 2, presentation.Version, "move");
            _ = presentation.Slides.DetachAt(1);
            Assert.AreEqual(version + 3, presentation.Version, "remove");
        }
    }

    // ---- The property test (TR-DOM-004) ----

    [TestMethod]
    [Timeout(TestTimeouts.Slow)] // 10,000 sequences.
    public void RandomSequencesOfSlideAndSectionOperations_KeepTheSectionsConsistent()
    {
        for (int sequence = 0; sequence < Sequences; sequence++)
        {
            RunSequence(sequence);
        }
    }

    private static void RunSequence(int sequence)
    {
        var random = new Random(sequence);
        var log = new List<string>();
        Presentation presentation = SectionTestSupport.NewPresentation();
        using (presentation)
        {
            var labels = new Dictionary<Slide, int>(ReferenceEqualityComparer.Instance);
            var slidesByLabel = new List<Slide>();
            var model = new SectionModel();
            int initial = random.Next(0, 6);
            for (int i = 0; i < initial; i++)
            {
                Slide slide = SectionTestSupport.AddSlide(presentation);
                labels[slide] = slidesByLabel.Count;
                model.Insert(model.Count, slidesByLabel.Count);
                slidesByLabel.Add(slide);
            }

            AssertMatches(presentation, model, labels, sequence, log);
            for (int step = 0; step < StepsPerSequence; step++)
            {
                bool rollBack = random.Next(5) == 0;
                string before = model.Describe();
                string description = ApplyRandomOperation(random, presentation, model, labels, slidesByLabel, rollBack);
                log.Add((rollBack ? "[rolled back] " : string.Empty) + description);
                if (rollBack)
                {
                    Assert.AreEqual(before, model.Describe(), "The model must not change for a rolled back step.");
                }

                AssertMatches(presentation, model, labels, sequence, log);
            }
        }
    }

    // Applies one random valid operation to the presentation and the model; when `rollBack` is set, the presentation operation runs in
    // a transaction that is rolled back and the model stays as it is.
    private static string ApplyRandomOperation(
        Random random,
        Presentation presentation,
        SectionModel model,
        Dictionary<Slide, int> labels,
        List<Slide> slidesByLabel,
        bool rollBack)
    {
        int slideCount = model.Count;
        int sectionCount = model.SectionCount;
        int choice = random.Next(100);
        Action<Presentation> run;
        Action applyToModel;
        string description;
        if (choice < 14 && slideCount < MaxSlides)
        {
            int position = random.Next(slideCount + 1);
            Slide created = SectionTestSupport.NewSlide(presentation);
            int label = slidesByLabel.Count;
            description = "insert slide " + label + " at " + position;
            run = p => p.Slides.AttachAt(position, created);
            applyToModel = () =>
            {
                labels[created] = label;
                slidesByLabel.Add(created);
                model.Insert(position, label);
            };
        }
        else if (choice < 24 && slideCount > 0)
        {
            int position = random.Next(slideCount);
            description = "remove slide at " + position;
            run = p => p.Slides.DetachAt(position);
            applyToModel = () => model.Remove(position);
        }
        else if (choice < 38 && slideCount > 1)
        {
            int from = random.Next(slideCount);
            int to = random.Next(slideCount);
            description = "move slide " + from + " to " + to;
            run = p => p.Slides.MoveItem(from, to);
            applyToModel = () => model.Move(from, to);
        }
        else if (choice < 52 && slideCount > 0)
        {
            int position = random.Next(slideCount);
            string name = "S" + random.Next(1000);
            description = "add section " + name + " at slide " + position;
            run = p => p.Sections.Add(name, p.Slides[position]);
            applyToModel = () => model.AddSection(name, position);
        }
        else if (choice < 60)
        {
            int index = random.Next(model.ValidEmptyIndexCount + 1);
            string name = "E" + random.Next(1000);
            description = "add empty section " + name + " at " + index;
            run = p => p.Sections.AddEmpty(name, index);
            applyToModel = () => model.AddEmpty(name, index);
        }
        else if (choice < 64)
        {
            string name = "P" + random.Next(1000);
            description = "append section " + name;
            run = p => p.Sections.Append(name);
            applyToModel = () => model.AddEmpty(name, model.ValidEmptyIndexCount);
        }
        else if (choice < 76 && sectionCount > 0)
        {
            int index = random.Next(sectionCount);
            bool delete = random.Next(3) == 0;
            description = (delete ? "delete section " : "remove section ") + index;
            run = p => p.Sections.Remove(p.Sections[index], delete ? SectionRemoval.DeleteSlides : SectionRemoval.KeepSlides);
            applyToModel = () => model.RemoveSection(index, delete);
        }
        else if (choice < 86 && sectionCount > 0)
        {
            int index = random.Next(sectionCount);
            int newIndex = random.Next(sectionCount);
            description = "move section " + index + " to " + newIndex;
            run = p => p.Sections.Move(p.Sections[index], newIndex);
            applyToModel = () => model.MoveSection(index, newIndex);
        }
        else if (choice < 97 && sectionCount > 0 && slideCount > 0)
        {
            int count = random.Next(1, Math.Min(slideCount, 5) + 1);
            var picked = new List<int>();
            while (picked.Count < count)
            {
                int position = random.Next(slideCount);
                if (!picked.Contains(position))
                {
                    picked.Add(position);
                }
            }

            int target = random.Next(sectionCount);
            int kept = model.SectionSlideCount(target) - picked.Count(position => model.SectionOf(position) == target);
            int? at = random.Next(4) == 0 ? null : random.Next(kept + 1);
            description = "move slides at [" + string.Join(',', picked) + "] to section " + target + " at " + (at?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "end");
            Slide[] chosen = [.. picked.Select(position => presentation.Slides[position])];
            run = p => p.Sections.MoveSlides(chosen, p.Sections[target], at);
            applyToModel = () => model.MoveSlides(picked, target, at);
        }
        else
        {
            description = "clear sections";
            run = p => p.Sections.Clear();
            applyToModel = model.ClearSections;
        }

        if (rollBack)
        {
            using var transaction = DeckTransaction.Begin(presentation);
            run(presentation);
            Assert.IsTrue(transaction.IsReversible, description);
            transaction.Rollback();
        }
        else
        {
            long version = presentation.Version;
            run(presentation);
            applyToModel();
            if (presentation.Version != version + 1 && presentation.Version != version)
            {
                Assert.Fail("An operation must be at most one version bump: " + description + " changed the version from " + version + " to " + presentation.Version + ".");
            }
        }

        return description;
    }

    private static void AssertMatches(Presentation presentation, SectionModel model, Dictionary<Slide, int> labels, int sequence, List<string> log)
    {
        string expectedOrder = model.OrderText();
        var actual = new StringBuilder();
        foreach (Slide slide in presentation.Slides)
        {
            if (actual.Length > 0)
            {
                _ = actual.Append(' ');
            }

            _ = actual.Append(labels[slide]);
        }

        string expectedSections = model.Describe();
        string actualSections = SectionTestSupport.Sections(presentation, labels);
        bool consistent = presentation.Sections.Index.IsConsistent(presentation.Slides.Count);
        bool lookupsMatch = LookupsMatch(presentation, model, labels);
        if (expectedOrder != actual.ToString() || expectedSections != actualSections || !consistent || !lookupsMatch)
        {
            Assert.Fail(
                "Sequence " + sequence + " after step " + log.Count + ": expected order [" + expectedOrder + "] and sections " + expectedSections
                + " but found [" + actual + "] and " + actualSections + "; consistent=" + consistent + ", lookups=" + lookupsMatch
                + ". Steps: " + string.Join("; ", log));
        }
    }

    // Slide.Section of every slide is the section the model puts it in, by reference and by position.
    private static bool LookupsMatch(Presentation presentation, SectionModel model, Dictionary<Slide, int> labels)
    {
        int position = 0;
        foreach (Slide slide in presentation.Slides)
        {
            int expected = model.SectionOf(position);
            Section? found = slide.Section;
            if (expected < 0)
            {
                if (found is not null)
                {
                    return false;
                }
            }
            else if (!ReferenceEquals(found, presentation.Sections[expected]) || labels[slide] != model.SlideAt(position))
            {
                return false;
            }

            position++;
        }

        return true;
    }

    /// <summary>
    /// The sections and the slides as plain lists of slide numbers, with the rules of spec 07 sections 4.8 and 6.5 written out
    /// directly. Without sections the slides are one list; with sections each section holds its own list and the slide order is their
    /// concatenation.
    /// </summary>
    private sealed class SectionModel
    {
        private readonly List<int> _flat = [];
        private readonly List<(string Name, List<int> Slides)> _sections = [];
        private bool _hasSections;

        internal int Count => _hasSections ? _sections.Sum(section => section.Slides.Count) : _flat.Count;

        internal int SectionCount => _hasSections ? _sections.Count : 0;

        // The largest index AddEmpty accepts: the number of sections, counting the default section that a presentation with slides gets.
        internal int ValidEmptyIndexCount => _hasSections ? _sections.Count : (_flat.Count > 0 ? 1 : 0);

        internal int SectionSlideCount(int section)
        {
            return _sections[section].Slides.Count;
        }

        internal int SlideAt(int position)
        {
            return Flatten()[position];
        }

        // The section number of the slide at `position`, or -1 without sections.
        internal int SectionOf(int position)
        {
            if (!_hasSections)
            {
                return -1;
            }

            int seen = 0;
            for (int i = 0; i < _sections.Count; i++)
            {
                seen += _sections[i].Slides.Count;
                if (position < seen)
                {
                    return i;
                }
            }

            return -1;
        }

        internal string OrderText()
        {
            return string.Join(' ', Flatten());
        }

        internal string Describe()
        {
            if (!_hasSections)
            {
                return "none";
            }

            return string.Join(' ', _sections.Select(section => section.Name + "=[" + string.Join(',', section.Slides) + "]"));
        }

        // FR-DOM-148: the slide joins the section of the slide before it, or the first section at position 0.
        internal void Insert(int position, int label)
        {
            if (!_hasSections)
            {
                _flat.Insert(position, label);
                return;
            }

            if (position == 0)
            {
                _sections[0].Slides.Insert(0, label);
                return;
            }

            (int section, int offset) = Locate(position - 1);
            _sections[section].Slides.Insert(offset + 1, label);
        }

        internal void Remove(int position)
        {
            if (!_hasSections)
            {
                _flat.RemoveAt(position);
                return;
            }

            (int section, int offset) = Locate(position);
            _sections[section].Slides.RemoveAt(offset);
        }

        // FR-DOM-025 and spec 07 section 6.5: out of its section, then in at the new position as an insertion.
        internal void Move(int from, int to)
        {
            if (from == to)
            {
                return;
            }

            int label = SlideAt(from);
            Remove(from);
            Insert(to, label);
        }

        // FR-DOM-142.
        internal void AddSection(string name, int position)
        {
            if (!_hasSections)
            {
                List<int> all = [.. _flat];
                _flat.Clear();
                _hasSections = true;
                if (position > 0)
                {
                    _sections.Add(("Default Section", all[..position]));
                }

                _sections.Add((name, all[position..]));
                return;
            }

            (int section, int offset) = Locate(position);
            List<int> host = _sections[section].Slides;
            List<int> tail = host[offset..];
            host.RemoveRange(offset, host.Count - offset);
            _sections.Insert(section + 1, (name, tail));
        }

        // FR-DOM-143.
        internal void AddEmpty(string name, int index)
        {
            Materialize();
            _sections.Insert(index, (name, []));
        }

        // FR-DOM-144 and FR-DOM-145.
        internal void RemoveSection(int index, bool deleteSlides)
        {
            List<int> slides = _sections[index].Slides;
            if (deleteSlides)
            {
                _sections.RemoveAt(index);
            }
            else if (_sections.Count == 1)
            {
                _flat.AddRange(slides);
                _sections.RemoveAt(index);
            }
            else if (index > 0)
            {
                _sections[index - 1].Slides.AddRange(slides);
                _sections.RemoveAt(index);
            }
            else
            {
                _sections[1].Slides.InsertRange(0, slides);
                _sections.RemoveAt(0);
            }

            if (_sections.Count == 0)
            {
                _hasSections = false;
            }
        }

        // FR-DOM-146.
        internal void MoveSection(int index, int newIndex)
        {
            (string Name, List<int> Slides) section = _sections[index];
            _sections.RemoveAt(index);
            _sections.Insert(newIndex, section);
        }

        // FR-DOM-147: the moved slides keep their presentation order and are placed at `at` among the slides the target keeps.
        internal void MoveSlides(List<int> positions, int target, int? at)
        {
            List<int> flat = Flatten();
            var moved = new List<int>();
            foreach (int position in positions.OrderBy(position => position))
            {
                moved.Add(flat[position]);
            }

            foreach ((string Name, List<int> Slides) section in _sections)
            {
                _ = section.Slides.RemoveAll(moved.Contains);
            }

            List<int> targetSlides = _sections[target].Slides;
            targetSlides.InsertRange(at ?? targetSlides.Count, moved);
        }

        internal void ClearSections()
        {
            if (!_hasSections)
            {
                return;
            }

            _flat.AddRange(Flatten());
            _sections.Clear();
            _hasSections = false;
        }

        private void Materialize()
        {
            if (_hasSections)
            {
                return;
            }

            _hasSections = true;
            if (_flat.Count > 0)
            {
                _sections.Add(("Default Section", [.. _flat]));
                _flat.Clear();
            }
        }

        private List<int> Flatten()
        {
            if (!_hasSections)
            {
                return [.. _flat];
            }

            var all = new List<int>();
            foreach ((string Name, List<int> Slides) section in _sections)
            {
                all.AddRange(section.Slides);
            }

            return all;
        }

        // The section and the offset in it of the slide at `position`.
        private (int Section, int Offset) Locate(int position)
        {
            int seen = 0;
            for (int i = 0; i < _sections.Count; i++)
            {
                int count = _sections[i].Slides.Count;
                if (position < seen + count)
                {
                    return (i, position - seen);
                }

                seen += count;
            }

            throw new InvalidOperationException("The model has no slide at " + position + ".");
        }
    }
}
