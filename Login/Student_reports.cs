using ClosedXML.Excel;
using DocumentFormat.OpenXml.Wordprocessing;
using System;
using System.Data;
using System.Windows.Forms;
using System.Windows.Forms.VisualStyles;

namespace Login
{
    public partial class Student_reports : UserControl
    {
        public Student_reports()
        {
            InitializeComponent();
        }


        int Ty()
        {
            return swich1.Visible ? 1 : 0;
        }

        static string alarms(int absences, DataRow limits)
        {
            if (absences >= Convert.ToInt32(limits["a5"]))
                return "فصل";
            else if (absences >= Convert.ToInt32(limits["a4"]))
                return "انذار نهائي";
            else if (absences >= Convert.ToInt32(limits["a3"]))
                return "انذار ثاني";
            else if (absences >= Convert.ToInt32(limits["a2"]))
                return "انذار اول";
            else if (absences >= Convert.ToInt32(limits["a1"]))
                return "تنبيه";
            return string.Empty;
        }

        private void swich2_Click(object sender, EventArgs e)
        {
            swich1.Visible = !swich1.Visible;
            swich2.Visible = !swich2.Visible;
            Student_reports_Load(null,null);
        }

        private void swich1_Click(object sender, EventArgs e)
        {
            swich1.Visible = !swich1.Visible;
            swich2.Visible = !swich2.Visible;
            Student_reports_Load(null, null);

        }

        private void Student_reports_Load(object sender, EventArgs e)
        {
            Table.Columns.Clear();
            // Three queries in total (not one per cell): students, dates, and all marks.
            DataTable dt = DB_Functions.loadData("select DISTINCT stuID as id,Name from studata where Type =@p0 order by Name", Ty());
            dt.Columns.Add("result", typeof(int));
            dt.Columns.Add("state");
            foreach (DataRow dr in DB_Functions.loadData("select DISTINCT Date from studata where Type =@p0 order by Date", Ty()).Rows)
                dt.Columns.Add(dr[0].ToString());
            dt.PrimaryKey = new[] { dt.Columns["id"] };

            DataRow limits = DB_Functions.loadData("select a1,a2,a3,a4,a5 from Alarms").Rows[0];
            foreach (DataRow row in dt.Rows)
                row["result"] = 0;
            foreach (DataRow mark in DB_Functions.loadData("select stuID, Date, PA from studata where Type =@p0", Ty()).Rows)
            {
                DataRow row = dt.Rows.Find(mark["stuID"]);
                if (row == null) continue;
                bool present = Convert.ToInt64(mark["PA"]) != 0;
                row[mark["Date"].ToString()] = present ? "✓" : "✗";
                if (!present)
                    row["result"] = (int)row["result"] + 1;
            }
            foreach (DataRow row in dt.Rows)
                row["state"] = alarms((int)row["result"], limits);
            Table.DataSource= dt;
            Table.Columns["id"].Visible = false;
            for (int i = 0;i<Table.ColumnCount;i++)
                Table.Columns[i].ReadOnly = true;
            Table.Columns["Name"].HeaderText="اسم الطالب";
            Table.Columns["result"].HeaderText = "مجموع الغياب";
            Table.Columns["state"].HeaderText = "الحالة";

        }



        

        private void textBoxSearch_TextChanged(object sender, EventArgs e)
        {
            (Table.DataSource as DataTable).DefaultView.RowFilter = "[Name] like '" + FilterText.Escape(textBoxSearch.Text) + "%'";
        }

        private void button1_Click(object sender, EventArgs e)
        {
            alarms form = new alarms();
            form.ShowDialog();
            Student_reports_Load(null, null);
        }

        /// <summary>Writes the report to an .xlsx file. Works on a copy, so the table on screen is untouched.</summary>
        internal static void ExportToExcel(DataTable shown, string path)
        {
            DataTable dt = shown.Copy();
            dt.PrimaryKey = null;
            dt.Columns.Remove("id");
            dt.Columns["Name"].ColumnName = "اسم الطالب";
            dt.Columns["result"].ColumnName = "مجموع الغياب";
            dt.Columns["state"].ColumnName = "الحالة";
            using (XLWorkbook wk = new XLWorkbook())
            {
                wk.Worksheets.Add(dt, "التقرير");
                wk.SaveAs(path);
            }
        }

        private void pictureBoxExport_Click(object sender, EventArgs e)
        {
            string m = swich1.Visible ? "صباحي" : "مسائي";
            if (!(Table.DataSource is DataTable shown) || shown.Rows.Count == 0)
            {
                MessageBox.Show("لا توجد بيانات");
                return;
            }

            using (SaveFileDialog std = new SaveFileDialog() { Filter = "Excel|*.xlsx" })
            {
                std.FileName = "تقرير  "+m;
                if (std.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        ExportToExcel(shown, std.FileName);
                        MessageBox.Show(".تم تحويل البيانات الى ملف اكسل بنجاح");
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }
    }
}
